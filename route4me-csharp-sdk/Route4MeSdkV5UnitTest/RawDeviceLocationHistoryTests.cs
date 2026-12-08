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
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RawDeviceLocationHistoryTests
    {
        private const string TrackingKey = "fixture key +/?&#%26 雪";
        private const string TrackingRouteId = " route +/&=%26#雪 ";

        [Theory]
        [InlineData("xml", "application/xml", "<?xml version=\"1.0\"?>\r\n<history><name>Caf\u00e9 &amp; depot</name></history>\r\n")]
        [InlineData("csv", "text/csv", "name,lat,lng\r\n\"Caf\u00e9, depot\",1.25,-2.5\r\n")]
        [InlineData("txt", "text/plain", "  Caf\u00e9\tdepot\r\n1.25 -2.5\n\n")]
        [InlineData("json", "application/json", " \r\n{ \"data\": [], \"label\": \"Caf\u00e9\" }\n")]
        public void RawHistoryPreservesEachFormatAndForwardsFilters(string format, string contentType, string body)
        {
            using (var transport = new RecordingTransport(body, contentType))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var parameters = new GPSParameters
                {
                    RouteId = "route &=+ \u00e9",
                    Format = format,
                    TimePeriod = "custom",
                    StartDate = 1476910800,
                    EndDate = 1477515540,
                    LastPosition = false
                };

                var result = manager.GetDeviceLocationHistoryRaw(parameters, out var error);

                Assert.Equal(body, result);
                Assert.Equal(string.Empty, error);
                AssertHistoryRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(7, query.Count);
                Assert.Equal(parameters.RouteId, query["route_id"]);
                Assert.Equal(format, query["format"]);
                Assert.Equal("custom", query["time_period"]);
                Assert.Equal("1476910800", query["start_date"]);
                Assert.Equal("1477515540", query["end_date"]);
                Assert.Equal("0", query["last_position"]);
                Assert.Equal(format, parameters.Format);
                Assert.True(transport.ResponseStream.WasDisposed);
            }
        }

        [Fact]
        public void OmittedFormatAndFiltersRemainOmitted()
        {
            const string body = "<history />\r\n";
            using (var transport = new RecordingTransport(body, "application/xml"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var parameters = new GPSParameters { RouteId = "fixture-route" };

                var result = manager.GetDeviceLocationHistoryRaw(parameters, out var error);

                Assert.Equal(body, result);
                Assert.Equal(string.Empty, error);
                AssertHistoryRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-route", query["route_id"]);
                Assert.Null(query["format"]);
                Assert.Null(query["time_period"]);
                Assert.Null(query["start_date"]);
                Assert.Null(query["end_date"]);
                Assert.Null(query["last_position"]);
                Assert.Null(parameters.Format);
            }
        }

        [Fact]
        public void EmptySuccessfulBodyIsAnEmptyString()
        {
            using (var transport = new RecordingTransport(string.Empty, "text/plain"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);

                var result = manager.GetDeviceLocationHistoryRaw(
                    new GPSParameters { RouteId = "fixture-route", Format = "txt" }, out var error);

                Assert.Equal(string.Empty, result);
                Assert.Equal(string.Empty, error);
                Assert.True(transport.ResponseStream.WasDisposed);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.BadRequest)]
        [InlineData(HttpStatusCode.ServiceUnavailable)]
        public void HttpFailuresUseTheExistingErrorConvention(HttpStatusCode status)
        {
            using (var transport = new RecordingTransport("<error>Fixture rejection</error>", "application/xml", status))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);

                var result = manager.GetDeviceLocationHistoryRaw(
                    new GPSParameters { RouteId = "fixture-route", Format = "xml" }, out var error);

                Assert.Null(result);
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.Contains(((int)status).ToString(), error);
                AssertHistoryRequest(transport);
            }
        }

        [Fact]
        public void TransportFailureReturnsNullAndErrorText()
        {
            using (var transport = new RecordingTransport(string.Empty, "text/plain", failRequest: true))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);

                var result = manager.GetDeviceLocationHistoryRaw(
                    new GPSParameters { RouteId = "fixture-route", Format = "txt" }, out var error);

                Assert.Null(result);
                Assert.Equal("Fixture connection failure", error);
                AssertHistoryRequest(transport);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TypedHistoryRetainsItsJsonAndEmptyDataBehavior(bool empty)
        {
            var body = empty ? "{\"data\":[]}" : "{\"data\":[{\"lt\":\"1.25\",\"lg\":\"-2.5\"}]}";
            using (var transport = new RecordingTransport(body, "application/json"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);

                var result = manager.GetDeviceLocationHistory(
                    new GPSParameters { RouteId = "fixture-route", Format = "json" }, out var error);

                Assert.Equal(string.Empty, error);
                if (empty) Assert.Null(result);
                else
                {
                    Assert.NotNull(result);
                    var location = Assert.Single(result.Data);
                    Assert.Equal("1.25", location.Latitude);
                    Assert.Equal("-2.5", location.Longitude);
                }
                AssertHistoryRequest(transport);
                Assert.Equal("json", HttpUtility.ParseQueryString(transport.Uri.Query)["format"]);
                Assert.True(transport.ResponseStream.WasDisposed);
            }
        }

        [Theory]
        [InlineData("30days", "application/json", " \r\n{ \"data\": [], \"label\": \"Café\" }\n")]
        [InlineData("7days", "text/plain", "")]
        [InlineData("CUSTOM", "application/xml", "<?xml version=\"1.0\"?>\r\n<history>雪</history>\r\n")]
        public void RootHistoryPreservesPresetAndRawTextWithoutPassingDates(string period, string mediaType, string body)
        {
            using (var transport = new RecordingTransport(body, mediaType))
            {
                var manager = transport.CreateRootTrackingManager(TrackingKey);
                var result = manager.GetRouteTrackingHistory(TrackingRouteId, period, out var error,
                    startDate: -2208988800L, endDate: 4294967296L);

                Assert.Equal(body, result);
                Assert.Equal(string.Empty, error);
                AssertRouteTrackingRequest(transport, period);
                Assert.True(transport.ResponseStream.WasDisposed);
            }
        }

        [Fact]
        public void ExactCustomPeriodUsesInvariantInt64Seconds()
        {
            var previousCulture = CultureInfo.CurrentCulture;
            var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
            culture.NumberFormat.NegativeSign = "~";
            try
            {
                CultureInfo.CurrentCulture = culture;
                const string body = " name,lat,lng\r\n\"Café\",1.25,-2.5\r\n";
                using (var transport = new RecordingTransport(body, "text/csv"))
                {
                    var manager = transport.CreateRootTrackingManager(TrackingKey);
                    var result = manager.GetRouteTrackingHistory(TrackingRouteId, "custom", out var error,
                        startDate: -2208988800L, endDate: 4294967296L);

                    Assert.Equal(body, result);
                    Assert.Equal(string.Empty, error);
                    AssertRouteTrackingRequest(transport, "custom", "-2208988800", "4294967296");
                    Assert.True(transport.ResponseStream.WasDisposed);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(null, "today", "A route ID is required.")]
        [InlineData("", "today", "A route ID is required.")]
        [InlineData(" \t", "today", "A route ID is required.")]
        [InlineData(TrackingRouteId, null, "A tracking time period is required.")]
        [InlineData(TrackingRouteId, "", "A tracking time period is required.")]
        [InlineData(TrackingRouteId, " \r\n", "A tracking time period is required.")]
        public void RootHistoryRequiresNonblankRouteAndPeriod(string routeId, string period, string expectedError)
        {
            using (var transport = new RecordingTransport(string.Empty, "text/plain"))
            {
                var manager = transport.CreateRootTrackingManager(TrackingKey);

                Assert.Null(manager.GetRouteTrackingHistory(routeId, period, out var error));
                Assert.Equal(expectedError, error);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData(null, 1L)]
        [InlineData(0L, null)]
        public void ExactCustomPeriodRequiresBothDates(long? startDate, long? endDate)
        {
            using (var transport = new RecordingTransport(string.Empty, "text/plain"))
            {
                var manager = transport.CreateRootTrackingManager(TrackingKey);

                Assert.Null(manager.GetRouteTrackingHistory(TrackingRouteId, "custom", out var error,
                    startDate, endDate));
                Assert.Equal("A custom tracking period requires a start date and an end date.", error);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RootHistoryRequiresAnApiKey(string key)
        {
            using (var transport = new RecordingTransport(string.Empty, "text/plain"))
            {
                var manager = transport.CreateRootTrackingManager(key);

                Assert.Null(manager.GetRouteTrackingHistory(TrackingRouteId, "today", out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Redirect)]
        [InlineData(HttpStatusCode.BadRequest)]
        [InlineData(HttpStatusCode.ServiceUnavailable)]
        public void RootHistoryReportsFixedHttpErrorsWithoutRepeatingRequests(HttpStatusCode status)
        {
            using (var transport = new RecordingTransport("private fixture " + TrackingKey, "text/plain", status))
            {
                var manager = transport.CreateRootTrackingManager(TrackingKey);

                Assert.Null(manager.GetRouteTrackingHistory(TrackingRouteId, "today", out var error));
                Assert.Equal("Route tracking history request failed (HTTP " +
                    ((int)status).ToString(CultureInfo.InvariantCulture) + ").", error);
                AssertRouteTrackingRequest(transport, "today");
                Assert.True(transport.ResponseStream.WasDisposed);
            }
        }

        [Theory]
        [InlineData(false, "Route tracking history request failed.")]
        [InlineData(true, "Route tracking history request was canceled or timed out.")]
        public void RootHistorySanitizesTransportAndCancellationErrors(bool canceled, string expectedError)
        {
            Exception failure = canceled ? (Exception)new OperationCanceledException(TrackingKey) :
                new HttpRequestException(TrackingKey);
            using (var transport = new RecordingTransport(string.Empty, "text/plain", requestFailure: failure))
            {
                var manager = transport.CreateRootTrackingManager(TrackingKey);

                Assert.Null(manager.GetRouteTrackingHistory(TrackingRouteId, "today", out var error));
                Assert.Equal(expectedError, error);
                AssertRouteTrackingRequest(transport, "today");
            }
        }

        [Fact]
        public void RootAndDeviceTrackingHistoryKeepTheirDistinctPathsOnOneManager()
        {
            using (var root = new RecordingTransport("root history", "text/plain"))
            using (var device = new RecordingTransport("device history", "text/plain"))
            {
                const string sharedKey = "fixture-key";
                var manager = root.CreateRootTrackingManager(sharedKey, device.Acquire);

                Assert.Equal("root history", manager.GetRouteTrackingHistory(TrackingRouteId, "today", out var rootError));
                Assert.Equal(string.Empty, rootError);
                Assert.Equal(0, device.RequestCount);
                AssertRouteTrackingRequest(root, "today", key: sharedKey);

                var parameters = new GPSParameters { RouteId = TrackingRouteId, Format = "txt" };
                Assert.Equal("device history", manager.GetDeviceLocationHistoryRaw(parameters, out var deviceError));
                Assert.Equal(string.Empty, deviceError);
                AssertHistoryRequest(device);
                Assert.Equal("txt", HttpUtility.ParseQueryString(device.Uri.Query)["format"]);
                Assert.Equal(1, root.RequestCount);
            }
        }

        private static void AssertRouteTrackingRequest(RecordingTransport transport, string period,
            string startDate = null, string endDate = null, string key = TrackingKey)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/get_device_location.php", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasRequestBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(startDate == null ? 3 : 5, query.Count);
            Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
            Assert.Equal(TrackingRouteId, Assert.Single(query.GetValues("route_id")));
            Assert.Equal(period, Assert.Single(query.GetValues("time_period")));
            if (startDate == null)
            {
                Assert.Null(query["start_date"]);
                Assert.Null(query["end_date"]);
            }
            else
            {
                Assert.Equal(startDate, Assert.Single(query.GetValues("start_date")));
                Assert.Equal(endDate, Assert.Single(query.GetValues("end_date")));
            }
        }

        private static void AssertHistoryRequest(RecordingTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal("https://api.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api/track/get_device_location.php", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HasRequestBody);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
        }

        private sealed class TrackingStream : MemoryStream
        {
            public TrackingStream(string body) : base(Encoding.UTF8.GetBytes(body)) { }
            public bool WasDisposed { get; private set; }

            protected override void Dispose(bool disposing)
            {
                WasDisposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class RecordingTransport : HttpMessageHandler
        {
            private readonly string contentType;
            private readonly HttpStatusCode status;
            private readonly Exception requestFailure;
            private HttpClient client;
            private HttpResponseMessage response;

            public RecordingTransport(string body, string contentType,
                HttpStatusCode status = HttpStatusCode.OK, bool failRequest = false, Exception requestFailure = null)
            {
                this.contentType = contentType;
                this.status = status;
                this.requestFailure = requestFailure ??
                    (failRequest ? new HttpRequestException("Fixture connection failure") : null);
                ResponseStream = new TrackingStream(body);
            }

            public TrackingStream ResponseStream { get; }
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public Uri Uri { get; private set; }
            public HttpMethod Method { get; private set; }
            public bool HasRequestBody { get; private set; }

            public Route4MeManager CreateRootTrackingManager(string key, Func<string, HttpClientHolder> acquire = null)
            {
                client = new HttpClient(this, false);
                return new Route4MeManager(acquire ?? (_ => throw new InvalidOperationException("Unexpected holder acquisition.")),
                    client, key);
            }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasRequestBody = request.Content != null;
                if (requestFailure != null)
                    return Task.FromException<HttpResponseMessage>(requestFailure);

                var content = new StreamContent(ResponseStream);
                content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
                response = new HttpResponseMessage(status) { Content = content };
                if (status == HttpStatusCode.Redirect)
                    response.Headers.Location = new Uri("https://redirect.invalid/not-followed");
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                    ResponseStream.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
