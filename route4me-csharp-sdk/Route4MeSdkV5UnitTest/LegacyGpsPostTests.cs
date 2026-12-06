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
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyGpsPostTests
    {
        private const string Path = "/track/set.php";
        private const string SuccessfulBody = " {\r\n  \"status\":true,\"tx_id\":\"fixture-tx\"," +
            "\"extra\":{\"id\":9007199254740993,\"note\":\"Café 日本語\"}\r\n}\t";

        [Fact]
        public void SendsOnlyPublishedQueryFieldsAndKeepsTheFullResponse()
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                var parameters = new RouteTrackingParameters
                {
                    MemberId = 9007199254740993L,
                    RouteId = "route /?&=+# 例",
                    Course = 0,
                    Speed = 12.375,
                    Latitude = 0,
                    Longitude = -73.5,
                    DeviceType = "fixture+device",
                    DeviceGuid = "guid%2F + café"
                };
                using (var transport = new GpsTransport(SuccessfulBody))
                {
                    Assert.Equal(SuccessfulBody, transport.Manager.CreateRouteTracking(parameters, out var error));
                    Assert.Empty(error);
                    AssertPost(transport);
                    var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                    Assert.Equal(10, query.Count);
                    Assert.Equal("fixture-key", Assert.Single(query.GetValues("api_key")));
                    Assert.Equal("9007199254740993", query["member_id"]);
                    Assert.Equal(parameters.RouteId, query["route_id"]);
                    Assert.Equal("0", query["course"]);
                    Assert.Equal("12.375", query["speed"]);
                    Assert.Equal("0", query["lat"]);
                    Assert.Equal("-73.5", query["lng"]);
                    Assert.Equal(parameters.DeviceType, query["device_type"]);
                    Assert.Equal(parameters.DeviceGuid, query["device_guid"]);
                    Assert.Equal("JSON", query["frm"]);
                    Assert.False(transport.ResponseStream.CanRead);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("")]
        [InlineData(null)]
        public void EncodesApiKeyAndOmitsUnsetFields(string apiKey)
        {
            using (var transport = new GpsTransport("{}", apiKey: apiKey))
            {
                var parameters = new RouteTrackingParameters { DeviceGuid = "fixture" };
                Assert.Equal("{}", transport.Manager.CreateRouteTracking(parameters, out var error));
                Assert.Empty(error);
                AssertPost(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(string.IsNullOrEmpty(apiKey) ? 2 : 3, query.Count);
                Assert.Equal("JSON", query["frm"]);
                Assert.Equal("fixture", query["device_guid"]);
                if (string.IsNullOrEmpty(apiKey)) Assert.Null(query.GetValues("api_key"));
                else Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(204, null)]
        [InlineData(200, "{\"status\":false,\"tx_id\":null}")]
        [InlineData(200, " Plain response\r\n")]
        public void ReturnsTheActualResponseTextEvenWhenItIsEmptyOrReportsFalse(int code, string payload)
        {
            using (var transport = new GpsTransport(payload, code))
            {
                Assert.Equal(payload ?? string.Empty, transport.Manager.CreateRouteTracking(
                    new RouteTrackingParameters(), out var error));
                Assert.Empty(error);
                AssertPost(transport);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void RejectsNullParametersBeforeAcquiringTransport()
        {
            using (var transport = new GpsTransport(SuccessfulBody))
            {
                Assert.Null(transport.Manager.CreateRouteTracking(null, out var error));
                Assert.Contains("parameters", error);
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData(400)]
        [InlineData(500)]
        public void ReportsHttpFailuresWithoutIncludingQueryOrResponseValues(int status)
        {
            using (var transport = new GpsTransport("fixture response detail", status, apiKey: "fixture private key"))
            {
                var parameters = new RouteTrackingParameters { DeviceGuid = "fixture private device" };
                Assert.Null(transport.Manager.CreateRouteTracking(parameters, out var error));
                Assert.Equal("Route tracking request failed (HTTP " + status + ").", error);
                AssertPost(transport);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("unavailable")]
        [InlineData("canceled")]
        public void ReportsTransportFailuresWithoutSendingAnotherRequest(string failure)
        {
            using (var transport = new GpsTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.CreateRouteTracking(new RouteTrackingParameters(), out var error));
                Assert.Equal("Route tracking request failed.", error);
                AssertPost(transport);
            }
        }

        [Fact]
        public void ExistingSetGpsStillUsesGetWithItsOriginalQueryAndTypedResponse()
        {
            using (var transport = new GpsTransport("{\"status\":true,\"tx_id\":\"legacy-tx\"}"))
            {
                var parameters = new GPSParameters { RouteId = "legacy-route", Format = "json" };
                var reply = transport.Manager.SetGPS(parameters, out var error);

                Assert.Empty(error);
                Assert.True(reply.Status);
                Assert.Equal("legacy-tx", reply.TX_ID);
                Assert.Equal(1, transport.Count);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(Path, transport.Uri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("legacy-route", query["route_id"]);
                Assert.Equal("json", query["format"]);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static void AssertPost(GpsTransport transport)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(Path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.True(transport.WasCancellable);
        }

        private sealed class GpsTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string payload;
            private readonly int status;
            private readonly string failure;
            private HttpResponseMessage response;

            internal Route4MeManager Manager { get; }
            internal int Count { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal bool HasBody { get; private set; }
            internal bool WasCancellable { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal GpsTransport(string payload, int status = 200, string apiKey = "fixture-key", string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://api.route4me.com") };
                Manager = new Route4MeManager(apiKey, authority =>
                {
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-legacy-gps-post.invalid");
                });
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                WasCancellable = cancellationToken.CanBeCanceled;
                if (failure == "unavailable") throw new HttpRequestException("Fixture transport failure.");
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));

                response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
                }
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
