using System;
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
            private readonly bool failRequest;
            private HttpClient client;
            private HttpResponseMessage response;

            public RecordingTransport(string body, string contentType,
                HttpStatusCode status = HttpStatusCode.OK, bool failRequest = false)
            {
                this.contentType = contentType;
                this.status = status;
                this.failRequest = failRequest;
                ResponseStream = new TrackingStream(body);
            }

            public TrackingStream ResponseStream { get; }
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public Uri Uri { get; private set; }
            public HttpMethod Method { get; private set; }
            public bool HasRequestBody { get; private set; }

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
                if (failRequest)
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture connection failure"));

                var content = new StreamContent(ResponseStream);
                content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
                response = new HttpResponseMessage(status) { Content = content };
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
