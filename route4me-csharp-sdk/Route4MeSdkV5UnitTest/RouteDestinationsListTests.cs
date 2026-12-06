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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteDestinationsListTests
    {
        private const string FixtureApiKey = "fixture-key";
        private const string ListPath = "/modules/api/v5.0/route-destinations/list";
        private const string RouteId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesTheFullRequestAndPaginatedResponse(string culture)
        {
            var request = (JObject)Parse("{'filters':{'route_id':['" + RouteId + "','second-route']," +
                "'address_stop_type':['DELIVERY','PICKUP'],'customer_po':'Café 日本語'," +
                "'distance_to_next_destination':[0,123.125]},'not_filters':{'member_id':7}," +
                "'order_by':[['arrival_time','desc'],['destination_alias','asc']], 'page':2,'per_page':20," +
                "'group_by':'route_id','timezone':'Etc/UTC','fields':['route_id','route_destination_id']," +
                "'route':{'filters':{'schedule_date':['2030-01-01','2030-01-02']}}," +
                "'future':{'flag':false,'value':null}}");
            var owner = new JObject { ["request"] = request };
            var original = request.ToString(Formatting.None);
            const string payload = "{'items':[{'route_destination_id':9007199254740993,'route_id':'first-route'," +
                "'destination_alias':'Café 日本語','distance_to_next_destination':0.1234567890123456789012345678}," +
                "{'route_destination_id':18,'route_id':'second-route','destination_alias':null}]," +
                "'current_page_index':2,'total_items_count':53,'future':{'timestamp':'2030-01-02T03:04:05Z'}}";
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new ListTransport(payload))
                {
                    var result = transport.Manager.GetDestinationsList(request, out var error);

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
        [InlineData("{'filters':null}")]
        [InlineData("{'filters':[]}")]
        [InlineData("{'filters':'route_id'}")]
        public void RequiresAFiltersObjectBeforeTransport(string payload)
        {
            var request = payload == null ? null : (JObject)Parse(payload);
            using (var transport = new ListTransport("{}"))
            {
                Assert.Null(transport.Manager.GetDestinationsList(request, out var error));
                Assert.False(error.Status);
                Assert.Contains("filters object", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData("{'filters':{}}")]
        [InlineData("{'filters':{'route_id':'0123456789ABCDEF0123456789ABCDEF'}}")]
        [InlineData("{'filters':{'route_id':['0123456789ABCDEF0123456789ABCDEF']},'page':null,'fields':[]}")]
        public void SendsBothRouteFilterFormsWithoutRewritingTheBody(string payload)
        {
            var request = (JObject)Parse(payload);
            using (var transport = new ListTransport("{'items':[],'current_page_index':1,'total_items_count':0}"))
            {
                var result = transport.Manager.GetDestinationsList(request, out var error);

                Assert.Null(error);
                Assert.Empty((JArray)result["items"]);
                Assert.Equal(0, (int)result["total_items_count"]);
                Assert.True(JToken.DeepEquals(request, Parse(transport.Body)));
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語 %26")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheApiKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new ListTransport("{}", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.GetDestinationsList(EmptyFilters(), out var error));
                Assert.Null(error);
                AssertPost(transport, apiKey);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void EmptyOrNullSuccessDoesNotCreateAnError(string payload)
        {
            using (var transport = new ListTransport(payload))
            {
                Assert.Null(transport.Manager.GetDestinationsList(EmptyFilters(), out var error));
                Assert.Null(error);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("42")]
        [InlineData("{'items':]")]
        public void InvalidJsonUsesTheSdkErrorShape(string payload)
        {
            using (var transport = new ListTransport(payload))
            {
                Assert.Null(transport.Manager.GetDestinationsList(EmptyFilters(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReportsValidationFailuresThroughTheSdkErrorChannel(bool streamError)
        {
            const string message = "The per_page must be at least 1.";
            const string payload = "{\"status\":false,\"code\":406,\"messages\":{\"per_page\":[\"" + message + "\"]}}";
            using (var transport = new ListTransport(payload, status: 406, rawErrorContent: !streamError))
            {
                var request = EmptyFilters();
                request["per_page"] = 0;

                Assert.Null(transport.Manager.GetDestinationsList(request, out var error));
                Assert.False(error.Status);
                Assert.Equal(0, (int)Parse(transport.Body)["per_page"]);
                if (streamError)
                {
                    Assert.Equal(406, error.Code);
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
        public void ReportsTransportFailuresThroughTheSdkErrorChannel()
        {
            using (var transport = new ListTransport("{}", failTransport: true))
            {
                Assert.Null(transport.Manager.GetDestinationsList(EmptyFilters(), out var error));
                Assert.False(error.Status);
                Assert.Contains("Route destinations list transport failed.", Assert.Single(error.Messages["Error"]));
                AssertPost(transport);
            }
        }

        [Fact]
        public void DestinationFieldMetadataKeepsItsBodylessGet()
        {
            const string payload = "{\"fields\":[{\"label\":\"Stop number\",\"value\":\"stop_id\"}]}";
            using (var transport = new ListTransport(payload))
            {
                var result = transport.Manager.GetDestinationFields(out var error);

                Assert.Null(error);
                Assert.Equal("stop_id", Assert.Single(result.Fields).Value);
                Assert.Equal(1, transport.SendCount);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(ListPath + "/fields", transport.Uri.AbsolutePath);
                Assert.Equal(FixtureApiKey, HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
                Assert.Null(transport.Body);
            }
        }

        private static JObject EmptyFilters() => new JObject { ["filters"] = new JObject() };

        private static void AssertPost(ListTransport transport, string apiKey = FixtureApiKey)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(ListPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 0 : 1, query.Count);
            if (!string.IsNullOrEmpty(apiKey))
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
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

        private sealed class ListTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool rawErrorContent;
            private readonly bool failTransport;
            private HttpResponseMessage response;
            private HttpClient client;

            internal ListTransport(string payload, int status = 200, bool rawErrorContent = false,
                bool failTransport = false, string apiKey = FixtureApiKey)
            {
                this.payload = payload;
                this.status = status;
                this.rawErrorContent = rawErrorContent;
                this.failTransport = failTransport;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount { get; private set; }
            internal int SendCount { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string MediaType { get; private set; }
            internal string Charset { get; private set; }
            internal string Body { get; private set; }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-route-destinations-list.invalid");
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

                if (failTransport) throw new HttpRequestException("Route destinations list transport failed.");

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
