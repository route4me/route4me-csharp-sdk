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
    public class AddressBookGroupFilterTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SendsBodyAndQuerySeparatelyWithoutChangingCallerValues(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var rules = (JObject)ParseJson(@"{
                    'condition':'AND','rules':[
                        {'id':'address_1','field':'address_1','type':'string','input':'text',
                         'operator':'contains','value':'Main Street + café & west=1/#'},
                        {'condition':'OR','rules':[
                            {'id':'visited_count','operator':'equal','value':0},
                            {'id':'custom_field','operator':'equal','value':false}]}
                    ],'valid':false,
                    'future_rule':{'value':null,'values':[false,0,[],{},'2026-12-03T12:34:56Z'],
                        'integer':9007199254740993,'decimal':0.1234567890123456789012345678}
                }");
                var box = (JObject)ParseJson("{\"top\":40.73,\"left\":-74.1,\"bottom\":0,\"right\":71.12}");
                var orderBy = new JArray(new JArray("address_1", "desc"), new JArray("address_alias", "asc"));
                var owner = new JObject { ["rules"] = rules, ["box"] = box, ["order"] = orderBy };
                var original = owner.DeepClone();
                var rulesParent = rules.Parent;
                var boxParent = box.Parent;
                var orderParent = orderBy.Parent;
                var fields = new[] { "address_id", "address_alias", "custom field/é&=+" };
                var parameters = new AddressBookGroupFilterRequest
                {
                    Rules = rules, Display = "unrouted", BoundingBox = box,
                    Fields = fields, OrderBy = orderBy, Limit = 10.5m, Offset = 1.25m
                };
                using (var transport = new FilterTransport("{\"results\":[],\"total\":0}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.NotNull(manager.GetAddressBookContactsByGroupRules(parameters, out var error));
                    Assert.Null(error);
                    AssertPostRequest(transport, "unrouted");
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.Equal(6, body.Count);
                    Assert.Null(body["display"]);
                    Assert.True(JToken.DeepEquals(original["rules"], body["rules"]));
                    Assert.True(JToken.DeepEquals(original["box"], body["bounding_box"]));
                    Assert.True(JToken.DeepEquals(original["order"], body["order_by"]));
                    Assert.True(JToken.DeepEquals(JArray.FromObject(fields), body["fields"]));
                    Assert.Equal(10.5m, body["limit"].Value<decimal>());
                    Assert.Equal(1.25m, body["offset"].Value<decimal>());
                    Assert.Same(rules, parameters.Rules);
                    Assert.Same(box, parameters.BoundingBox);
                    Assert.Same(orderBy, parameters.OrderBy);
                    Assert.Same(fields, parameters.Fields);
                    Assert.Same(rulesParent, rules.Parent);
                    Assert.Same(boxParent, box.Parent);
                    Assert.Same(orderParent, orderBy.Parent);
                    Assert.True(JToken.DeepEquals(original, owner));
                    Assert.Equal(new[] { "address_id", "address_alias", "custom field/é&=+" }, fields);
                    Assert.Equal("unrouted", parameters.Display);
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
        [InlineData("all")]
        [InlineData("routed")]
        [InlineData("unrouted")]
        [InlineData("")]
        [InlineData("routed & display=unrouted/+?#é")]
        public void OptionalDisplayRemainsAQueryParameter(string display)
        {
            using (var transport = new FilterTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsByGroupRules(
                    new AddressBookGroupFilterRequest { Rules = new JObject(), Display = display }, out var error));
                Assert.Null(error);
                AssertPostRequest(transport, display);
                Assert.Equal("{\"rules\":{}}", transport.Body);
            }
        }

        [Fact]
        public void RulesOnlyLeavesAllOptionalServerDefaultsUnset()
        {
            using (var transport = new FilterTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsByGroupRules(
                    new AddressBookGroupFilterRequest { Rules = new JObject() }, out var error));
                Assert.Null(error);
                AssertPostRequest(transport);
                Assert.Equal("{\"rules\":{}}", transport.Body);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MissingRulesReturnsErrorWithoutSending(bool missingRequest)
        {
            using (var transport = new FilterTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBookContactsByGroupRules(
                    missingRequest ? null : new AddressBookGroupFilterRequest(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("rules object is required", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.RequestCount);
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Fact]
        public void ExplicitEmptyCollectionsAndZeroNumbersRemainPresent()
        {
            var parameters = new AddressBookGroupFilterRequest
            {
                Rules = new JObject(), BoundingBox = JObject.Parse("{\"top\":0,\"left\":0,\"bottom\":0,\"right\":0}"),
                Fields = new string[0], OrderBy = new JArray(), Limit = 0, Offset = 0
            };
            using (var transport = new FilterTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsByGroupRules(parameters, out var error));
                Assert.Null(error);
                AssertPostRequest(transport);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(6, body.Count);
                Assert.Empty(Assert.IsType<JObject>(body["rules"]));
                Assert.Empty(Assert.IsType<JArray>(body["fields"]));
                Assert.Empty(Assert.IsType<JArray>(body["order_by"]));
                Assert.True(JToken.DeepEquals(parameters.BoundingBox, body["bounding_box"]));
                Assert.Equal(0m, body["limit"].Value<decimal>());
                Assert.Equal(0m, body["offset"].Value<decimal>());
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LimitAndOffsetCanBeSpecifiedIndependently(bool limit)
        {
            var parameters = new AddressBookGroupFilterRequest { Rules = new JObject() };
            if (limit) parameters.Limit = 10000;
            else parameters.Offset = 7;
            using (var transport = new FilterTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsByGroupRules(parameters, out var error));
                Assert.Null(error);
                AssertPostRequest(transport);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(2, body.Count);
                Assert.Equal(limit ? 10000m : 7m, body[limit ? "limit" : "offset"].Value<decimal>());
                Assert.Null(body[limit ? "offset" : "limit"]);
            }
        }

        [Fact]
        public void RetainsSearchEnvelopeAndEveryContactRowValue()
        {
            const string payload = "{\"results\":[{\"address_id\":9007199254740993,\"address_alias\":\"Depot\"," +
                "\"schedule_blacklist\":[\"2019-12-12\",[\"2019-12-22\",\"2019-12-31\"]]," +
                "\"customer_name\":null,\"address_custom_data\":{\"door\":\"west\",\"enabled\":false}," +
                "\"future_field\":{\"decimal\":0.1234567890123456789012345678," +
                "\"values\":[null,false,0,\"2026-12-03T12:34:56Z\"]}}]," +
                "\"total\":9007199254740993,\"fields\":[\"address_id\",\"schedule_blacklist\",\"future_field\"]}";
            using (var transport = new FilterTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Route4MeSDK.DataTypes.V5.AddressBookContactsSearchResponse result = manager.GetAddressBookContactsByGroupRules(
                    new AddressBookGroupFilterRequest { Rules = new JObject() }, out var error);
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
            using (var transport = new FilterTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetAddressBookContactsByGroupRules(
                    new AddressBookGroupFilterRequest { Rules = new JObject() }, out var error);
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
            var payload = failure == "http" ? "{\"status\":false,\"code\":406,\"messages\":{\"rules\":[\"Fixture rejected\"]}}" :
                failure == "wrong-shape" ? "{\"results\":[1]}" :
                failure == "invalid-total" ? "{\"total\":\"not-a-number\"}" : "{";
            using (var transport = new FilterTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBookContactsByGroupRules(
                    new AddressBookGroupFilterRequest { Rules = new JObject() }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "http")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["rules"]));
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
        public void ExistingGroupListingRemainsGetWithNoBody()
        {
            using (var transport = new FilterTransport("{\"results\":[{\"group_id\":\"ABC\",\"group_name\":\"Group\"}]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetAddressBookGroups(out var error);
                Assert.Null(error);
                Assert.Equal("ABC", Assert.Single(result.Results).GroupId);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal("/modules/api/v5.0/address-book/groups", transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("?api_key=fixture-key", transport.Uri.Query);
                Assert.Null(transport.Body);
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

        private static void AssertPostRequest(FilterTransport transport, string display = null)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/address-book/groups/filter/all", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("", transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(display == null ? 1 : 2, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(display, query["display"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.NotNull(transport.Body);
        }

        private sealed class FilterTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal FilterTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-group-filter.invalid");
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
