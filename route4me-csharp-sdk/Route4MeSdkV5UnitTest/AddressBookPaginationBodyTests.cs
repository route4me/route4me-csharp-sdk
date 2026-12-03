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
    public class AddressBookPaginationBodyTests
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
                var filter = JObject.Parse(@"{
                    'query':'Main Street + café & depot=west/#',
                    'selected_areas':[
                        {'type':'circle','value':{'center':{'lat':40.00015,'lng':80.00028},'distance':100000}},
                        {'type':'polygon','value':{'points':[[-74,40],[-88,30],[-90,25]]}},
                        {'type':'rect','value':{'top_left':[50,90],'bottom_right':[48,70]}}
                    ],
                    'bounding_box':{'top':40.73,'left':-74.1,'bottom':40.01,'right':71.12},
                    'center':{'lat':0,'lng':0},'distance':0,'display':'all',
                    'assigned_member_id':9007199254740993,'is_assigned':false,
                    'future_filter':{'value':null,'values':[false,0,[],{}]}
                }");
                var owner = new JObject { ["original"] = filter };
                var originalParent = filter.Parent;
                var originalFilter = filter.DeepClone();
                var fields = new[] { "address_id", "address_1", "custom field/é&=+" };
                var orderBy = new[] { new[] { "address_1", "desc" }, new[] { "address_alias", "asc" } };
                var parameters = new AddressBookPaginationRequest
                {
                    Query = "Top-level + search & phrase", Fields = fields, Filter = filter,
                    OrderBy = orderBy, Page = 1.25m, PerPage = 10.5m
                };
                using (var transport = new PaginationTransport("{\"results\":[],\"total\":0}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.NotNull(manager.GetAddressBookContactsPaginatedByBody(parameters, out var error));
                    Assert.Null(error);
                    AssertPostRequest(transport);
                    var body = JObject.Parse(transport.Body);
                    Assert.Equal(6, body.Count);
                    Assert.Equal("Top-level + search & phrase", body["query"].Value<string>());
                    Assert.NotEqual(body["query"].Value<string>(), body["filter"]["query"].Value<string>());
                    Assert.True(JToken.DeepEquals(JArray.FromObject(fields), body["fields"]));
                    Assert.True(JToken.DeepEquals(originalFilter, body["filter"]));
                    Assert.True(JToken.DeepEquals(JArray.FromObject(orderBy), body["order_by"]));
                    Assert.Equal(1.25m, body["page"].Value<decimal>());
                    Assert.Equal(10.5m, body["per_page"].Value<decimal>());
                    Assert.False(body["filter"]["is_assigned"].Value<bool>());
                    Assert.Equal(9007199254740993L, body["filter"]["assigned_member_id"].Value<long>());
                    Assert.Same(fields, parameters.Fields);
                    Assert.Equal(new[] { "address_id", "address_1", "custom field/é&=+" }, fields);
                    Assert.Same(orderBy, parameters.OrderBy);
                    Assert.Equal(new[] { "address_1", "desc" }, orderBy[0]);
                    Assert.Equal(new[] { "address_alias", "asc" }, orderBy[1]);
                    Assert.Same(filter, parameters.Filter);
                    Assert.Same(originalParent, filter.Parent);
                    Assert.Same(filter, owner["original"]);
                    Assert.True(JToken.DeepEquals(originalFilter, filter));
                    Assert.Equal("Top-level + search & phrase", parameters.Query);
                    Assert.Equal(1.25m, parameters.Page);
                    Assert.Equal(10.5m, parameters.PerPage);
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
            using (var transport = new PaginationTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsPaginatedByBody(
                    emptyObject ? new AddressBookPaginationRequest() : null, out var error));
                Assert.Null(error);
                AssertPostRequest(transport);
                Assert.Equal("{}", transport.Body);
            }
        }

        [Fact]
        public void ExplicitEmptyCollectionsAndZeroNumbersRemainPresent()
        {
            var parameters = new AddressBookPaginationRequest
            {
                Query = "", Fields = new string[0], Filter = new JObject(), OrderBy = new string[0][], Page = 0, PerPage = 0
            };
            using (var transport = new PaginationTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsPaginatedByBody(parameters, out var error));
                Assert.Null(error);
                AssertPostRequest(transport);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(6, body.Count);
                Assert.Equal("", body["query"].Value<string>());
                Assert.Empty(Assert.IsType<JArray>(body["fields"]));
                Assert.Empty(Assert.IsType<JArray>(body["order_by"]));
                Assert.Empty(Assert.IsType<JObject>(body["filter"]));
                Assert.Equal(0m, body["page"].Value<decimal>());
                Assert.Equal(0m, body["per_page"].Value<decimal>());
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PaginationNumbersCanBeSpecifiedIndependently(bool page)
        {
            var parameters = page
                ? new AddressBookPaginationRequest { Page = 2 }
                : new AddressBookPaginationRequest { PerPage = 7 };
            using (var transport = new PaginationTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsPaginatedByBody(parameters, out var error));
                Assert.Null(error);
                AssertPostRequest(transport);
                var body = JObject.Parse(transport.Body);
                Assert.Single(body.Properties());
                Assert.Equal(page ? 2m : 7m, body[page ? "page" : "per_page"].Value<decimal>());
            }
        }

        [Fact]
        public void RetainsPaginationMetadataAndEveryContactRowValue()
        {
            const string payload = "{\"results\":[{\"address_id\":9007199254740993,\"address_alias\":\"Depot\"," +
                "\"schedule_blacklist\":[\"2019-12-12\",[\"2019-12-22\",\"2019-12-31\"]]," +
                "\"customer_name\":null,\"address_custom_data\":{\"door\":\"west\",\"enabled\":false}," +
                "\"future_field\":{\"values\":[null,false,0,\"2026-12-03T12:34:56Z\"]}}]," +
                "\"total\":61,\"current_page\":2,\"last_page\":3,\"per_page\":30," +
                "\"fields\":[\"address_id\",\"schedule_blacklist\",\"future_field\"]}";
            using (var transport = new PaginationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var page = manager.GetAddressBookContactsPaginatedByBody(new AddressBookPaginationRequest { Page = 2 }, out var error);
                Assert.Null(error);
                Assert.Equal(61, page.Total);
                Assert.Equal(2, page.CurrentPage);
                Assert.Equal(3, page.LastPage);
                Assert.Equal(30, page.PerPage);
                Assert.Equal(new[] { "address_id", "schedule_blacklist", "future_field" }, page.Fields);
                var row = Assert.Single(page.Results);
                Assert.Equal(9007199254740993L, row["address_id"].Value<long>());
                Assert.Equal(JTokenType.String, row["future_field"]["values"][3].Type);
                var expected = ParseJson(payload);
                Assert.True(JToken.DeepEquals(expected["results"][0], row));
                Assert.True(JToken.DeepEquals(expected, ParseJson(R4MeUtils.SerializeObjectToJson(page, true))));
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"results\":null,\"total\":null,\"fields\":null}")]
        [InlineData("{\"results\":[],\"total\":0,\"current_page\":1,\"last_page\":0,\"per_page\":30,\"fields\":[]}")]
        public void PreservesEmptyAndMissingResponseValues(string payload)
        {
            using (var transport = new PaginationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var page = manager.GetAddressBookContactsPaginatedByBody(null, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(page);
                else if (payload.Contains("[]"))
                {
                    Assert.Empty(page.Results);
                    Assert.Equal(0, page.Total);
                    Assert.Equal(1, page.CurrentPage);
                    Assert.Equal(0, page.LastPage);
                    Assert.Equal(30, page.PerPage);
                    Assert.Empty(page.Fields);
                }
                else
                {
                    Assert.Null(page.Results);
                    Assert.Null(page.Total);
                    Assert.Null(page.CurrentPage);
                    Assert.Null(page.LastPage);
                    Assert.Null(page.PerPage);
                    Assert.Null(page.Fields);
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
        [InlineData("invalid-metadata")]
        public void FailuresReturnTheExistingErrorResponse(string failure)
        {
            var payload = failure == "http" ? "{\"status\":false,\"code\":406,\"messages\":{\"query\":[\"Fixture rejected\"]}}" :
                failure == "wrong-shape" ? "{\"results\":[1]}" :
                failure == "invalid-metadata" ? "{\"current_page\":\"not-a-number\"}" : "{";
            using (var transport = new PaginationTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBookContactsPaginatedByBody(null, out var error));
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
        public void ExistingGetPaginationKeepsQueryFiltersAndHasNoBody()
        {
            var parameters = new AddressBookPaginationParameters
            {
                Page = 2, PerPage = 7, Fields = new[] { "address_id", "address_1" }, Display = "all",
                DisplayList = new[] { "routed", "unrouted" }, Query = "Main Street & café"
            };
            using (var transport = new PaginationTransport("{\"results\":[],\"total\":0}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var page = manager.GetAddressBookContactsPaginated(parameters, out var error);
                Assert.Null(error);
                Assert.Empty(page.Results);
                Assert.Equal(0, page.Total);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal("/modules/api/v5.0/address-book/addresses/index/pagination", transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Null(transport.Body);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(7, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("2", query["page"]);
                Assert.Equal("7", query["per_page"]);
                Assert.Equal(parameters.Fields, query.GetValues("fields"));
                Assert.Equal(parameters.DisplayList, query.GetValues("display_list"));
                Assert.Equal("all", query["display"]);
                Assert.Equal(parameters.Query, query["query"]);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                return JToken.ReadFrom(reader);
        }

        private static void AssertPostRequest(PaginationTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/address-book/addresses/index/pagination", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("?api_key=fixture-key", transport.Uri.Query);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.NotNull(transport.Body);
        }

        private sealed class PaginationTransport : HttpMessageHandler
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

            internal PaginationTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-pagination-body.invalid");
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
