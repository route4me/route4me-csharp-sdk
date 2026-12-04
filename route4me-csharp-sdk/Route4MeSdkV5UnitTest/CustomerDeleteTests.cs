using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class CustomerDeleteTests
    {
        private const string CustomerId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData("none", CustomerId)]
        [InlineData("string", "0123456789abcdef0123456789abcdef")]
        [InlineData("stream", CustomerId)]
        public void OnlyActualNoContentStatusConfirmsBodylessDeletion(string contentKind, string id)
        {
            using (var transport = new CustomerTransport(204, "", contentKind))
            {
                var deleted = transport.Manager.DeleteCustomer(id, out var error);
                Assert.Null(error);
                Assert.True(deleted.Status);
                Assert.Equal(204, deleted.Code);
                Assert.Equal(0, deleted.ExitCode);
                Assert.Null(deleted.Messages);
                transport.AssertRequest(id);
                Assert.True(transport.Response.Disposed);
                Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData("0123456789ABCDEF0123456789ABCDE")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData("0123456789ABCDEF0123456789AB/..?#")]
        public void InvalidIdsFailBeforeTransport(string id)
        {
            using (var transport = new CustomerTransport())
            {
                Assert.Null(transport.Manager.DeleteCustomer(id, out var error));
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal customer ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(201, "{\"status\":true,\"code\":204}")]
        [InlineData(202, "")]
        public void UnexpectedSuccessStatusesDoNotClaimDeletion(int status, string body)
        {
            using (var transport = new CustomerTransport(status, body))
            {
                Assert.Null(transport.Manager.DeleteCustomer(CustomerId, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.Contains("Expected HTTP 204", message);
                Assert.Contains("received HTTP " + status, message);
                transport.AssertRequest(CustomerId);
                Assert.True(transport.Response.Disposed);
            }
        }

        [Theory]
        [InlineData(404, "string", "{\"status\":false,\"code\":404,\"messages\":[\"Fixture missing\"]}", "ErrorMessageContent")]
        [InlineData(500, "string", "{\"status\":false,\"code\":500,\"messages\":[\"Fixture failed\"]}", "ErrorMessageContent")]
        [InlineData(406, "stream", "{\"status\":false,\"code\":406,\"messages\":{\"customer_id\":[\"Fixture rejected\"]}}", "customer_id")]
        [InlineData(404, "stream", "{", "Response")]
        [InlineData(500, "none", "", "ErrorMessageContent")]
        public void HttpFailuresKeepParsedOrRawErrorDetails(int status, string contentKind, string body, string key)
        {
            using (var transport = new CustomerTransport(status, body, contentKind))
            {
                Assert.Null(transport.Manager.DeleteCustomer(CustomerId, out var error));
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Equal(key == "customer_id" ? "Fixture rejected" : body, Assert.Single(error.Messages[key]));
                transport.AssertRequest(CustomerId);
                Assert.True(transport.Response.Disposed);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresDoNotBecomeSuccessfulEmptyResponses(string failure)
        {
            using (var transport = new CustomerTransport(failure: failure))
            {
                Assert.Null(transport.Manager.DeleteCustomer(CustomerId, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                transport.AssertRequest(CustomerId);
                Assert.Null(transport.Response);
            }
        }

        [Fact]
        public void SynchronousDeletionCompletesWithoutPumpingTheCallersContext()
        {
            Exception failure = null;
            var worker = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                try
                {
                    using (var transport = new CustomerTransport())
                    {
                        Assert.True(transport.Manager.DeleteCustomer(CustomerId, out var error).Status);
                        Assert.Null(error);
                        transport.AssertRequest(CustomerId);
                    }
                }
                catch (Exception exception) { failure = exception; }
            }) { IsBackground = true };
            worker.Start();
            Assert.True(worker.Join(TimeSpan.FromSeconds(10)), "Deletion did not finish with a non-pumping context.");
            Assert.Null(failure);
        }

        [Fact]
        public void ExistingCustomerLookupRemainsAGetWithItsCompleteResponse()
        {
            using (var transport = new CustomerTransport(200, "{\"customer_id\":\"" + CustomerId + "\",\"extra\":null}"))
            {
                var customer = transport.Manager.GetCustomerById(CustomerId, out var error);
                Assert.Null(error);
                Assert.Equal(CustomerId, (string)customer["customer_id"]);
                Assert.Equal(Newtonsoft.Json.Linq.JTokenType.Null, customer["extra"].Type);
                transport.AssertRequest(CustomerId, HttpMethod.Get);
            }
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class TrackedResponse : HttpResponseMessage
        {
            internal bool Disposed;
            internal TrackedResponse(HttpStatusCode status) : base(status) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) Disposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class CustomerTransport : HttpMessageHandler
        {
            private readonly int status;
            private readonly string body;
            private readonly string contentKind;
            private readonly string failure;
            private readonly string apiKey;
            private Uri requestUri;
            private HttpMethod method;
            private bool hasContent;
            private string authority;
            internal int AcquireCount;
            internal int RequestCount;
            internal HttpClient Client;
            internal TrackedResponse Response;
            internal Route4MeManagerV5 Manager { get; }

            internal CustomerTransport(int status = 204, string body = "", string contentKind = "stream",
                string failure = null, string apiKey = "fixture-key")
            {
                this.status = status;
                this.body = body;
                this.contentKind = contentKind;
                this.failure = failure;
                this.apiKey = apiKey;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string requestAuthority)
            {
                AcquireCount++;
                authority = requestAuthority;
                Client = new HttpClient(this, false)
                {
                    BaseAddress = new Uri(requestAuthority), Timeout = TimeSpan.FromMinutes(30)
                };
                return new HttpClientHolder(Client, "offline-customer-delete.invalid");
            }

            internal void AssertRequest(string id, HttpMethod expectedMethod = null)
            {
                Assert.Equal(1, AcquireCount);
                Assert.Equal(1, RequestCount);
                Assert.Equal("https://wh.route4me.com", authority);
                Assert.Equal(expectedMethod ?? HttpMethod.Delete, method);
                Assert.Equal("/modules/api/v5.0/customers/" + id, requestUri.AbsolutePath);
                Assert.Equal(string.Empty, requestUri.Fragment);
                Assert.False(hasContent);
                var query = HttpUtility.ParseQueryString(requestUri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal(apiKey, query["api_key"]);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                requestUri = request.RequestUri;
                method = request.Method;
                hasContent = request.Content != null;
                await Task.Yield();
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                Response = new TrackedResponse((HttpStatusCode)status)
                {
                    Content = contentKind == "none" ? null : contentKind == "string" ? (HttpContent)new StringContent(body) :
                        new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
                };
                return Response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    Response?.Dispose();
                    Client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
