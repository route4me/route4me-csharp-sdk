using System;
using System.Collections.Specialized;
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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TerritoryListV5Tests
    {
        private const string FixtureKey = "synthetic +&?=/ key 日本語";
        private const string ListPath = "/modules/api/v5.0/territories";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PreservesBothPublishedShapesAndAllTerritoryFields(bool enveloped)
        {
            const string rows = "[{\"territory_id\":\"area-1\",\"territory_name\":\"Café 北\"," +
                "\"territory\":{\"type\":\"polygon\",\"data\":[\"0,1\",\"1,0\",\"2,0\"]}," +
                "\"addresses\":[9007199254740993,\"43\"],\"orders\":[9007199254740995],\"addresses_count\":2," +
                "\"orders_count\":0,\"other\":{\"at\":\"2030-01-01T00:00:00+02:00\"," +
                "\"precision\":0.1234567890123456789012345678,\"values\":[null,false,{},[]]}}]";
            var json = enveloped ? "{\"results\":" + rows + ",\"metadata\":{\"future\":true}}" : rows;
            using (var transport = new TerritoryTransport(json))
            {
                var response = transport.Manager.ListTerritories(
                    new TerritoryListParameters { IncludeAddresses = true }, out var error);

                Assert.Null(error);
                Assert.Equal(enveloped ? JTokenType.Object : JTokenType.Array, response.Type);
                Assert.True(JToken.DeepEquals(JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                }), response));
                var territory = enveloped ? response["results"][0] : response[0];
                Assert.Equal(9007199254740993L, (long)territory["addresses"][0]);
                Assert.Equal(JTokenType.String, territory["addresses"][1].Type);
                Assert.Equal(JTokenType.String, territory["other"]["at"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)territory["other"]["precision"]);
                var query = AssertV5Request(transport);
                Assert.Equal(2, query.Count);
                Assert.Equal("1", Assert.Single(query.GetValues("addresses")));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnsetOptionsOmitAllFilters(bool useNull)
        {
            using (var transport = new TerritoryTransport("{\"results\":[]}"))
            {
                var result = transport.Manager.ListTerritories(
                    useNull ? null : new TerritoryListParameters(), out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["results"]));
                Assert.Single(AssertV5Request(transport).AllKeys);
            }
        }

        [Fact]
        public void SendsDocumentedFiltersWithInvariantCoordinatesAndNumericBooleanFlags()
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
                culture.NumberFormat.NegativeSign = "minus";
                CultureInfo.CurrentCulture = culture;
                using (var transport = new TerritoryTransport("{\"results\":[]}"))
                {
                    transport.Manager.ListTerritories(new TerritoryListParameters
                    {
                        Latitude = 0,
                        Longitude = -117.23456789,
                        Date = "2030-01-01",
                        ScheduledStart = "2030-01-01 01:00+02:00",
                        ScheduledEnd = "2030-01-02 03:00+02:00",
                        IncludeAddresses = true,
                        IncludeOrders = false,
                        IncludeAddressCount = false,
                        IncludeOrderCount = true
                    }, out var error);

                    Assert.Null(error);
                    var query = AssertV5Request(transport);
                    Assert.Equal(10, query.Count);
                    Assert.Equal("0", query["lat"]);
                    Assert.Equal("-117.23456789", query["lng"]);
                    Assert.Equal("2030-01-01", query["date"]);
                    Assert.Equal("2030-01-01 01:00+02:00", query["scheduled_start"]);
                    Assert.Equal("2030-01-02 03:00+02:00", query["scheduled_end"]);
                    Assert.Equal("1", query["addresses"]);
                    Assert.Equal("0", query["orders"]);
                    Assert.Equal("0", query["addresses_count"]);
                    Assert.Equal("1", query["orders_count"]);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void ExplicitFalseAndEmptyTextAreSent()
        {
            using (var transport = new TerritoryTransport("[]"))
            {
                transport.Manager.ListTerritories(new TerritoryListParameters
                {
                    IncludeAddresses = false,
                    IncludeOrderCount = false,
                    Date = ""
                }, out var error);

                Assert.Null(error);
                var query = AssertV5Request(transport);
                Assert.Equal(4, query.Count);
                Assert.Equal("0", query["addresses"]);
                Assert.Equal("0", query["orders_count"]);
                Assert.Equal(string.Empty, query["date"]);
            }
        }

        [Theory]
        [InlineData("[]", JTokenType.Array)]
        [InlineData("{}", JTokenType.Object)]
        [InlineData("{\"results\":[]}", JTokenType.Object)]
        [InlineData("null", JTokenType.Null)]
        [InlineData("", JTokenType.Null)]
        [InlineData(" \t\r\n", JTokenType.Null)]
        public void PreservesEmptyContainersAndAbsentReplies(string json, JTokenType expectedType)
        {
            using (var transport = new TerritoryTransport(json))
            {
                var result = transport.Manager.ListTerritories(null, out var error);

                Assert.Null(error);
                if (expectedType == JTokenType.Null) Assert.Null(result);
                else
                {
                    Assert.Equal(expectedType, result.Type);
                    Assert.True(JToken.DeepEquals(JToken.Parse(json), result));
                }
                AssertSingleQueryKey(transport);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("42")]
        [InlineData("true")]
        [InlineData("{}[]")]
        public void MalformedOrNonListResponsesHaveAFixedError(string json)
        {
            using (var transport = new TerritoryTransport(json))
            {
                Assert.Null(transport.Manager.ListTerritories(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal("V5 territory list response was not a JSON object or array.",
                    Assert.Single(error.Messages["Error"]));
                AssertSingleQueryKey(transport);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.NotAcceptable, false)]
        [InlineData(HttpStatusCode.ServiceUnavailable, false)]
        [InlineData(HttpStatusCode.OK, true)]
        public void RequestFailuresDoNotIncludeCredentialsOrResponseBody(HttpStatusCode status, bool fail)
        {
            using (var transport = new TerritoryTransport(FixtureKey, status, fail))
            {
                Assert.Null(transport.Manager.ListTerritories(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal("V5 territory list request failed.", Assert.Single(error.Messages["Error"]));
                AssertSingleQueryKey(transport);
            }
        }

        [Fact]
        public void MissingManagerKeyDoesNotAddAnApiKeyOrOtherQueryFields()
        {
            using (var transport = new TerritoryTransport("[]", key: null))
            {
                Assert.Empty(Assert.IsType<JArray>(transport.Manager.ListTerritories(null, out var error)));
                Assert.Null(error);
                AssertRequest(transport, "https://wh.route4me.com", ListPath);
                Assert.Empty(HttpUtility.ParseQueryString(transport.RequestUri.Query).AllKeys);
            }
        }

        [Fact]
        public void ExistingV4TerritoryListKeepsItsEndpointAndTypedResult()
        {
            using (var transport = new TerritoryTransport("[{\"territory_id\":\"area-1\",\"territory_name\":\"Depot\"}]"))
            {
                var manager = new Route4MeManager("fixture-v4-key", transport.Acquire);
                var territories = manager.GetTerritories(new AvoidanceZoneQuery { TerritoryId = "area-1" }, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal("Depot", Assert.Single(territories).TerritoryName);
                AssertRequest(transport, "https://api.route4me.com", "/api.v4/territory.php");
                var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-v4-key", query["api_key"]);
                Assert.Equal("area-1", query["territory_id"]);
            }
        }

        private static void AssertSingleQueryKey(TerritoryTransport transport)
        {
            Assert.Single(AssertV5Request(transport).AllKeys);
        }

        private static NameValueCollection AssertV5Request(TerritoryTransport transport)
        {
            AssertRequest(transport, "https://wh.route4me.com", ListPath);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(FixtureKey, Assert.Single(query.GetValues("api_key")));
            return query;
        }

        private static void AssertRequest(TerritoryTransport transport, string authority, string path)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(authority, transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
        }

        private sealed class TerritoryTransport : HttpMessageHandler
        {
            private readonly string json;
            private readonly HttpStatusCode status;
            private readonly bool fail;
            private readonly HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal int RequestCount;
            internal int AcquireCount;
            internal string Authority;
            internal Uri RequestUri;
            internal HttpMethod Method;
            internal bool HasBody;
            internal bool HasAuthorization;

            internal TerritoryTransport(string json, HttpStatusCode status = HttpStatusCode.OK, bool fail = false,
                string key = FixtureKey)
            {
                this.json = json;
                this.status = status;
                this.fail = fail;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://offline.invalid") };
                Manager = new Route4MeManagerV5(key, Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(client, "offline-v5-territory-list.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                if (fail)
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException(request.RequestUri.ToString()));

                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json)))
                };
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
