using System;
using System.IO;
using System.Linq;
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
    public class RouteUserLocationsTests
    {
        private const string RouteId = "route/? +&雪";
        private const string ExampleKey = "synthetic +&?=/ key 日本語";
        private const string SearchQuery = " North & West /+?= #雪 ";

        [Fact]
        public void FiltersOnlyMatchingPositionsAndRetainsMembersAndTheirFields()
        {
            const string json = "[{\"member_data\":{\"member_id\":9007199254740993,\"future\":\"Café\"}," +
                "\"from_cache\":false,\"future\":[{},null],\"tracking\":[{\"route_id\":\"route/? +&雪\",\"device_id\":\"first\"," +
                "\"other\":{\"ratio\":0.1234567890123456789012345678,\"at\":\"2030-01-01T10:15:30+02:00\"}}," +
                "{\"route_id\":\"ROUTE/? +&雪\",\"device_id\":\"different-case\"},null," +
                "{\"route_id\":\"other\",\"device_id\":\"different-route\"}," +
                "{\"route_id\":\"route/? +&雪\",\"device_id\":\"last\",\"other\":{\"extra\":true}}]}," +
                "{\"member_data\":{\"member_id\":\"9007199254740997\"},\"tracking\":{\"route_id\":\"route/? +&雪\"," +
                "\"device_id\":\"single\",\"status\":0}},{\"member_data\":{\"member_id\":42}," +
                "\"tracking\":[{\"route_id\":\"other\"}]},{\"tracking\":null}]";
            using (var transport = new LocationTransport(json))
            {
                var rows = transport.Manager.GetUserLocationsForRoute(RouteId, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(2, rows.Length);
                Assert.All(rows, row => Assert.Null(row.Parent));
                var positions = Assert.IsType<JArray>(rows[0]["tracking"]);
                Assert.Equal(new[] { "first", "last" }, positions.Select(position => (string)position["device_id"]));
                Assert.Equal(9007199254740993L, (long)rows[0]["member_data"]["member_id"]);
                Assert.Equal("Café", (string)rows[0]["member_data"]["future"]);
                Assert.False((bool)rows[0]["from_cache"]);
                Assert.Equal(JTokenType.Null, rows[0]["future"][1].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)positions[0]["other"]["ratio"]);
                Assert.Equal(JTokenType.String, positions[0]["other"]["at"].Type);
                Assert.True((bool)positions[1]["other"]["extra"]);
                Assert.Equal("9007199254740997", (string)rows[1]["member_data"]["member_id"]);
                var singlePosition = Assert.IsType<JObject>(rows[1]["tracking"]);
                Assert.Equal("single", (string)singlePosition["device_id"]);
                Assert.Equal(0, (int)singlePosition["status"]);
                AssertRouteLookup(transport);
            }
        }

        [Fact]
        public void KeyedMembersAreReturnedInOrdinalKeyOrderWithNoExcludedParents()
        {
            const string json = "{\"2\":{\"tracking\":[{\"route_id\":\"route/? +&雪\"}],\"extra\":{\"name\":\"second\"}}," +
                "\"ignore\":{\"tracking\":{\"route_id\":\"elsewhere\"}}," +
                "\"10\":{\"tracking\":{\"route_id\":\"route/? +&雪\"},\"extra\":{\"name\":\"first\"}},\"skip\":null}";
            using (var transport = new LocationTransport(json))
            {
                var rows = transport.Manager.GetUserLocationsForRoute(RouteId, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(new[] { "first", "second" }, rows.Select(row => (string)row["extra"]["name"]));
                Assert.IsType<JObject>(rows[0]["tracking"]);
                Assert.Single(Assert.IsType<JArray>(rows[1]["tracking"]));
                Assert.All(rows, row => Assert.Null(row.Parent));
                AssertRouteLookup(transport);
            }
        }

        [Theory]
        [InlineData("[{\"tracking\":{\"route_id\":\"different-route\"}},{\"tracking\":[]},{},null]")]
        [InlineData("[]")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptyAndNonmatchingResponsesReturnAnEmptyArray(string json)
        {
            using (var transport = new LocationTransport(json))
            {
                Assert.Empty(transport.Manager.GetUserLocationsForRoute(RouteId, out var error));
                Assert.Equal(string.Empty, error);
                AssertRouteLookup(transport);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void MissingRouteIdFailsWithoutAnyRequest(string routeId)
        {
            using (var transport = new LocationTransport("[]"))
            {
                Assert.Null(transport.Manager.GetUserLocationsForRoute(routeId, out var error));
                Assert.Equal("A route ID is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{malformed")]
        [InlineData("42")]
        [InlineData("[true]")]
        [InlineData("{\"member\":17}")]
        [InlineData("[{\"tracking\":false}]")]
        [InlineData("[{\"tracking\":[42]}]")]
        [InlineData("[{\"tracking\":{\"route_id\":42}}]")]
        public void MalformedStructuresReturnAFixedError(string json)
        {
            using (var transport = new LocationTransport(json))
            {
                Assert.Null(transport.Manager.GetUserLocationsForRoute(RouteId, out var error));
                Assert.Equal("User location response has an invalid JSON structure.", error);
                AssertRouteLookup(transport);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Forbidden, false)]
        [InlineData(HttpStatusCode.ServiceUnavailable, false)]
        [InlineData(HttpStatusCode.OK, true)]
        public void LookupFailuresDoNotExposeAccountDataOrCredentials(HttpStatusCode status, bool transportFails)
        {
            using (var transport = new LocationTransport(ExampleKey + " " + RouteId, status, transportFails))
            {
                Assert.Null(transport.Manager.GetUserLocationsForRoute(RouteId, out var error));
                Assert.Equal("User location request failed.", error);
                AssertRouteLookup(transport);
            }
        }

        [Fact]
        public void NetworkRequestOmitsTheKeyWhenTheManagerHasNone()
        {
            using (var transport = new LocationTransport("[]", key: null))
            {
                Assert.Empty(transport.Manager.GetUserLocationsForRoute(RouteId, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport);
                Assert.Empty(HttpUtility.ParseQueryString(transport.RequestUri.Query).AllKeys);
            }
        }

        [Fact]
        public void ExistingUserLocationSearchKeepsItsTypedResponseAndQuery()
        {
            using (var transport = new LocationTransport("[{\"tracking\":{},\"from_cache\":true}]", key: "fixture-key"))
            {
                var parameters = new GenericParameters();
                parameters.ParametersCollection.Add("query", "North & West");
                var locations = transport.Manager.GetUserLocations(parameters, out var error);

                Assert.Equal(string.Empty, error);
                var location = Assert.Single(locations);
                Assert.True(location.FromCache == true);
                Assert.NotNull(location.UserTracking);
                AssertRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", Assert.Single(query.GetValues("api_key")));
                Assert.Equal("North & West", Assert.Single(query.GetValues("query")));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RawSearchPreservesTheRootShapeAndCompleteMemberFields(bool keyed)
        {
            const string first = "{\"member_data\":{\"member_id\":9007199254740993,\"extra\":\"Café\"}," +
                "\"tracking\":{\"route_id\":\"route-a\",\"other\":{\"date\":\"2030-01-01T00:00:00Z\"}},\"from_cache\":false}";
            const string second = "{\"member_data\":{\"member_id\":\"9007199254740997\"},\"tracking\":[" +
                "{\"route_id\":\"route-b\",\"precision\":0.1234567890123456789012345678},null]," +
                "\"other\":[null,false,{},[]]}";
            var json = keyed ? "{\"02\":" + first + ",\"10\":" + second + "}" : "[" + first + "," + second + "]";
            using (var transport = new LocationTransport(json))
            {
                var response = transport.Manager.SearchUserLocations(SearchQuery, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(keyed ? JTokenType.Object : JTokenType.Array, response.Type);
                Assert.True(JToken.DeepEquals(JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                }), response));
                var firstMember = keyed ? response["02"] : response[0];
                var secondMember = keyed ? response["10"] : response[1];
                Assert.Equal(JTokenType.String, firstMember["tracking"]["other"]["date"].Type);
                Assert.Equal(9007199254740993L, (long)firstMember["member_data"]["member_id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)secondMember["tracking"][0]["precision"]);
                AssertSearchRequest(transport);
            }
        }

        [Theory]
        [InlineData("[]", JTokenType.Array)]
        [InlineData("{}", JTokenType.Object)]
        [InlineData("null", JTokenType.Null)]
        [InlineData("", JTokenType.Null)]
        [InlineData(" \t\r\n", JTokenType.Null)]
        public void RawSearchDistinguishesEmptyContainersFromAbsentResponses(string json, JTokenType expectedType)
        {
            using (var transport = new LocationTransport(json))
            {
                var response = transport.Manager.SearchUserLocations(SearchQuery, out var error);

                Assert.Equal(string.Empty, error);
                if (expectedType == JTokenType.Null) Assert.Null(response);
                else
                {
                    Assert.Equal(expectedType, response.Type);
                    Assert.False(response.HasValues);
                }
                AssertSearchRequest(transport);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void MissingSearchQueryFailsBeforeTransport(string query)
        {
            using (var transport = new LocationTransport("[]"))
            {
                Assert.Null(transport.Manager.SearchUserLocations(query, out var error));
                Assert.Equal("A user location search query is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{malformed")]
        [InlineData("true")]
        public void InvalidRawSearchResponsesUseTheFixedStructureError(string json)
        {
            using (var transport = new LocationTransport(json))
            {
                Assert.Null(transport.Manager.SearchUserLocations(SearchQuery, out var error));
                Assert.Equal("User location response has an invalid JSON structure.", error);
                AssertSearchRequest(transport);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.BadRequest, false)]
        [InlineData(HttpStatusCode.ServiceUnavailable, false)]
        [InlineData(HttpStatusCode.OK, true)]
        public void RawSearchErrorsDoNotExposeSearchTextOrCredentials(HttpStatusCode status, bool transportFails)
        {
            using (var transport = new LocationTransport(ExampleKey + SearchQuery, status, transportFails))
            {
                Assert.Null(transport.Manager.SearchUserLocations(SearchQuery, out var error));
                Assert.Equal("User location request failed.", error);
                AssertSearchRequest(transport);
            }
        }

        private static void AssertSearchRequest(LocationTransport transport)
        {
            AssertRequest(transport);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(2, query.Count);
            Assert.Equal(ExampleKey, Assert.Single(query.GetValues("api_key")));
            Assert.Equal(SearchQuery, Assert.Single(query.GetValues("query")));
        }

        private static void AssertRouteLookup(LocationTransport transport)
        {
            AssertRequest(transport);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal("api_key", Assert.Single(query.AllKeys));
            Assert.Equal(ExampleKey, Assert.Single(query.GetValues("api_key")));
        }

        private static void AssertRequest(LocationTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/api/track/view_user_locations.php", transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
        }

        private sealed class LocationTransport : HttpMessageHandler
        {
            private readonly string json;
            private readonly HttpStatusCode status;
            private readonly bool transportFails;
            private readonly HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManager Manager { get; }
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri RequestUri;
            internal HttpMethod Method;
            internal bool HasBody;
            internal bool HasAuthorization;

            internal LocationTransport(string json, HttpStatusCode status = HttpStatusCode.OK,
                bool transportFails = false, string key = ExampleKey)
            {
                this.json = json;
                this.status = status;
                this.transportFails = transportFails;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://offline.invalid") };
                Manager = new Route4MeManager(key, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(client, "offline-route-user-locations.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                if (transportFails)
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
