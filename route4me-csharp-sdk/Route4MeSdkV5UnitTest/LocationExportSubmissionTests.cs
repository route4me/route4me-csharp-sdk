using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LocationExportSubmissionTests
    {
        private const string FixtureKey = "synthetic + &?=/ 北";
        private const string PrivateDetail = "synthetic failure detail";
        private const string RedirectLocation = "https://fixture.invalid/job/a%2Fb?test=a%20b";
        private const string ExportPath = "/modules/api/v5.0/address-book/locations/export";

        [Fact]
        public void SubmitsOnlyTheSuppliedJsonAndQueryKey()
        {
            var request = new JObject
            {
                ["filters"] = new JObject { ["search_query"] = "Café + 北", ["is_depot"] = false },
                ["columns"] = new JArray("location_alias", "address", "location_alias"),
                ["address_ids"] = new JArray(9007199254740993L, 7, 7),
                ["excluded_ids"] = new JArray(),
                ["filename"] = "fixture + 北",
                ["format"] = "csv",
                ["tz"] = "UTC",
                ["order_by"] = new JArray { new JArray("location_alias", "desc") },
                ["optional"] = JValue.CreateNull()
            };
            var original = request.DeepClone();
            using (var transport = new ExportTransport(HttpStatusCode.Accepted))
            {
                var reply = transport.Manager.ExportLocations(request, out var error);

                Assert.Null(error);
                Assert.NotNull(reply);
                AssertRequest(transport, original.ToString(Formatting.None));
                Assert.True(JToken.DeepEquals(original, request));
                Assert.Null(request.Parent);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.OK, "")]
        [InlineData(HttpStatusCode.Created, " { \"status\": true }\r\n")]
        [InlineData(HttpStatusCode.Accepted, "")]
        [InlineData(HttpStatusCode.Accepted, "{\"status\":true}")]
        [InlineData(HttpStatusCode.Accepted, "{\"status\":false}")]
        [InlineData(HttpStatusCode.Accepted, "{\"other\":0}")]
        [InlineData(HttpStatusCode.NoContent, "")]
        public void PreservesSuccessfulStatusAndAcknowledgmentWithoutParsing(HttpStatusCode status, string body)
        {
            var expected = Encoding.UTF8.GetBytes(body);
            using (var transport = new ExportTransport(status, new ByteArrayContent(expected)))
            {
                var reply = transport.Manager.ExportLocations(new JObject(), out var error);

                Assert.Null(error);
                Assert.Equal(status, reply.StatusCode);
                Assert.Equal(expected, reply.RawBody);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void HandlesSuccessfulResponseWithAbsentContent()
        {
            using (var transport = new ExportTransport(HttpStatusCode.Accepted))
            {
                var reply = transport.Manager.ExportLocations(new JObject(), out var error);

                Assert.Null(error);
                Assert.Empty(reply.RawBody);
                Assert.Empty(reply.ContentHeaders);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void CopiesResponseAndContentHeadersAndPreservesOpaqueBytes()
        {
            var body = new byte[] { 0x00, 0xff, 0x80, 0x0a };
            var content = new ByteArrayContent(body);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            content.Headers.TryAddWithoutValidation("X-Fixture-Content", new[] { "one", "two" });
            using (var transport = new ExportTransport(HttpStatusCode.Accepted, content, addHeaders: true))
            {
                var reply = transport.Manager.ExportLocations(new JObject(), out var error);

                Assert.Null(error);
                Assert.Equal(body, reply.RawBody);
                Assert.Equal(new[] { RedirectLocation }, reply.Headers["location"]);
                Assert.Equal(new[] { "A", "B" }, reply.Headers["x-fixture-response"]);
                Assert.Equal(new[] { "cid-000" }, reply.Headers["x-job-id"]);
                Assert.Equal(new[] { "one", "two" }, reply.ContentHeaders["x-fixture-content"]);
                Assert.Equal(new[] { "application/octet-stream" }, reply.ContentHeaders["content-type"]);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Found)]
        [InlineData(HttpStatusCode.SeeOther)]
        [InlineData(HttpStatusCode.TemporaryRedirect)]
        [InlineData((HttpStatusCode)308)]
        [InlineData(HttpStatusCode.NotAcceptable)]
        [InlineData(HttpStatusCode.ServiceUnavailable)]
        public void ReturnsSafeHttpErrorWithoutAnotherRequest(HttpStatusCode status)
        {
            using (var transport = new ExportTransport(status, new StringContent(PrivateDetail), addHeaders: true))
            {
                Assert.Null(transport.Manager.ExportLocations(new JObject(), out var error));

                Assert.Equal((int)status, error.Code);
                AssertError(error, "failed (HTTP " + ((int)status).ToString(CultureInfo.InvariantCulture) + ").");
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("send", "failed.")]
        [InlineData("body", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ReportsTransportFailuresWithoutRequestDetailsOrRetry(string failure, string message)
        {
            using (var transport = new ExportTransport(HttpStatusCode.Accepted, failure: failure))
            {
                Assert.Null(transport.Manager.ExportLocations(new JObject(), out var error));

                AssertError(error, message);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void RequiresAnExplicitRequestObject()
        {
            using (var transport = new ExportTransport(HttpStatusCode.Accepted))
            {
                Assert.Null(transport.Manager.ExportLocations(null, out var error));

                Assert.False(error.Status);
                Assert.Contains("request", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Fact]
        public void SendsAnExplicitEmptyRequestWithoutAddingOptions()
        {
            using (var transport = new ExportTransport(HttpStatusCode.Accepted))
            {
                Assert.NotNull(transport.Manager.ExportLocations(new JObject(), out var error));

                Assert.Null(error);
                AssertRequest(transport, "{}");
            }
        }

        [Fact]
        public void OmitsTheKeyQueryWhenTheManagerHasNoKey()
        {
            using (var transport = new ExportTransport(HttpStatusCode.Accepted, key: null))
            {
                Assert.NotNull(transport.Manager.ExportLocations(new JObject(), out var error));

                Assert.Null(error);
                AssertRequest(transport, key: null);
            }
        }

        private static void AssertRequest(ExportTransport transport, string body = "{}", string key = FixtureKey)
        {
            Assert.Equal(1, transport.SendCount);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https", transport.RequestUri.Scheme);
            Assert.Equal("wh.route4me.com", transport.RequestUri.Host);
            Assert.Equal(ExportPath, transport.RequestUri.AbsolutePath);
            Assert.Null(transport.Authorization);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            if (key == null)
                Assert.Empty(query.AllKeys);
            else
            {
                Assert.Equal(new[] { "api_key" }, query.AllKeys);
                Assert.Equal(new[] { key }, query.GetValues("api_key"));
            }

            Assert.Equal("application/json", transport.RequestContentType);
            Assert.Equal("utf-8", transport.RequestCharset);
            Assert.Equal(body, transport.RequestBody);
            Assert.True(transport.HasCancellationToken);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private static void AssertError(ResultResponse error, string message)
        {
            Assert.False(error.Status);
            Assert.Single(error.Messages);
            Assert.Equal("Location export submission request " + message, Assert.Single(error.Messages["Error"]));
        }

        private sealed class ExportTransport : HttpMessageHandler
        {
            private readonly HttpStatusCode _status;
            private readonly HttpContent _content;
            private readonly bool _addHeaders;
            private readonly string _failure;

            internal ExportTransport(HttpStatusCode status, HttpContent content = null,
                bool addHeaders = false, string failure = null, string key = FixtureKey)
            {
                _status = status;
                _content = content;
                _addHeaders = addHeaders;
                _failure = failure;
                Client = new HttpClient(this, disposeHandler: false)
                {
                    BaseAddress = new Uri("https://wh.route4me.com"),
                    Timeout = TimeSpan.FromMinutes(30)
                };
                Manager = new Route4MeManagerV5(key, _ => throw new InvalidOperationException(
                    "Location export must use its dedicated HTTP client."), null, routeExportClient: Client);
            }

            internal HttpClient Client { get; }
            internal Route4MeManagerV5 Manager { get; }
            internal int SendCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal AuthenticationHeaderValue Authorization { get; private set; }
            internal string RequestContentType { get; private set; }
            internal string RequestCharset { get; private set; }
            internal string RequestBody { get; private set; }
            internal bool HasCancellationToken { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                SendCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                Authorization = request.Headers.Authorization;
                RequestContentType = request.Content.Headers.ContentType.MediaType;
                RequestCharset = request.Content.Headers.ContentType.CharSet;
                RequestBody = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                HasCancellationToken = cancellationToken.CanBeCanceled;

                if (_failure == "send") throw new HttpRequestException(PrivateDetail);
                if (_failure == "timeout") throw new OperationCanceledException(PrivateDetail);

                var response = new HttpResponseMessage(_status)
                {
                    Content = _failure == "body" ? new BrokenContent() : _content
                };
                if (_addHeaders)
                {
                    response.Headers.Location = new Uri(RedirectLocation);
                    response.Headers.TryAddWithoutValidation("X-Fixture-Response", new[] { "A", "B" });
                    response.Headers.TryAddWithoutValidation("X-Job-Id", "cid-000");
                }

                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) Client.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class BrokenContent : HttpContent
        {
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                return Task.FromException(new IOException(PrivateDetail));
            }

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
