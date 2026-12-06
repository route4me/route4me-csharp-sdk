using System;
using System.Globalization;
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
    public class LegacyAddressVisitVariantTests
    {
        private const string Key = "synthetic-key +/?%26&#雪";
        private const string Route = " synthetic route +/?&#雪 ";
        private const long Address = 9007199254740993;
        private const long Member = long.MaxValue;

        [Theory]
        [InlineData("fr-FR", false)]
        [InlineData("ar-SA", true)]
        public void ApiAddressPutSendsAnExplicitFlagOnlyInTheQuery(string culture, bool visited)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var expected = new byte[] { 0x00, 0xFF, 0x01 };
                using (var transport = new VisitTransport(expected, 201))
                {
                    var receipt = transport.Manager.SetLegacyApiAddressVisited(Route, Address, Member, visited, out var error);
                    Assert.Equal(expected, receipt);
                    Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                    AssertWire(transport, routeAction: false, visited: visited);
                    Assert.False(transport.ResponseStream.CanRead);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task RouteActionPutIsMarkOnlyAndPreservesTheCompleteJsonReceipt(bool status)
        {
            var fixture = "{\"status\":" + (status ? "true" : "false") +
                ",\"extra\":{\"date\":\"2030-01-01T12:00:00Z\",\"id\":9007199254740993," +
                "\"ratio\":0.1234567890123456789012345678,\"flags\":[null,false,0]}}";
            using (var transport = new VisitTransport(Encoding.UTF8.GetBytes(fixture)))
            {
                var receipt = transport.Manager.MarkLegacyRouteAddressVisited(Route, Address, Member, out var error);

                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP 200.");
                Assert.NotNull(receipt);
                Assert.Equal(status, (bool)receipt["status"]);
                Assert.Equal(JTokenType.Boolean, receipt["status"].Type);
                Assert.Equal(JTokenType.String, receipt["extra"]["date"].Type);
                Assert.Equal(9007199254740993L, (long)receipt["extra"]["id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)receipt["extra"]["ratio"]);
                Assert.True(JToken.DeepEquals(receipt["extra"]["flags"], JArray.Parse("[null,false,0]")));
                AssertWire(transport, routeAction: true);
                Assert.False(transport.ResponseStream.CanRead);
                await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.RequestContent.ReadAsByteArrayAsync());
            }
        }

        [Theory]
        [InlineData(" plain reply\r\n ", 200)]
        [InlineData("{unparsed", 202)]
        [InlineData(null, 204)]
        public void ApiAddressPutReturnsOpaqueSuccessBytes(string raw, int status)
        {
            var fixture = raw == null ? null : Encoding.UTF8.GetBytes(raw);
            using (var transport = new VisitTransport(fixture, status))
            {
                var receipt = transport.Manager.SetLegacyApiAddressVisited(Route, Address, Member, false, out var error);
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                Assert.Equal(fixture ?? Array.Empty<byte>(), receipt);
                AssertWire(transport, routeAction: false, visited: false);
            }
        }

        [Theory]
        [InlineData(201)]
        [InlineData(202)]
        [InlineData(204)]
        [InlineData(206)]
        public void RouteActionPutRequiresHttp200(int status)
        {
            using (var transport = new VisitTransport(Encoding.UTF8.GetBytes("{\"status\":true}"), status))
            {
                Assert.Null(transport.Manager.MarkLegacyRouteAddressVisited(Route, Address, Member, out var error));
                Assert.True(error == HttpError(routeAction: true, status: status), "Expected a fixed HTTP status error.");
                AssertWire(transport, routeAction: true);
            }
        }

        [Theory]
        [InlineData(null, Address, Member)]
        [InlineData("", Address, Member)]
        [InlineData(" \t", Address, Member)]
        [InlineData(Route, 0L, Member)]
        [InlineData(Route, Address, -1L)]
        [InlineData(Route, Address, 0L)]
        public void BothMethodsRequireExplicitValidIdentifiers(string route, long address, long member)
        {
            using (var transport = new VisitTransport(null))
            {
                Assert.Null(transport.Manager.SetLegacyApiAddressVisited(route, address, member, true, out var apiError));
                Assert.Null(transport.Manager.MarkLegacyRouteAddressVisited(route, address, member, out var routeError));
                Assert.True(apiError == "A route ID and positive address and member IDs are required." &&
                    routeError == apiError, "Expected fixed identifier errors.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void BothMethodsRequireAConfiguredApiKey(string key)
        {
            using (var transport = new VisitTransport(null, key: key))
            {
                Assert.Null(transport.Manager.SetLegacyApiAddressVisited(Route, Address, Member, true, out var apiError));
                Assert.Null(transport.Manager.MarkLegacyRouteAddressVisited(Route, Address, Member, out var routeError));
                Assert.True(apiError == "A Route4Me API key is required." && routeError == apiError,
                    "Expected fixed API key errors.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false, 302)]
        [InlineData(true, 307)]
        [InlineData(false, 308)]
        [InlineData(true, 403)]
        [InlineData(false, 404)]
        [InlineData(true, 500)]
        public void FailedOrRedirectedRequestsAreNeverRepeated(bool routeAction, int status)
        {
            using (var transport = new VisitTransport(Encoding.UTF8.GetBytes("synthetic suppressed detail"), status))
            {
                string error;
                var receipt = routeAction
                    ? (object)transport.Manager.MarkLegacyRouteAddressVisited(Route, Address, Member, out error)
                    : transport.Manager.SetLegacyApiAddressVisited(Route, Address, Member, true, out error);
                Assert.Null(receipt);
                Assert.True(error == HttpError(routeAction, status), "Expected a fixed HTTP status error.");
                AssertWire(transport, routeAction);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("false")]
        [InlineData("{\"unreadable\":]")]
        public void RouteActionPutReportsInvalidObjectsWithAFixedError(string fixture)
        {
            using (var transport = new VisitTransport(Encoding.UTF8.GetBytes(fixture)))
            {
                Assert.Null(transport.Manager.MarkLegacyRouteAddressVisited(Route, Address, Member, out var error));
                Assert.True(error == "Legacy route address visit response was not a JSON object.",
                    "Expected a fixed JSON error.");
                AssertWire(transport, routeAction: true);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("null")]
        public void RouteActionPutDoesNotInferAStatusWhenHttp200HasNoObject(string fixture)
        {
            using (var transport = new VisitTransport(fixture == null ? null : Encoding.UTF8.GetBytes(fixture)))
            {
                Assert.Null(transport.Manager.MarkLegacyRouteAddressVisited(Route, Address, Member, out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected empty HTTP 200 success.");
                AssertWire(transport, routeAction: true);
            }
        }

        [Theory]
        [InlineData(false, "network", "failed.")]
        [InlineData(true, "network", "failed.")]
        [InlineData(false, "read", "failed.")]
        [InlineData(true, "read", "failed.")]
        [InlineData(false, "timeout", "was canceled or timed out.")]
        [InlineData(true, "timeout", "was canceled or timed out.")]
        public void BothMethodsSanitizeTransportErrorsWithoutFallback(bool routeAction, string failure, string suffix)
        {
            using (var transport = new VisitTransport(Array.Empty<byte>(), failure: failure))
            {
                string error;
                var receipt = routeAction
                    ? (object)transport.Manager.MarkLegacyRouteAddressVisited(Route, Address, Member, out error)
                    : transport.Manager.SetLegacyApiAddressVisited(Route, Address, Member, true, out error);
                Assert.Null(receipt);
                var operation = routeAction ? "Legacy route address visit" : "Legacy API address visit";
                Assert.True(error == operation + " request " + suffix, "Expected a fixed transport error.");
                AssertWire(transport, routeAction);
                if (failure == "read") Assert.False(transport.ResponseStream.CanRead);
            }
        }

        private static string HttpError(bool routeAction, int status)
        {
            var operation = routeAction ? "Legacy route address visit" : "Legacy API address visit";
            return operation + " request failed (HTTP " + status.ToString(CultureInfo.InvariantCulture) + ").";
        }

        private static void AssertWire(VisitTransport transport, bool routeAction, bool visited = true)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal(routeAction ? "https://www.route4me.com" : "https://api.route4me.com",
                transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(routeAction ? "/api/route/mark_address_visited.php" : "/api/address/update_address_visited.php",
                transport.Uri.AbsolutePath);
            Assert.True(string.IsNullOrEmpty(transport.Uri.Fragment), "Expected no URI fragment.");
            Assert.Empty(transport.Accept);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Equal(routeAction ? 6 : 5, query.Count);
            var keys = query.GetValues("api_key");
            Assert.True(keys?.Length == 1 && keys[0] == Key, "Expected one encoded API key.");
            Assert.Equal(Route, Assert.Single(query.GetValues("route_id")));
            Assert.Equal(Address.ToString(CultureInfo.InvariantCulture), Assert.Single(query.GetValues("address_id")));
            Assert.Equal(Member.ToString(CultureInfo.InvariantCulture), Assert.Single(query.GetValues("member_id")));
            Assert.Equal(visited ? "1" : "0", Assert.Single(query.GetValues("is_visited")));
            if (routeAction)
            {
                Assert.Equal("json", Assert.Single(query.GetValues("format")));
                Assert.Equal("application/json", transport.ContentType);
                Assert.Equal("{}\n", transport.Body);
            }
            else
            {
                Assert.Null(query.GetValues("format"));
                Assert.Null(transport.RequestContent);
                Assert.Null(transport.ContentType);
                Assert.Null(transport.Body);
            }
        }

        private sealed class FailingResponseStream : MemoryStream
        {
            public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            {
                return Task.FromException(new IOException("synthetic suppressed read failure"));
            }
        }

        private sealed class VisitTransport : HttpMessageHandler
        {
            private readonly byte[] fixture;
            private readonly int status;
            private readonly string failure;

            internal VisitTransport(byte[] fixture, int status = 200, string key = Key, string failure = null)
            {
                this.fixture = fixture;
                this.status = status;
                this.failure = failure;
                Client = new HttpClient(this, disposeHandler: false) { Timeout = TimeSpan.FromMinutes(30) };
                Manager = new Route4MeManager(Client, key, _ => throw new InvalidOperationException("Unexpected transport."));
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Calls { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpContent RequestContent { get; private set; }
            internal string ContentType { get; private set; }
            internal string Body { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                RequestContent = request.Content;
                ContentType = request.Content?.Headers.ContentType?.ToString();
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                Accept = request.Headers.Accept.ToString();
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                await Task.Yield();

                if (failure == "network") throw new HttpRequestException("synthetic suppressed network failure");
                if (failure == "timeout") throw new OperationCanceledException("synthetic suppressed timeout");
                var response = new HttpResponseMessage((HttpStatusCode)status) { RequestMessage = request };
                if (status >= 300 && status < 400) response.Headers.Location = new Uri("https://example.invalid/");
                if (fixture != null)
                {
                    ResponseStream = failure == "read" ? new FailingResponseStream() : new MemoryStream(fixture);
                    response.Content = new StreamContent(ResponseStream);
                }
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) Client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
