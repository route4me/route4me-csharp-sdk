using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyRouteAddressViaRouteTests
    {
        private const string RouteId = " synthetic route +&/?#雪 ";
        private const string ApiKey = "synthetic-key +/?%26&#雪";
        private const long DestinationId = long.MaxValue;

        [Theory]
        [InlineData(null, 204)]
        [InlineData("", 200)]
        [InlineData(" plain reply \r\n ", 200)]
        [InlineData("{}", 200)]
        [InlineData("<html>synthetic receipt</html>", 202)]
        public void ReturnsOpaqueSuccessBodiesWithoutInterpretingThem(string fixture, int status)
        {
            var expected = fixture == null ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(fixture);
            using (var transport = new AddressTransport(fixture == null ? null : expected, status))
            {
                var body = transport.Manager.GetLegacyRouteAddressViaRoute(RouteId, DestinationId, out var error);
                Assert.Empty(error);
                Assert.Equal(expected, body);
                transport.AssertSingleRequest();
                if (fixture != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("fr-FR", long.MaxValue)]
        [InlineData("ar-SA", 9007199254740993L)]
        public void PreservesBinaryResponsesAndFullWidthDestinationIds(string culture, long destinationId)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var fixture = new byte[] { 0x00, 0xFF, 0x80, 0x01 };
                using (var transport = new AddressTransport(fixture))
                {
                    var body = transport.Manager.GetLegacyRouteAddressViaRoute(RouteId, destinationId, out var error);
                    Assert.Empty(error);
                    Assert.Equal(fixture, body);
                    transport.AssertSingleRequest(destinationId);
                    Assert.False(transport.ResponseStream.CanRead);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Theory]
        [InlineData(null, DestinationId)]
        [InlineData("", DestinationId)]
        [InlineData(" \t", DestinationId)]
        [InlineData(RouteId, 0L)]
        [InlineData(RouteId, -1L)]
        public void RequiresAnExplicitRouteAndPositiveDestination(string routeId, long destinationId)
        {
            using (var transport = new AddressTransport(null))
            {
                Assert.Null(transport.Manager.GetLegacyRouteAddressViaRoute(routeId, destinationId, out var error));
                Assert.Equal("A route ID and positive route destination ID are required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredApiKey(string key)
        {
            using (var transport = new AddressTransport(null, key: key))
            {
                Assert.Null(transport.Manager.GetLegacyRouteAddressViaRoute(RouteId, DestinationId, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(301)]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(403)]
        [InlineData(404)]
        [InlineData(500)]
        public void NonSuccessStatusesReturnFixedErrorsWithoutAnotherRequest(int status)
        {
            using (var transport = new AddressTransport(Encoding.UTF8.GetBytes("synthetic suppressed detail"), status))
            {
                Assert.Null(transport.Manager.GetLegacyRouteAddressViaRoute(RouteId, DestinationId, out var error));
                Assert.Equal("Legacy route endpoint address request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                transport.AssertSingleRequest();
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("network", "request failed.")]
        [InlineData("read", "request failed.")]
        [InlineData("timeout", "request was canceled or timed out.")]
        public void TransportFailuresReturnFixedErrors(string failure, string expected)
        {
            using (var transport = new AddressTransport(Array.Empty<byte>(), failure: failure))
            {
                Assert.Null(transport.Manager.GetLegacyRouteAddressViaRoute(RouteId, DestinationId, out var error));
                Assert.Equal("Legacy route endpoint address " + expected, error);
                transport.AssertSingleRequest();
                if (failure == "read") Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallingContext()
        {
            var fixture = new byte[] { 0xFF };
            using (var transport = new AddressTransport(fixture))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var body = transport.Manager.GetLegacyRouteAddressViaRoute(RouteId, DestinationId, out var error);
                        return Tuple.Create(body, error);
                    }
                    finally
                    {
                        SynchronizationContext.SetSynchronizationContext(previous);
                    }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.Equal(fixture, task.Result.Item1);
                Assert.Empty(task.Result.Item2);
                transport.AssertSingleRequest();
            }
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class FailingResponseStream : MemoryStream
        {
            public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            {
                return Task.FromException(new IOException("synthetic suppressed response read error"));
            }
        }

        private sealed class AddressTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly byte[] fixture;
            private readonly int status;
            private readonly string failure;
            private Uri uri;
            private HttpMethod method;
            private HttpContent requestContent;
            private string accept;
            private bool hasAuthorization;
            private bool hasCookie;

            internal AddressTransport(byte[] fixture, int status = 200, string key = ApiKey, string failure = null)
            {
                this.fixture = fixture;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false)
                {
                    BaseAddress = new Uri("https://api.route4me.com"),
                    Timeout = TimeSpan.FromMinutes(30)
                };
                Manager = new Route4MeManager(client, key,
                    _ => throw new InvalidOperationException("Unexpected transport."));
            }

            internal Route4MeManager Manager { get; }
            internal int Calls { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal void AssertSingleRequest(long destinationId = DestinationId)
            {
                Assert.Equal(1, Calls);
                Assert.Equal(HttpMethod.Get, method);
                Assert.Equal("https://www.route4me.com", uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal("/api.v4/route.php", uri.AbsolutePath);
                Assert.Empty(uri.Fragment);
                Assert.Null(requestContent);
                Assert.Empty(accept);
                Assert.False(hasAuthorization);
                Assert.False(hasCookie);

                var query = HttpUtility.ParseQueryString(uri.Query, Encoding.UTF8);
                Assert.Equal(3, query.Count);
                var key = query.GetValues("api_key");
                Assert.True(key?.Length == 1 && key[0] == ApiKey, "Expected one correctly encoded API key.");
                Assert.Equal(RouteId, Assert.Single(query.GetValues("route_id")));
                Assert.Equal(destinationId.ToString(CultureInfo.InvariantCulture),
                    Assert.Single(query.GetValues("route_destination_id")));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                uri = request.RequestUri;
                method = request.Method;
                requestContent = request.Content;
                accept = request.Headers.Accept.ToString();
                hasAuthorization = request.Headers.Authorization != null;
                hasCookie = request.Headers.Contains("Cookie");
                await Task.Yield();

                if (failure == "network") throw new HttpRequestException("synthetic suppressed network error");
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
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
