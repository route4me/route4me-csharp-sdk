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
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteDestinationLookupTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void ReadsTheBareDestinationAndPreservesAdditionalValues(string culture)
        {
            const string payload = "{\"route_destination_id\":9007199254740993,\"route_id\":\"route-1\"," +
                "\"member_id\":4102444800,\"destination_name\":\"Depot \\\"East\\\"\",\"dst_lat\":37.7749," +
                "\"dst_lng\":-122.4194,\"is_visited\":true,\"is_departed\":false,\"is_depot\":false," +
                "\"timestamp_last_visited\":4102444800,\"departed_timestamp\":null," +
                "\"EXT_FIELD_custom_data\":\"{\\\"door\\\":\\\"east\\\"}\"," +
                "\"EXT_FIELD_cost\":0.1234567890123456789012345678,\"unknown\":{" +
                "\"observed_at\":\"2026-12-24T17:00:00+02:00\",\"values\":[true,0,null,\"日本語\"]}}";
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new DestinationTransport(payload))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var destination = manager.GetDestination(9007199254740993L, out var error);

                    Assert.Null(error);
                    Assert.Equal(9007199254740993L, (long)destination["route_destination_id"]);
                    Assert.Equal("route-1", (string)destination["route_id"]);
                    Assert.Equal(4102444800L, (long)destination["member_id"]);
                    Assert.Equal("Depot \"East\"", (string)destination["destination_name"]);
                    Assert.Equal(37.7749m, (decimal)destination["dst_lat"]);
                    Assert.Equal(-122.4194m, (decimal)destination["dst_lng"]);
                    Assert.Equal(JTokenType.Boolean, destination["is_visited"].Type);
                    Assert.True((bool)destination["is_visited"]);
                    Assert.False((bool)destination["is_departed"]);
                    Assert.False((bool)destination["is_depot"]);
                    Assert.Equal(4102444800L, (long)destination["timestamp_last_visited"]);
                    Assert.Equal(JTokenType.Null, destination["departed_timestamp"].Type);
                    Assert.Equal("{\"door\":\"east\"}", (string)destination["EXT_FIELD_custom_data"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)destination["EXT_FIELD_cost"]);
                    var unknown = Assert.IsType<JObject>(destination["unknown"]);
                    Assert.Equal(JTokenType.String, unknown["observed_at"].Type);
                    Assert.Equal("2026-12-24T17:00:00+02:00", (string)unknown["observed_at"]);
                    var values = Assert.IsType<JArray>(unknown["values"]);
                    Assert.True((bool)values[0]);
                    Assert.Equal(0, (int)values[1]);
                    Assert.Equal(JTokenType.Null, values[2].Type);
                    Assert.Equal("日本語", (string)values[3]);
                    Assert.Null(destination["data"]);
                    AssertRequest(transport, "9007199254740993");
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void PreservesDisplayFormattedFieldsAndNestedResources()
        {
            const string payload = "{\"route_destination_id\":42,\"is_visited\":\"Yes\",\"is_departed\":\"No\"," +
                "\"geofence_detected_service_time\":\"02h:30m\",\"running_distance\":\"12.34 mi\"," +
                "\"facilities\":[{\"name\":\"Loading bay\",\"future_field\":false}]," +
                "\"notes\":[{\"note_contents\":\"Gate code\",\"attachment\":null}]," +
                "\"custom_fields\":{\"priority\":\"high\",\"optional\":null}}";
            using (var transport = new DestinationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var destination = manager.GetDestination(42, out var error);

                Assert.Null(error);
                Assert.Equal(JTokenType.String, destination["is_visited"].Type);
                Assert.Equal("Yes", (string)destination["is_visited"]);
                Assert.Equal("No", (string)destination["is_departed"]);
                Assert.Equal("02h:30m", (string)destination["geofence_detected_service_time"]);
                Assert.Equal("12.34 mi", (string)destination["running_distance"]);
                Assert.Equal("Loading bay", (string)destination["facilities"][0]["name"]);
                Assert.False((bool)destination["facilities"][0]["future_field"]);
                Assert.Equal("Gate code", (string)destination["notes"][0]["note_contents"]);
                Assert.Equal(JTokenType.Null, destination["notes"][0]["attachment"].Type);
                Assert.Equal("high", (string)destination["custom_fields"]["priority"]);
                Assert.Equal(JTokenType.Null, destination["custom_fields"]["optional"].Type);
                AssertRequest(transport, "42");
            }
        }

        [Theory]
        [InlineData(0L, "0")]
        [InlineData(-1L, "-1")]
        [InlineData(2147483648L, "2147483648")]
        [InlineData(long.MaxValue, "9223372036854775807")]
        public void FormatsNumericPathIdsIndependentlyOfCulture(long id, string expected)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                culture.NumberFormat.NegativeSign = "negative";
                CultureInfo.CurrentCulture = culture;
                using (var transport = new DestinationTransport("{}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.NotNull(manager.GetDestination(id, out var error));
                    Assert.Null(error);
                    AssertRequest(transport, expected);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        public void PreservesEmptyAndNullResponses(string payload)
        {
            using (var transport = new DestinationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var destination = manager.GetDestination(42, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(destination);
                else Assert.Empty(destination.Properties());
                AssertRequest(transport, "42");
            }
        }

        [Theory]
        [InlineData("not-found")]
        [InlineData("validation")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("invalid-json")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "invalid-json" ? "{" : failure == "array" ? "[]" :
                failure == "scalar" ? "\"unexpected\"" : "{}";
            using (var transport = new DestinationTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetDestination(42, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "not-found") Assert.Contains("404", message);
                if (failure == "validation") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, "42");
            }
        }

        [Fact]
        public void LegacyAddressLookupKeepsItsEndpointAndTypedResponse()
        {
            const string payload = "{\"route_destination_id\":42,\"address\":\"Legacy address\",\"lat\":34.5,\"lng\":-45.25}";
            using (var transport = new DestinationTransport(payload))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var address = manager.GetAddress(new AddressParameters { RouteId = "route-1", RouteDestinationId = 42 }, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(42, address.RouteDestinationId);
                Assert.Equal("Legacy address", address.AddressString);
                Assert.Equal(34.5, address.Latitude);
                Assert.Equal(-45.25, address.Longitude);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api.v4/address.php", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("route-1", query["route_id"]);
                Assert.Equal("42", query["route_destination_id"]);
                Assert.False(transport.HasBody);
            }
        }

        private static void AssertRequest(DestinationTransport transport, string id)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/route-destinations/" + id, transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.False(transport.HasBody);
        }

        private sealed class DestinationTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public bool HasBody { get; private set; }

            public DestinationTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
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
                    failure == "validation" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK;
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
