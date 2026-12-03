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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookSearchBodyTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SendsAllBodyFieldsWithoutChangingCallerValues(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var filter = (JObject)ParseJson(@"{
                    'query':'Depot + café & west=1/#',
                    'selected_areas':[
                        {'type':'circle','value':{'center':{'lat':40.00015,'lng':80.00028},'distance':100000}},
                        {'type':'polygon','value':{'points':[[-74,40],[-88,30],[-90,25]]}},
                        {'type':'rect','value':{'top_left':[50,90],'bottom_right':[48,70]}}
                    ],
                    'bounding_box':{'top':40.73,'left':-74.1,'bottom':40.01,'right':71.12},
                    'center':{'lat':0,'lng':0},'distance':0,'display':'all','display_list':['routed','unrouted'],
                    'assigned_member_id':9007199254740993,'is_assigned':false,'is_external':false,
                    'external_connection_ids':[1,2],'external_vendor_ids':[],'customer_ids':['ABCDEF'],
                    'future_filter':{'value':null,'values':[false,0,[],{},'2026-12-03T12:34:56Z'],
                        'decimal':0.1234567890123456789012345678}
                }");
                var owner = new JObject { ["original"] = filter };
                var originalParent = filter.Parent;
                var originalFilter = filter.DeepClone();
                var fields = new[] { "address_id", "address_alias", "custom field/é&=+" };
                var orderBy = new[] { new[] { "address_1", "desc" }, new[] { "address_alias", "asc" } };
                var parameters = new AddressBookSearchRequest
                {
                    Query = "Top-level + search & phrase", Fields = fields, Filter = filter,
                    OrderBy = orderBy, Limit = 10.5m, Offset = 1.25m
                };
                using (var transport = new SearchTransport("{\"results\":[],\"total\":0}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.NotNull(manager.GetAddressBookContactsByBody(parameters, out var error));
                    Assert.Null(error);
                    AssertPostRequest(transport);
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.Equal(6, body.Count);
                    Assert.Equal("Top-level + search & phrase", body["query"].Value<string>());
                    Assert.NotEqual(body["query"].Value<string>(), body["filter"]["query"].Value<string>());
                    Assert.True(JToken.DeepEquals(JArray.FromObject(fields), body["fields"]));
                    Assert.True(JToken.DeepEquals(originalFilter, body["filter"]));
                    Assert.True(JToken.DeepEquals(JArray.FromObject(orderBy), body["order_by"]));
                    Assert.Equal(10.5m, body["limit"].Value<decimal>());
                    Assert.Equal(1.25m, body["offset"].Value<decimal>());
                    Assert.Same(fields, parameters.Fields);
                    Assert.Equal(new[] { "address_id", "address_alias", "custom field/é&=+" }, fields);
                    Assert.Same(orderBy, parameters.OrderBy);
                    Assert.Equal(new[] { "address_1", "desc" }, orderBy[0]);
                    Assert.Equal(new[] { "address_alias", "asc" }, orderBy[1]);
                    Assert.Same(filter, parameters.Filter);
                    Assert.Same(originalParent, filter.Parent);
                    Assert.Same(filter, owner["original"]);
                    Assert.True(JToken.DeepEquals(originalFilter, filter));
                    Assert.Equal("Top-level + search & phrase", parameters.Query);
                    Assert.Equal(10.5m, parameters.Limit);
                    Assert.Equal(1.25m, parameters.Offset);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void UnsetOptionsSendAnEmptyObject(bool emptyObject)
        {
            using (var transport = new SearchTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsByBody(
                    emptyObject ? new AddressBookSearchRequest() : null, out var error));
                Assert.Null(error);
                AssertPostRequest(transport);
                Assert.Equal("{}", transport.Body);
            }
        }

        [Fact]
        public void ExplicitEmptyCollectionsAndZeroNumbersRemainPresent()
        {
            var parameters = new AddressBookSearchRequest
            {
                Query = "", Fields = new string[0], Filter = new JObject(), OrderBy = new string[0][], Limit = 0, Offset = 0
            };
            using (var transport = new SearchTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsByBody(parameters, out var error));
                Assert.Null(error);
                AssertPostRequest(transport);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(6, body.Count);
                Assert.Equal("", body["query"].Value<string>());
                Assert.Empty(Assert.IsType<JArray>(body["fields"]));
                Assert.Empty(Assert.IsType<JArray>(body["order_by"]));
                Assert.Empty(Assert.IsType<JObject>(body["filter"]));
                Assert.Equal(0m, body["limit"].Value<decimal>());
                Assert.Equal(0m, body["offset"].Value<decimal>());
            }
        }

        [Fact]
        public void CollectionNullEntriesAreNotDiscardedOrChanged()
        {
            var parameters = new AddressBookSearchRequest
            {
                Fields = new[] { "address_id", null },
                OrderBy = new[] { new[] { "address_alias", null }, null }
            };
            using (var transport = new SearchTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsByBody(parameters, out var error));
                Assert.Null(error);
                AssertPostRequest(transport);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(2, body.Count);
                Assert.True(JToken.DeepEquals(JArray.FromObject(parameters.Fields), body["fields"]));
                Assert.True(JToken.DeepEquals(JArray.FromObject(parameters.OrderBy), body["order_by"]));
                Assert.Null(parameters.Fields[1]);
                Assert.Null(parameters.OrderBy[0][1]);
                Assert.Null(parameters.OrderBy[1]);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LimitAndOffsetCanBeSpecifiedIndependently(bool limit)
        {
            var parameters = limit
                ? new AddressBookSearchRequest { Limit = 10000 }
                : new AddressBookSearchRequest { Offset = 7 };
            using (var transport = new SearchTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsByBody(parameters, out var error));
                Assert.Null(error);
                AssertPostRequest(transport);
                var body = JObject.Parse(transport.Body);
                Assert.Single(body.Properties());
                Assert.Equal(limit ? 10000m : 7m, body[limit ? "limit" : "offset"].Value<decimal>());
            }
        }

        [Fact]
        public void RetainsSearchEnvelopeAndEveryContactRowValue()
        {
            const string payload = "{\"results\":[{\"address_id\":9007199254740993,\"address_alias\":\"Depot\"," +
                "\"schedule_blacklist\":[\"2019-12-12\",[\"2019-12-22\",\"2019-12-31\"]]," +
                "\"customer_name\":null,\"address_custom_data\":{\"door\":\"west\",\"enabled\":false}," +
                "\"facility_ids\":[\"A1\"],\"future_field\":{\"decimal\":0.1234567890123456789012345678," +
                "\"values\":[null,false,0,\"2026-12-03T12:34:56Z\"]}}]," +
                "\"total\":9007199254740993,\"fields\":[\"address_id\",\"schedule_blacklist\",\"future_field\"]}";
            using (var transport = new SearchTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetAddressBookContactsByBody(null, out var error);
                Assert.Null(error);
                Assert.Equal(9007199254740993L, result.Total);
                Assert.Equal(new[] { "address_id", "schedule_blacklist", "future_field" }, result.Fields);
                var row = Assert.Single(result.Results);
                Assert.Equal(9007199254740993L, row["address_id"].Value<long>());
                Assert.Equal(JTokenType.String, row["future_field"]["values"][3].Type);
                Assert.Equal(0.1234567890123456789012345678m, row["future_field"]["decimal"].Value<decimal>());
                var expected = ParseJson(payload);
                Assert.True(JToken.DeepEquals(expected["results"][0], row));
                var serialized = (JObject)ParseJson(R4MeUtils.SerializeObjectToJson(result, true));
                Assert.True(JToken.DeepEquals(expected, serialized));
                Assert.Equal(3, serialized.Count);
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"results\":null,\"total\":null,\"fields\":null}")]
        [InlineData("{\"results\":[],\"total\":0,\"fields\":[]}")]
        public void PreservesEmptyAndMissingResponseValues(string payload)
        {
            using (var transport = new SearchTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetAddressBookContactsByBody(null, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else if (payload.Contains("[]"))
                {
                    Assert.Empty(result.Results);
                    Assert.Equal(0L, result.Total);
                    Assert.Empty(result.Fields);
                }
                else
                {
                    Assert.Null(result.Results);
                    Assert.Null(result.Total);
                    Assert.Null(result.Fields);
                }
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("wrong-shape")]
        [InlineData("invalid-total")]
        public void FailuresReturnTheExistingErrorResponse(string failure)
        {
            var payload = failure == "http" ? "{\"status\":false,\"code\":406,\"messages\":{\"query\":[\"Fixture rejected\"]}}" :
                failure == "wrong-shape" ? "{\"results\":[1]}" :
                failure == "invalid-total" ? "{\"total\":\"not-a-number\"}" : "{";
            using (var transport = new SearchTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBookContactsByBody(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "http")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["query"]));
                }
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                AssertPostRequest(transport);
            }
        }

        [Fact]
        public void ExistingGetSearchKeepsQueryFiltersAndTypedResults()
        {
            var parameters = new AddressBookParameters { Limit = 7, Offset = 2, Query = "Main Street & café", Display = "all" };
            using (var transport = new SearchTransport("{\"results\":[],\"total\":0,\"fields\":[\"address_id\"]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Route4MeSDK.DataTypes.V5.AddressBookContactsResponse result = manager.GetAddressBookContacts(parameters, out var error);
                Assert.Null(error);
                Assert.Empty(result.Results);
                Assert.Equal(0, result.Total);
                Assert.Equal(new[] { "address_id" }, result.Fields);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal("/modules/api/v5.0/address-book/addresses/index/all", transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Null(transport.Body);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(5, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("7", query["limit"]);
                Assert.Equal("2", query["offset"]);
                Assert.Equal("all", query["display"]);
                Assert.Equal(parameters.Query, query["query"]);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertPostRequest(SearchTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/address-book/addresses/index/all", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("?api_key=fixture-key", transport.Uri.Query);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.NotNull(transport.Body);
        }

        private sealed class SearchTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal SearchTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-search-body.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType.MediaType;
                    Charset = request.Content.Headers.ContentType.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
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
