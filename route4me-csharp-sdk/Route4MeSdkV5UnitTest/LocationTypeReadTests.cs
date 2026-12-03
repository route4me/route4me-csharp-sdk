using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LocationTypeReadTests
    {
        private const string TypeId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData(TypeId, false, true, 0)]
        [InlineData("0123456789abcdef0123456789abcdef", true, false, int.MaxValue)]
        public void GetsTheTypedResourceAtTheDocumentedPath(string id, bool parent, bool child, int memberId)
        {
            var payload = new JObject
            {
                ["location_type_id"] = id, ["name"] = "Dépôt east", ["description"] = "日本語 & dispatch\nSecond line",
                ["is_parent_type"] = parent, ["is_child_type"] = child, ["root_member_id"] = memberId,
                ["additional_field"] = new JObject { ["enabled"] = false }
            }.ToString();
            using (var transport = new ReadTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetLocationTypeById(id, out var error);

                Assert.Null(error);
                Assert.Equal(id, result.LocationTypeId);
                Assert.Equal("Dépôt east", result.Name);
                Assert.Equal("日本語 & dispatch\nSecond line", result.Description);
                Assert.Equal(parent, result.IsParentType);
                Assert.Equal(child, result.IsChildType);
                Assert.Equal(memberId, result.RootMemberId);
                AssertRequest(transport, id);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("0123456789ABCDEF0123456789ABCDE")]
        [InlineData("0123456789ABCDEF0123456789ABCDEF0")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData("../0123456789ABCDEF0123456789ABCDEF?api_key=other")]
        public void RejectsIdsOutsideTheDocumentedHex32FormatBeforeTransport(string id)
        {
            using (var transport = new ReadTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetLocationTypeById(id, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("{\"location_type_id\":null,\"name\":null,\"description\":null,\"is_parent_type\":null,\"is_child_type\":null,\"root_member_id\":null}")]
        public void PreservesMissingAndNullResponseValues(string payload)
        {
            using (var transport = new ReadTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetLocationTypeById(TypeId, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else
                {
                    Assert.NotNull(result);
                    Assert.Null(result.LocationTypeId);
                    Assert.Null(result.Name);
                    Assert.Null(result.Description);
                    Assert.Null(result.IsParentType);
                    Assert.Null(result.IsChildType);
                    Assert.Null(result.RootMemberId);
                }
                AssertRequest(transport, TypeId);
            }
        }

        [Theory]
        [InlineData("not-found")]
        [InlineData("server-error")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        public void FailuresReturnTheExistingErrorResponse(string failure)
        {
            using (var transport = new ReadTransport(failure == "malformed" ? "{" : "{}", failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetLocationTypeById(TypeId, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "not-found") Assert.Contains("404", message);
                if (failure == "server-error") Assert.Contains("500", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, TypeId);
            }
        }

        private static void AssertRequest(ReadTransport transport, string id)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-book/locations/types/" + id, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.False(transport.HasBody);
        }

        private sealed class ReadTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;

            internal ReadTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-location-type-read.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "not-found" ? HttpStatusCode.NotFound :
                    failure == "server-error" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
