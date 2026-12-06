using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaActivityVisibilityTests
    {
        private const string EventId = "fixture/../ +?%雪";
        private const string ExampleKey = "synthetic &+?= #key 日本語";

        [Theory]
        [InlineData(true, "true")]
        [InlineData(false, "false")]
        public void SendsExactlyOneVisibilityRequestAndPreservesTheFullReply(bool hidden, string expectedFlag)
        {
            const string payload = " \n{\"data\":{\"event_id\":\"fixture\",\"hidden\":true,\"id\":9007199254740993," +
                "\"event_data\":{\"name\":\"Café 雪\",\"flags\":[null,false,{}]}},\"metadata\":{\"type_list\":[]}}\n";
            using (var transport = new VisibilityTransport(payload))
            {
                var manager = transport.CreateManager(ExampleKey);
                Assert.Equal(payload, manager.SetOaActivityFeedEventHidden(EventId, hidden, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, expectedFlag);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.OK, "")]
        [InlineData(HttpStatusCode.Accepted, "\t accepted \r\n")]
        [InlineData(HttpStatusCode.NoContent, "")]
        public void PreservesEmptyAndOpaqueSuccessfulResponseText(HttpStatusCode status, string payload)
        {
            using (var transport = new VisibilityTransport(payload, status))
            {
                var manager = transport.CreateManager(ExampleKey);
                Assert.Equal(payload, manager.SetOaActivityFeedEventHidden(EventId, true, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, "true");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void InvalidEventIdFailsBeforeTransport(string eventId)
        {
            using (var transport = new VisibilityTransport("{}"))
            {
                var manager = transport.CreateManager(ExampleKey);
                Assert.Null(manager.SetOaActivityFeedEventHidden(eventId, true, out var error));
                Assert.Equal("An OA activity feed event ID other than a dot segment is required.", error);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void MissingApiKeyFailsBeforeTransport(string key)
        {
            using (var transport = new VisibilityTransport("{}"))
            {
                var manager = transport.CreateManager(key);
                Assert.Null(manager.SetOaActivityFeedEventHidden(EventId, true, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Redirect, 302)]
        [InlineData(HttpStatusCode.TemporaryRedirect, 307)]
        [InlineData((HttpStatusCode)308, 308)]
        [InlineData(HttpStatusCode.Unauthorized, 401)]
        [InlineData(HttpStatusCode.InternalServerError, 500)]
        public void RedirectOrHttpFailureReturnsOnlyTheStatusAndMakesNoSecondRequest(HttpStatusCode status, int code)
        {
            using (var transport = new VisibilityTransport(ExampleKey + " " + EventId, status))
            {
                var manager = transport.CreateManager(ExampleKey);
                Assert.Null(manager.SetOaActivityFeedEventHidden(EventId, false, out var error));
                Assert.Equal($"OA activity visibility request failed (HTTP {code}).", error);
                AssertRequest(transport, "false");
            }
        }

        [Theory]
        [InlineData("send", "OA activity visibility request failed.")]
        [InlineData("read", "OA activity visibility request failed.")]
        [InlineData("timeout", "OA activity visibility request was canceled or timed out.")]
        public void TransportAndReadFailuresHideRequestDetails(string failure, string expectedError)
        {
            using (var transport = new VisibilityTransport("{}", failure: failure))
            {
                var manager = transport.CreateManager(ExampleKey);
                Assert.Null(manager.SetOaActivityFeedEventHidden(EventId, true, out var error));
                Assert.Equal(expectedError, error);
                AssertRequest(transport, "true");
            }
        }

        private static void AssertRequest(VisibilityTransport transport, string flag)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://oa.route4me.com", transport.RequestUri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api/v1/feed/event/" + Uri.EscapeDataString(EventId), transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            Assert.Equal("application/json", Assert.Single(transport.Accept));
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(2, query.Count);
            Assert.Equal(ExampleKey, Assert.Single(query.GetValues("api_key")));
            Assert.Equal(flag, Assert.Single(query.GetValues("hide")));
        }

        private sealed class VisibilityTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly string failure;
            private readonly HttpClient client;
            internal int RequestCount;
            internal Uri RequestUri;
            internal HttpMethod Method;
            internal string[] Accept;
            internal bool HasBody;
            internal bool HasAuthorization;

            internal VisibilityTransport(string payload, HttpStatusCode status = HttpStatusCode.OK,
                string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, false)
                {
                    BaseAddress = new Uri("https://offline.invalid"),
                    Timeout = TimeSpan.FromMinutes(30)
                };
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            }

            internal Route4MeManager CreateManager(string key)
            {
                return new Route4MeManager(key,
                    _ => throw new InvalidOperationException("Unexpected use of the read transport."), client);
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.Select(value => value.MediaType).ToArray();
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                var detail = request.RequestUri.ToString();
                if (failure == "send")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException(detail));
                if (failure == "timeout")
                    return Task.FromException<HttpResponseMessage>(new TaskCanceledException(detail));
                var response = new HttpResponseMessage(status)
                {
                    Content = failure == "read"
                        ? (HttpContent)new UnreadableContent(detail)
                        : new StringContent(payload, Encoding.UTF8, "application/json")
                };
                if ((int)status >= 300 && (int)status < 400)
                    response.Headers.Location = new Uri("https://redirect.invalid/visibility");
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class UnreadableContent : HttpContent
        {
            private readonly string detail;

            internal UnreadableContent(string detail)
            {
                this.detail = detail;
            }

            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                return Task.FromException(new IOException(detail));
            }

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
