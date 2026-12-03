using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBarcodeExamplesTests
    {
        private const string RouteId = "00000000000000000000000000000001";

        [Theory]
        [InlineData("true")]
        [InlineData("\"true\"")]
        public void FirstPageReturnsScanFieldsAndCursorWithEitherStatusRepresentation(string statusJson)
        {
            var payload = "{\"status\":" + statusJson + ",\"data\":[{" +
                "\"route_id\":\"" + RouteId + "\",\"route_destination_id\":42," +
                "\"barcode\":\"BOX + café / 123\",\"scan_type\":\"QR-code\"," +
                "\"scanned_at\":\"2026-12-03 10:15:30\"},null],\"next_page_cursor\":\"next+/=\"}";
            using (var transport = new BarcodeTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAddressBarcodes(Parameters(), out var error);

                Assert.Null(error);
                Assert.Equal("true", response.Status);
                Assert.Equal("next+/=", response.NextPageData);
                Assert.Equal(2, response.Data.Length);
                var scan = response.Data[0];
                Assert.Equal(RouteId, scan.RouteId);
                Assert.Equal(42, scan.RouteDestinationId);
                Assert.Equal("BOX + café / 123", scan.Barcode);
                Assert.Equal("QR-code", scan.ScanType);
                Assert.Equal("2026-12-03 10:15:30", scan.ScannedAt);
                Assert.Null(response.Data[1]);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void NextPageSendsTheReturnedCursorAsOneQueryValue()
        {
            const string cursor = "next +/=?&api_key=other%#日本語";
            using (var transport = new BarcodeTransport("{\"status\":true,\"data\":[],\"next_page_cursor\":null}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAddressBarcodes(Parameters(cursor), out var error);

                Assert.Null(error);
                Assert.Equal("true", response.Status);
                Assert.Empty(response.Data);
                Assert.Null(response.NextPageData);
                AssertRequest(transport, cursor);
                Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            }
        }

        [Theory]
        [InlineData("{\"status\":true,\"data\":[]}")]
        [InlineData("{\"status\":true,\"data\":null}")]
        [InlineData("null")]
        public void EmptyAndNullResponsesRemainAvailableToTheExample(string payload)
        {
            using (var transport = new BarcodeTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAddressBarcodes(Parameters(), out var error);

                Assert.Null(error);
                if (payload == "null") Assert.Null(response);
                else
                {
                    Assert.Equal("true", response.Status);
                    Assert.Null(response.NextPageData);
                    if (payload.Contains("[]")) Assert.Empty(response.Data);
                    else Assert.Null(response.Data);
                }
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        public void RequestFailuresReturnTheExistingErrorResponse(string failure)
        {
            using (var transport = new BarcodeTransport("{}", failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBarcodes(Parameters(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.Contains(failure == "http" ? "406" : "Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SaveSendsTheExampleFieldsUsingTheDocumentedFormats(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new BarcodeTransport("{\"status\":true}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var parameters = SaveParameters();
                    var response = manager.SaveAddressBarcodes(parameters, out var error);

                    Assert.Null(error);
                    Assert.True(response.status);
                    AssertPostRequest(transport);
                    JObject body;
                    using (var text = new StringReader(transport.Body))
                    using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                        body = JObject.Load(reader);
                    Assert.Equal(3, body.Count);
                    Assert.Equal(RouteId, body["route_id"].Value<string>());
                    Assert.Equal(42, body["route_destination_id"].Value<int>());
                    var scan = (JObject)Assert.Single((JArray)body["barcodes"]);
                    Assert.Equal(7, scan.Count);
                    Assert.Equal("BOX + café / 123", scan["barcode"].Value<string>());
                    Assert.Equal("QR-code", scan["scan_type"].Value<string>());
                    Assert.Equal(40.7128, scan["lat"].Value<double>());
                    Assert.Equal(-74.006, scan["lng"].Value<double>());
                    Assert.Null(scan["lan"]);
                    Assert.Equal(1767225600L, scan["timestamp_date"].Value<long>());
                    Assert.Equal(1767225600L, scan["timestamp_utc"].Value<long>());
                    Assert.Equal(JTokenType.String, scan["scanned_at"].Type);
                    Assert.Equal("2026-01-01 00:00:00", scan["scanned_at"].Value<string>());
                    Assert.Equal(-74.006, parameters.Barcodes[0].Longitude);
                    Assert.Equal("2026-01-01 00:00:00", parameters.Barcodes[0].ScannedAt);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("{\"status\":false}", false)]
        [InlineData("null", null)]
        public void SaveFalseAndNullResponsesRemainAvailableToTheExample(string payload, bool? expectedStatus)
        {
            using (var transport = new BarcodeTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.SaveAddressBarcodes(SaveParameters(), out var error);
                Assert.Null(error);
                if (expectedStatus.HasValue) Assert.Equal(expectedStatus.Value, response.status);
                else Assert.Null(response);
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        public void SaveFailuresReturnTheExistingErrorResponse(string failure)
        {
            const string payload = "{\"status\":false,\"code\":406,\"messages\":{\"barcodes\":[\"Fixture rejected\"]}}";
            using (var transport = new BarcodeTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.SaveAddressBarcodes(SaveParameters(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "http")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["barcodes"]));
                }
                else Assert.Contains("Fixture transport failed", Assert.Single(error.Messages["Error"]));
                AssertPostRequest(transport);
            }
        }

        private static SaveAddressBarcodesParameters SaveParameters()
        {
            var scanTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var unixSeconds = scanTime.ToUnixTimeSeconds();
            return new SaveAddressBarcodesParameters
            {
                RouteId = RouteId,
                RouteDestinationId = 42,
                Barcodes = new[]
                {
                    new BarcodeDataRequest
                    {
                        Barcode = "BOX + café / 123", ScanType = "QR-code",
                        Latitude = 40.7128, Longitude = -74.006,
                        TimestampDate = unixSeconds, TimestampUtc = unixSeconds,
                        ScannedAt = scanTime.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    }
                }
            };
        }

        private static GetAddressBarcodesParameters Parameters(string cursor = null)
        {
            return new GetAddressBarcodesParameters
            {
                RouteId = RouteId, RouteDestinationId = 42, Limit = 10, Cursor = cursor
            };
        }

        private static void AssertRequest(BarcodeTransport transport, string cursor = null)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-barcodes", transport.RequestUri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(cursor == null ? 4 : 5, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(RouteId, query["route_id"]);
            Assert.Equal("42", query["route_destination_id"]);
            Assert.Equal("10", query["limit"]);
            Assert.Equal(cursor, query["cursor"]);
            if (cursor != null) Assert.Single(query.GetValues("cursor"));
            Assert.False(transport.HasBody);
        }

        private static void AssertPostRequest(BarcodeTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-barcodes", transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.True(transport.HasBody);
            Assert.Equal("application/json", transport.MediaType);
            Assert.NotNull(transport.Body);
        }

        private sealed class BarcodeTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri RequestUri;
            internal int RequestCount;
            internal bool HasBody;
            internal string Body;
            internal string MediaType;

            internal BarcodeTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-barcode-example.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                MediaType = request.Content?.Headers.ContentType?.MediaType;
                if (failure == "transport")
                    throw new HttpRequestException("Fixture transport failed");
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return response;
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
