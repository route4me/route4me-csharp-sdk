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
using Route4MeSDK.DataTypes;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AvoidanceZoneListTests
    {
        [Theory]
        [InlineData("circle")]
        [InlineData("rect")]
        [InlineData("poly")]
        [InlineData("future-shape")]
        public void ReadsTheResultsEnvelopeAndPreservesShapeStrings(string shape)
        {
            var payload = "{\"results\":[{\"territory_id\":\"zone-fixture\",\"territory_name\":\"Café area\"," +
                "\"territory_color\":\"000000\",\"member_id\":9007199254740993,\"territory\":{\"type\":\"" + shape +
                "\",\"data\":[\"38.204727,-85.202452\",\"1000\"]}},{\"member_id\":0,\"territory\":null},null]}";
            using (var transport = new ZoneTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAvoidanceZones(null, out var error);
                Assert.Null(error);
                Assert.Equal(3, response.Results.Length);
                var zone = response.Results[0];
                Assert.Equal("zone-fixture", zone.TerritoryId);
                Assert.Equal("Café area", zone.TerritoryName);
                Assert.Equal("000000", zone.TerritoryColor);
                Assert.Equal(9007199254740993L, zone.MemberId);
                Assert.Equal(shape, zone.Territory.Type);
                Assert.Equal(new[] { "38.204727,-85.202452", "1000" }, zone.Territory.Data);
                Assert.Equal(0L, response.Results[1].MemberId);
                Assert.Null(response.Results[1].TerritoryId);
                Assert.Null(response.Results[1].Territory);
                Assert.Null(response.Results[2]);
                AssertRequest(transport, 1);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NullOrEmptyOptionsOmitAllAreaFilters(bool nullOptions)
        {
            using (var transport = new ZoneTransport("{\"results\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAvoidanceZones(nullOptions ? null : new AvoidanceZoneListOptions(), out var error);
                Assert.Null(error);
                Assert.Empty(response.Results);
                AssertRequest(transport, 1);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void AreaFiltersUseInvariantNumbersAndLeaveTheOptionsUnchanged(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var options = new AvoidanceZoneListOptions
                {
                    PositionLatitude = 38.204727123456789m,
                    PositionLongitude = -85.202452m,
                    Distance = 1000.25m
                };
                using (var transport = new ZoneTransport("{\"results\":[]}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.NotNull(manager.GetAvoidanceZones(options, out var error));
                    Assert.Null(error);
                    AssertRequest(transport, 4);
                    var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
                    Assert.Equal("38.204727123456789", query["position_lat"]);
                    Assert.Equal("-85.202452", query["position_lng"]);
                    Assert.Equal("1000.25", query["distance"]);
                    Assert.Single(query.GetValues("position_lat"));
                    Assert.Single(query.GetValues("position_lng"));
                    Assert.Single(query.GetValues("distance"));
                    Assert.Equal(38.204727123456789m, options.PositionLatitude);
                    Assert.Equal(-85.202452m, options.PositionLongitude);
                    Assert.Equal(1000.25m, options.Distance);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("position_lat")]
        [InlineData("position_lng")]
        [InlineData("distance")]
        public void EachOptionalFilterCanSendAnExplicitZeroIndependently(string name)
        {
            var options = new AvoidanceZoneListOptions();
            if (name == "position_lat") options.PositionLatitude = 0;
            else if (name == "position_lng") options.PositionLongitude = 0;
            else options.Distance = 0;
            using (var transport = new ZoneTransport("{\"results\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAvoidanceZones(options, out var error));
                Assert.Null(error);
                AssertRequest(transport, 2);
                var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
                Assert.Equal("0", query[name]);
                Assert.Single(query.GetValues(name));
            }
        }

        [Theory]
        [InlineData("{\"results\":[]}")]
        [InlineData("{\"results\":null}")]
        [InlineData("{}")]
        [InlineData("null")]
        public void EmptyAndMissingResultsKeepTheirMeaning(string payload)
        {
            using (var transport = new ZoneTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAvoidanceZones(null, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(response);
                else if (payload.Contains("[]")) Assert.Empty(response.Results);
                else Assert.Null(response.Results);
                AssertRequest(transport, 1);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ResponseModelsRoundTripWithBothSdkSerializers(bool useNewtonsoft)
        {
            var original = new AvoidanceZoneListResponse
            {
                Results = new[]
                {
                    new AvoidanceZoneListItem
                    {
                        TerritoryId = "fixture", TerritoryName = "Area", TerritoryColor = "000000",
                        MemberId = 9007199254740993L,
                        Territory = new Territory { Type = "poly", Data = new[] { "0,0", "1,1", "0,1" } }
                    },
                    new AvoidanceZoneListItem { MemberId = 0 },
                    new AvoidanceZoneListItem(), null
                }
            };
            var json = useNewtonsoft
                ? R4MeUtils.SerializeObjectToJson(original, true)
                : R4MeUtils.SerializeObjectToJson(original);
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var response = useNewtonsoft
                    ? stream.ReadObjectNew<AvoidanceZoneListResponse>()
                    : stream.ReadObject<AvoidanceZoneListResponse>();
                Assert.Equal(4, response.Results.Length);
                Assert.Equal("fixture", response.Results[0].TerritoryId);
                Assert.Equal("Area", response.Results[0].TerritoryName);
                Assert.Equal("000000", response.Results[0].TerritoryColor);
                Assert.Equal(9007199254740993L, response.Results[0].MemberId);
                Assert.Equal("poly", response.Results[0].Territory.Type);
                Assert.Equal(original.Results[0].Territory.Data, response.Results[0].Territory.Data);
                Assert.Equal(0L, response.Results[1].MemberId);
                Assert.Null(response.Results[2].MemberId);
                Assert.Null(response.Results[2].Territory);
                Assert.Null(response.Results[3]);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("invalid-json")]
        [InlineData("invalid-member")]
        public void FailuresUseTheExistingErrorResponse(string failure)
        {
            var payload = failure == "invalid-json" ? "{broken" : failure == "invalid-member"
                ? "{\"results\":[{\"member_id\":\"not-an-integer\"}]}" : "{}";
            using (var transport = new ZoneTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAvoidanceZones(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, 1);
            }
        }

        [Fact]
        public void LegacyListKeepsItsEndpointAndArrayResponse()
        {
            using (var transport = new ZoneTransport("[{\"territory_id\":\"legacy\",\"member_id\":\"12\"," +
                "\"territory\":{\"type\":\"circle\",\"data\":[\"0,0\",\"1000\"]}}]"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var zones = manager.GetAvoidanceZones(new AvoidanceZoneQuery(), out var error);
                Assert.Equal(string.Empty, error);
                var zone = Assert.Single(zones);
                Assert.Equal("legacy", zone.TerritoryId);
                Assert.Equal("12", zone.MemberId);
                Assert.Equal("circle", zone.Territory.Type);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal("/api.v4/avoidance.php", transport.RequestUri.AbsolutePath);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static void AssertRequest(ZoneTransport transport, int queryCount)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/avoidance", transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(queryCount, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.False(transport.HasBody);
        }

        private sealed class ZoneTransport : HttpMessageHandler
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

            internal ZoneTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-avoidance-zones.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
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
