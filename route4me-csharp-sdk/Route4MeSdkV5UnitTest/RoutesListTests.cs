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
    public class RoutesListTests
    {
        private const string FixtureApiKey = "fixture-key";
        private const string RouteId = "0123456789ABCDEF0123456789ABCDEF";
        private const string RoutesPath = "/modules/api/v5.0/routes";
        private const string DatedRoutesPath = "/modules/api/v5.1/routes";
        private const string LegacyWebApiRoutesPath = "/modules/webapi/v5.0/routes";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesTheCompleteRequestAndPaginatedResponse(string culture)
        {
            var request = (JObject)Parse("{'query':'Café 日本語','search_query':'A & B'," +
                "'filters':{'route_id':['" + RouteId + "','second'],'member_ids':[5,2]," +
                "'schedule_date':['2030-01-01','2030-01-02'],'trip_distance':[0,123.125]," +
                "'approved_to_execute':false},'exclude_ids':['excluded'],'exist_fields':['driver_alias']," +
                "'timezone':'Etc/UTC','group_by':'member_id','order_by':[['route_name','asc'],['member_id','desc']]," +
                "'page':2,'per_page':20}");
            var owner = new JObject { ["request"] = request };
            var original = request.ToString(Formatting.None);
            const string payload = "{'data':[{'route_id':'first','route_name':'Café 日本語'," +
                "'route_created_unix':9007199254740993,'route_data':[],'trip_distance':0.1234567890123456789012345678}," +
                "{'route_id':'second','route_name':'second','route_created_unix':0,'driver_alias':null}]," +
                "'links':{'first':'?page=1','last':'?page=3','next':'?page=3','prev':'?page=1'}," +
                "'meta':{'current_page':2,'last_page':3,'total':53,'per_page':20," +
                "'links':[{'url':null,'label':'2','active':true}]}," +
                "'future':{'timestamp':'2030-01-02T03:04:05Z','explicit':null}}";

            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new RoutesTransport(payload))
                {
                    var result = transport.Manager.GetRoutesList(request, out var error);

                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(payload), result));
                    Assert.Equal(JTokenType.String, result["future"]["timestamp"].Type);
                    Assert.Equal(original, transport.Body);
                    Assert.Equal(original, request.ToString(Formatting.None));
                    Assert.Same(request, owner["request"]);
                    AssertPost(transport);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{'filters':{'route_id':'0123456789ABCDEF0123456789ABCDEF'}}")]
        [InlineData("{'filters':{'route_id':[],'is_master':false},'page':null,'search_query':'','exist_fields':[]}")]
        public void PreservesDefaultAndExplicitRequestValues(string json)
        {
            var request = json == null ? null : (JObject)Parse(json);
            using (var transport = new RoutesTransport("{'data':[],'links':{'next':null},'meta':{'total':0}}"))
            {
                var result = transport.Manager.GetRoutesList(request, out var error);

                Assert.Null(error);
                Assert.Empty((JArray)result["data"]);
                Assert.Equal(JTokenType.Null, result["links"]["next"].Type);
                Assert.Equal(0, (int)result["meta"]["total"]);
                Assert.True(JToken.DeepEquals(Parse(json ?? "{}"), Parse(transport.Body)));
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語 %26")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheApiKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new RoutesTransport("{}", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.GetRoutesList(null, out var error));
                Assert.Null(error);
                AssertPost(transport, apiKey);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void NullAndEmptySuccessDoNotCreateErrors(string payload)
        {
            using (var transport = new RoutesTransport(payload))
            {
                Assert.Null(transport.Manager.GetRoutesList(null, out var error));
                Assert.Null(error);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("42")]
        [InlineData("{'data':]")]
        public void InvalidResponseUsesTheExistingErrorShape(string payload)
        {
            using (var transport = new RoutesTransport(payload))
            {
                Assert.Null(transport.Manager.GetRoutesList(null, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReturnsValidationErrorsThroughTheExistingErrorChannel(bool streamError)
        {
            const string message = "The per_page must be at least 1.";
            const string payload = "{\"status\":false,\"code\":406,\"exit_code\":406," +
                "\"messages\":{\"per_page\":[\"" + message + "\"]}}";

            using (var transport = new RoutesTransport(payload, status: 406, rawErrorContent: !streamError))
            {
                var request = new JObject { ["per_page"] = 0 };

                Assert.Null(transport.Manager.GetRoutesList(request, out var error));
                Assert.False(error.Status);
                Assert.Equal(0, (int)Parse(transport.Body)["per_page"]);
                if (streamError)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal(406, error.ExitCode);
                    Assert.Equal(message, Assert.Single(error.Messages["per_page"]));
                }
                else
                {
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                }

                AssertPost(transport);
            }
        }

        [Fact]
        public void ReportsTransportFailuresUsingTheExistingErrorChannel()
        {
            using (var transport = new RoutesTransport("{}", failTransport: true))
            {
                Assert.Null(transport.Manager.GetRoutesList(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("Route list transport failed.", Assert.Single(error.Messages["Error"]));
                AssertPost(transport);
            }
        }

        [Fact]
        public void ExistingRoutesReadRemainsABodylessGet()
        {
            using (var transport = new RoutesTransport("[]"))
            {
                var parameters = new RouteParametersQuery { RouteId = RouteId };

                Assert.Empty(transport.Manager.GetRoutes(parameters, out var error));
                Assert.Null(error);
                Assert.Equal(1, transport.SendCount);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(RoutesPath, transport.Uri.AbsolutePath);
                Assert.Equal(RouteId, HttpUtility.ParseQueryString(transport.Uri.Query)["route_id"]);
                Assert.Null(transport.Body);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("ar-SA")]
        public void LegacyWebApiListPreservesTheCompleteEnvelope(string culture)
        {
            const string apiKey = "fixture /?&=+# café 日本語 %26";
            const string payload = "{'data':[{'route_id':'" + RouteId + "','driver_alias':null," +
                "'addresses':[{'sequence_no':1}],'trip_distance':0.1234567890123456789012345678}]," +
                "'links':{'first':'?limit=10&offset=0','last':'?limit=10&offset=20'," +
                "'next':'?limit=10&offset=10','prev':null}," +
                "'meta':{'current_page':1,'from':1,'last_page':3,'path':'" + LegacyWebApiRoutesPath + "'," +
                "'per_page':10,'to':10,'total':9007199254740993}," +
                "'future':{'timestamp':'2030-01-02T03:04:05Z','explicit':null}}";
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new RoutesTransport(payload, apiKey: apiKey))
                {
                    var page = transport.Manager.GetLegacyWebApiRoutes(10, 0, out var error);

                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(payload), page));
                    Assert.Equal(JTokenType.String, page["future"]["timestamp"].Type);
                    Assert.Equal(9007199254740993L, page["meta"]["total"].Value<long>());
                    AssertLegacyWebApiGet(transport, 10, 0, apiKey);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(true, true, FixtureApiKey)]
        [InlineData(false, true, "")]
        [InlineData(true, false, null)]
        [InlineData(false, false, FixtureApiKey)]
        public void LegacyWebApiListSendsOnlySuppliedQueryValues(bool sendLimit, bool sendOffset, string apiKey)
        {
            uint? limit = sendLimit ? (uint?)0 : null;
            uint? offset = sendOffset ? (uint?)uint.MaxValue : null;
            using (var transport = new RoutesTransport("{'data':[],'links':{},'meta':{'total':0}}", apiKey: apiKey))
            {
                var page = transport.Manager.GetLegacyWebApiRoutes(limit, offset, out var error);

                Assert.Null(error);
                Assert.Empty((JArray)page["data"]);
                Assert.Equal(0, page["meta"]["total"].Value<int>());
                AssertLegacyWebApiGet(transport, limit, offset, apiKey);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void LegacyWebApiListPreservesEmptyAndNullResponses(string payload)
        {
            using (var transport = new RoutesTransport(payload))
            {
                var page = transport.Manager.GetLegacyWebApiRoutes(10, 0, out var error);

                Assert.Null(error);
                if (payload == "{}") Assert.Empty(page);
                else Assert.Null(page);
                AssertLegacyWebApiGet(transport, 10, 0);
            }
        }

        [Theory]
        [InlineData(200, "[]", false)]
        [InlineData(200, "42", false)]
        [InlineData(200, "{broken", false)]
        [InlineData(403, "{}", false)]
        [InlineData(406, "{}", false)]
        [InlineData(200, "{}", true)]
        public void LegacyWebApiListReportsExistingGetErrors(int status, string payload, bool failTransport)
        {
            using (var transport = new RoutesTransport(payload, status: status, failTransport: failTransport))
            {
                Assert.Null(transport.Manager.GetLegacyWebApiRoutes(10, 0, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.NotEmpty(message);
                if (failTransport) Assert.Contains("Route list transport failed.", message);
                if (status != 200) Assert.Contains(status.ToString(CultureInfo.InvariantCulture), message);
                AssertLegacyWebApiGet(transport, 10, 0);
            }
        }

        [Theory]
        [InlineData("schedule_date", "America/New_York", "ar-SA")]
        [InlineData("created_date", "UTC", "fr-FR")]
        public void DatedRoutesPreserveDateFiltersAndTheCompleteEnvelope(string dateField, string timezone, string culture)
        {
            var request = (JObject)Parse("{'filters':{'" + dateField + "':['2030-01-01','2030-01-31']," +
                "'query':'Café 日本語'},'timezone':'" + timezone + "','order_by':[['route_created_unix','desc']]," +
                "'page':2,'per_page':20,'directions':true,'notes':false,'future':{'value':null}}");
            var owner = new JObject { ["request"] = request };
            var original = request.ToString(Formatting.None);
            const string payload = "{'data':[{'route_id':'" + RouteId + "','route_name':'Café 日本語'," +
                "'route_created_unix':9007199254740993,'trip_distance':0.1234567890123456789012345678," +
                "'addresses':[{'sequence_no':1,'alias':null}]}]," +
                "'links':{'first':'?page=1','last':'?page=3','prev':'?page=1','next':'?page=3'}," +
                "'meta':{'current_page':2,'last_page':3,'per_page':20,'total':53}," +
                "'future':{'timestamp':'2030-01-02T03:04:05Z','value':null}}";

            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new RoutesTransport(payload))
                {
                    var result = transport.Manager.GetRoutesByDateTimeZone(request, out var error);

                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(payload), result));
                    Assert.Equal(JTokenType.String, result["future"]["timestamp"].Type);
                    Assert.Equal(original, transport.Body);
                    Assert.Equal(original, request.ToString(Formatting.None));
                    Assert.Same(request, owner["request"]);
                    AssertPost(transport, path: DatedRoutesPath);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{'filters':{},'timezone':null,'query':'','notes':false,'per_page':null}")]
        public void DatedRoutesSendDefaultAndExplicitOptionsWithoutRewriting(string json)
        {
            var request = json == null ? null : (JObject)Parse(json);
            using (var transport = new RoutesTransport("{'data':[],'links':{'next':null},'meta':{'total':0}}"))
            {
                var result = transport.Manager.GetRoutesByDateTimeZone(request, out var error);

                Assert.Null(error);
                Assert.Empty((JArray)result["data"]);
                Assert.Equal(JTokenType.Null, result["links"]["next"].Type);
                Assert.Equal(0, result["meta"]["total"].Value<int>());
                Assert.True(JToken.DeepEquals(Parse(json ?? "{}"), Parse(transport.Body)));
                AssertPost(transport, path: DatedRoutesPath);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語 %26")]
        [InlineData(null)]
        [InlineData("")]
        public void DatedRoutesEncodeTheApiKeyOnceAndOmitAbsentKeys(string apiKey)
        {
            using (var transport = new RoutesTransport("{}", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.GetRoutesByDateTimeZone(null, out var error));
                Assert.Null(error);
                AssertPost(transport, apiKey, DatedRoutesPath);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void DatedRoutesKeepEmptyAndNullSuccess(string payload)
        {
            using (var transport = new RoutesTransport(payload))
            {
                Assert.Null(transport.Manager.GetRoutesByDateTimeZone(null, out var error));
                Assert.Null(error);
                AssertPost(transport, path: DatedRoutesPath);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("42")]
        [InlineData("{'data':]")]
        public void DatedRoutesReportInvalidJsonUsingTheSdkErrorShape(string payload)
        {
            using (var transport = new RoutesTransport(payload))
            {
                Assert.Null(transport.Manager.GetRoutesByDateTimeZone(null, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertPost(transport, path: DatedRoutesPath);
            }
        }

        [Theory]
        [InlineData("structured")]
        [InlineData("raw")]
        [InlineData("transport")]
        public void DatedRoutesReportRequestErrorsThroughTheSdkChannel(string failure)
        {
            const string message = "The timezone format is invalid.";
            const string payload = "{\"status\":false,\"code\":406,\"messages\":{\"timezone\":[\"" + message + "\"]}}";
            using (var transport = new RoutesTransport(payload, status: 406, rawErrorContent: failure == "raw",
                failTransport: failure == "transport"))
            {
                var request = new JObject { ["timezone"] = "fixture-timezone" };

                Assert.Null(transport.Manager.GetRoutesByDateTimeZone(request, out var error));
                Assert.False(error.Status);
                Assert.Equal("fixture-timezone", (string)Parse(transport.Body)["timezone"]);
                if (failure == "structured")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal(message, Assert.Single(error.Messages["timezone"]));
                }
                else if (failure == "raw")
                {
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                }
                else
                {
                    Assert.Contains("Route list transport failed.", Assert.Single(error.Messages["Error"]));
                }

                AssertPost(transport, path: DatedRoutesPath);
            }
        }

        private static void AssertLegacyWebApiGet(RoutesTransport transport, uint? limit, uint? offset,
            string apiKey = FixtureApiKey)
        {
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(LegacyWebApiRoutesPath, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Null(transport.Body);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            var expectedCount = (limit.HasValue ? 1 : 0) + (offset.HasValue ? 1 : 0) +
                (string.IsNullOrEmpty(apiKey) ? 0 : 1);
            Assert.Equal(expectedCount, query.Count);
            Assert.Equal(limit?.ToString(CultureInfo.InvariantCulture), query["limit"]);
            Assert.Equal(offset?.ToString(CultureInfo.InvariantCulture), query["offset"]);
            if (!string.IsNullOrEmpty(apiKey))
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            else
                Assert.Null(query["api_key"]);
        }

        private static void AssertPost(RoutesTransport transport, string apiKey = FixtureApiKey,
            string path = RoutesPath + "/list")
        {
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey))
                Assert.Equal(0, query.Count);
            else
            {
                Assert.Equal(1, query.Count);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class RoutesTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool rawErrorContent;
            private readonly bool failTransport;
            private HttpResponseMessage response;
            private HttpClient client;

            internal RoutesTransport(string payload, int status = 200, bool rawErrorContent = false,
                bool failTransport = false, string apiKey = FixtureApiKey)
            {
                this.payload = payload;
                this.status = status;
                this.rawErrorContent = rawErrorContent;
                this.failTransport = failTransport;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            internal Route4MeManagerV5 Manager { get; }
            internal int SendCount { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string MediaType { get; private set; }
            internal string Charset { get; private set; }
            internal string Body { get; private set; }

            private HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-routes-list.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                SendCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                if (request.Content != null)
                {
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                }

                if (failTransport) throw new HttpRequestException("Route list transport failed.");

                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = rawErrorContent
                        ? (HttpContent)new StringContent(payload)
                        : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
