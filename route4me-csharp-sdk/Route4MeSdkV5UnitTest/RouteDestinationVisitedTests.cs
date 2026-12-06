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
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteDestinationVisitedTests
    {
        private const string RouteId = "0123456789abcdef0123456789abcdef";
        private const long DestinationId = 9007199254740993L;
        private const decimal Latitude = 12.123456789012345678901234567m;
        private const decimal Longitude = -74.123456789012345678901234567m;
        private const string Path = "/modules/api/v5.0/route-destinations";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void PreservesThePublishedRequestAndCompleteDestination(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "{\"route_destination_id\":9007199254740993,\"route_id\":\"fixture-route\"," +
                    "\"original_route_id\":\"fixture-original\",\"member_id\":9007199254740994," +
                    "\"destination_name\":\"Fixture café 日本語\",\"dst_lat\":12.123456789012345678901234567," +
                    "\"dst_lng\":-74.123456789012345678901234567,\"is_visited\":true,\"is_departed\":false," +
                    "\"timestamp_last_visited\":4102444800,\"lat_last_visited\":0,\"lng_last_visited\":0," +
                    "\"optimization_problem_id\":\"fixture-optimization\",\"EXT_FIELD_custom_data\":\"{\\\"x\\\":false}\"," +
                    "\"json_custom_data\":\"{}\",\"future\":{\"created\":\"2030-01-01T10:15:30+02:00\"," +
                    "\"values\":[null,false,0,{},[]]},\"nullable\":null}";
                using (var transport = new VisitTransport(payload))
                {
                    var result = transport.Manager.MarkRouteDestinationVisited(RouteId, DestinationId,
                        Latitude, Longitude, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                    Assert.Equal(DestinationId, (long)result["route_destination_id"]);
                    Assert.Equal(4102444800L, (long)result["timestamp_last_visited"]);
                    Assert.Equal(Latitude, (decimal)result["dst_lat"]);
                    Assert.Equal(Longitude, (decimal)result["dst_lng"]);
                    Assert.True((bool)result["is_visited"]);
                    Assert.False((bool)result["is_departed"]);
                    Assert.Equal(JTokenType.String, result["future"]["created"].Type);
                    Assert.Equal(JTokenType.Null, result["nullable"].Type);
                    AssertVisitRequest(transport, RouteId, DestinationId, Latitude, Longitude);
                    Assert.False(transport.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(long.MinValue)]
        [InlineData(0L)]
        [InlineData(long.MaxValue)]
        public void SendsIntegerDestinationIdsForServerValidation(long id)
        {
            using (var transport = new VisitTransport("{}"))
            {
                Assert.NotNull(transport.Manager.MarkRouteDestinationVisited(RouteId, id, 0m, 0m, out var error));
                Assert.Null(error);
                AssertVisitRequest(transport, RouteId, id, 0m, 0m);
            }
        }

        [Theory]
        [InlineData("route/with?query&value=#fragment")]
        [InlineData("route \"quoted\" \\ café 日本語")]
        [InlineData(" route with spaces ")]
        public void RetainsRouteIdsOnlyInTheJsonBody(string routeId)
        {
            using (var transport = new VisitTransport("{}"))
            {
                Assert.NotNull(transport.Manager.MarkRouteDestinationVisited(routeId, DestinationId, 0m, 0m, out var error));
                Assert.Null(error);
                AssertVisitRequest(transport, routeId, DestinationId, 0m, 0m);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RejectsMissingRouteIdsBeforeTransport(string routeId)
        {
            using (var transport = new VisitTransport("{}"))
            {
                Assert.Null(transport.Manager.MarkRouteDestinationVisited(routeId, DestinationId, 0m, 0m, out var error));
                Assert.False(error.Status);
                Assert.Contains("route ID is required", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("0", "0")]
        [InlineData("-90", "-180")]
        [InlineData("90", "180")]
        public void KeepsZeroAndBoundaryCoordinatesAsNumbers(string lat, string lng)
        {
            var latitude = decimal.Parse(lat, CultureInfo.InvariantCulture);
            var longitude = decimal.Parse(lng, CultureInfo.InvariantCulture);
            using (var transport = new VisitTransport("{}"))
            {
                Assert.NotNull(transport.Manager.MarkRouteDestinationVisited(RouteId, DestinationId,
                    latitude, longitude, out var error));
                Assert.Null(error);
                AssertVisitRequest(transport, RouteId, DestinationId, latitude, longitude);
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(204, "")]
        [InlineData(200, "null")]
        [InlineData(200, "{}")]
        [InlineData(200, " \t\r\n")]
        public void EmptySuccessfulResponsesDoNotInventSuccess(int status, string payload)
        {
            using (var transport = new VisitTransport(payload, status: status))
            {
                var result = transport.Manager.MarkRouteDestinationVisited(RouteId, DestinationId, 0m, 0m, out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertVisitRequest(transport, RouteId, DestinationId, 0m, 0m);
            }
        }

        [Theory]
        [InlineData("{\"is_visited\":]}")]
        [InlineData("[]")]
        [InlineData("true")]
        public void InvalidJsonKeepsTheExistingErrorShape(string payload)
        {
            using (var transport = new VisitTransport(payload))
            {
                Assert.Null(transport.Manager.MarkRouteDestinationVisited(RouteId, DestinationId, 0m, 0m, out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertVisitRequest(transport, RouteId, DestinationId, 0m, 0m);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(404, true)]
        [InlineData(404, false)]
        [InlineData(406, true)]
        [InlineData(406, false)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresKeepStructuredAndRawErrorConventions(int status, bool streamContent)
        {
            var payload = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"route_id\":[\"Fixture rejected\"]}}"
                : "{\"error\":\"Fixture failure\"}";
            using (var transport = new VisitTransport(payload, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.MarkRouteDestinationVisited(RouteId, DestinationId, 0m, 0m, out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["route_id"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertVisitRequest(transport, RouteId, DestinationId, 0m, 0m);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new VisitTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.MarkRouteDestinationVisited(RouteId, DestinationId, 0m, 0m, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertVisitRequest(transport, RouteId, DestinationId, 0m, 0m);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Fact]
        public void ExistingLegacyVisitedMethodKeepsItsGetAndCount()
        {
            using (var transport = new VisitTransport("\"1\""))
            {
                var legacy = new Route4MeManager("fixture-key", transport.Acquire);
                Assert.Equal(1, legacy.MarkAddressVisited(new AddressParameters
                {
                    RouteId = RouteId, AddressId = 42, IsVisited = true
                }, out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal("/actions/address/update_address_visited.php", transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(6, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(RouteId, query["route_id"]);
                Assert.Equal("42", query["address_id"]);
                Assert.Equal("1", query["member_id"]);
                Assert.Equal("1", query["is_visited"]);
                Assert.Equal("0", query["is_departed"]);
                Assert.Null(query["route_destination_id"]);
            }
        }

        [Fact]
        public void ExistingDestinationLookupKeepsItsGetAndFullResponse()
        {
            using (var transport = new VisitTransport("{\"route_destination_id\":42,\"is_visited\":false}"))
            {
                var result = transport.Manager.GetDestination(42L, out var error);
                Assert.Null(error);
                Assert.Equal(42L, (long)result["route_destination_id"]);
                Assert.False((bool)result["is_visited"]);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(Path + "/42", transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                AssertCommonRequest(transport);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DeleteReturnsThePublishedDestinationAndUsesNoBody(bool streamContent)
        {
            const string payload = "{\"route_destination_id\":9007199254740993,\"route_id\":\"fixture-route\"," +
                "\"destination_name\":\"Fixture café 日本語\",\"dst_lat\":12.123456789012345678901234567," +
                "\"is_visited\":false,\"EXT_FIELD_custom_data\":\"{\\\"x\\\":false}\"," +
                "\"future\":{\"at\":\"2030-01-01T10:15:30+02:00\",\"values\":[null,0,false,{}]}}";
            using (var transport = new VisitTransport(payload, streamContent: streamContent))
            {
                var result = transport.Manager.DeleteRouteDestination(DestinationId, out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal(DestinationId, result["route_destination_id"].Value<long>());
                Assert.Equal(Latitude, result["dst_lat"].Value<decimal>());
                Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                AssertDeleteRequest(transport, DestinationId);
                if (streamContent) Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData(long.MaxValue, "fixture /?&=+# café 日本語 %26")]
        [InlineData(long.MinValue, null)]
        [InlineData(0L, "")]
        public void DeleteFormatsThePathIdAndQueryKeyExactly(long id, string apiKey)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                culture.NumberFormat.NegativeSign = "minus";
                CultureInfo.CurrentCulture = culture;
                using (var transport = new VisitTransport("{}", apiKey: apiKey))
                {
                    Assert.Empty(transport.Manager.DeleteRouteDestination(id, out var error));
                    Assert.Null(error);
                    AssertDeleteRequest(transport, id, apiKey);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(204, null)]
        [InlineData(200, "null")]
        [InlineData(200, "{}")]
        [InlineData(200, " \t\r\n")]
        public void DeletePreservesEmptyAndNullSuccessfulResponses(int status, string payload)
        {
            using (var transport = new VisitTransport(payload, status: status))
            {
                var result = transport.Manager.DeleteRouteDestination(DestinationId, out var error);

                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertDeleteRequest(transport, DestinationId);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("true")]
        public void DeleteMapsMalformedAndNonObjectResponses(string payload)
        {
            using (var transport = new VisitTransport(payload))
            {
                Assert.Null(transport.Manager.DeleteRouteDestination(DestinationId, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(Assert.Single(error.Messages["Error"]));
                AssertDeleteRequest(transport, DestinationId);
            }
        }

        [Theory]
        [InlineData(406, true, true)]
        [InlineData(406, false, true)]
        [InlineData(406, true, false)]
        [InlineData(404, false, false)]
        [InlineData(500, true, false)]
        public void DeletePreservesHttpErrorCodeAndValidationDetails(int status, bool streamContent, bool structured)
        {
            var payload = structured
                ? "{\"status\":false,\"code\":406,\"messages\":{\"Id\":[\"Invalid destination ID\"]}}"
                : status == 406 ? "{\"status\":false,\"code\":406}" : "{\"error\":\"Fixture failure\"}";
            using (var transport = new VisitTransport(payload, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.DeleteRouteDestination(DestinationId, out var error));
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                if (structured) Assert.Equal("Invalid destination ID", Assert.Single(error.Messages["Id"]));
                else Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                AssertDeleteRequest(transport, DestinationId);
                if (streamContent) Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void DeleteRetainsTransportErrorReporting(string failure)
        {
            using (var transport = new VisitTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.DeleteRouteDestination(DestinationId, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.NotEmpty(message);
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertDeleteRequest(transport, DestinationId);
            }
        }

        [Fact]
        public void ExistingLegacyDestinationRemovalKeepsItsEndpointAndQuery()
        {
            using (var transport = new VisitTransport("{\"deleted\":true,\"route_destination_id\":42}"))
            {
                var legacy = new Route4MeManager("fixture-key", transport.Acquire);

                Assert.True(legacy.RemoveRouteDestination(RouteId, 42, out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Delete, transport.Method);
                Assert.Equal("/api.v4/address.php", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(RouteId, query["route_id"]);
                Assert.Equal("42", query["route_destination_id"]);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            }) return JToken.ReadFrom(reader);
        }

        private static void AssertVisitRequest(VisitTransport transport, string routeId, long id, decimal lat, decimal lng)
        {
            AssertCommonRequest(transport);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal(Path, transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            var body = (JObject)ParseJson(transport.Body);
            Assert.Equal(5, body.Count);
            Assert.Equal(JTokenType.String, body["route_id"].Type);
            Assert.Equal(routeId, (string)body["route_id"]);
            Assert.Equal(JTokenType.Integer, body["route_destination_id"].Type);
            Assert.Equal(id, (long)body["route_destination_id"]);
            Assert.Equal(JTokenType.Boolean, body["is_visited"].Type);
            Assert.True((bool)body["is_visited"]);
            Assert.Equal(JTokenType.Float, body["lat"].Type);
            Assert.Equal(JTokenType.Float, body["lng"].Type);
            Assert.Equal(lat, (decimal)body["lat"]);
            Assert.Equal(lng, (decimal)body["lng"]);
        }

        private static void AssertDeleteRequest(VisitTransport transport, long id, string apiKey = "fixture-key")
        {
            AssertCommonRequest(transport, apiKey);
            Assert.Equal(HttpMethod.Delete, transport.Method);
            Assert.Equal(Path + "/" + id.ToString(CultureInfo.InvariantCulture), transport.Uri.AbsolutePath);
            Assert.Null(transport.MediaType);
            Assert.Null(transport.Body);
            Assert.Null(transport.RequestStream);
        }

        private static void AssertCommonRequest(VisitTransport transport, string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey))
                Assert.Empty(query.AllKeys);
            else
            {
                Assert.Single(query.AllKeys);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class VisitTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private readonly int status;
            private readonly bool streamContent;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string Accept;
            internal string MediaType;
            internal string Charset;
            internal Stream RequestStream;
            internal TrackingStream ResponseStream;

            internal VisitTransport(string payload, string failure = null, int status = 200, bool streamContent = true,
                string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                this.streamContent = streamContent;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-route-destination-visited.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload == null) return response;
                if (streamContent)
                {
                    ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
                }
                else response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                return response;
            }

            public void Dispose() { response?.Dispose(); Client?.Dispose(); }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly VisitTransport owner;
                internal FakeHandler(VisitTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed;
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
