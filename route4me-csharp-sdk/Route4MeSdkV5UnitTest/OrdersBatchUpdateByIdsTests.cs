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
    public class OrdersBatchUpdateByIdsTests
    {
        private const string FixtureApiKey = "fixture-key";
        private const string BatchUpdatePath = "/modules/api/v5.0/orders-platform/batch-update";
        private const string OrderUuid = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesTheCompleteRequestAndUpdatedOrderRows(string culture)
        {
            var request = (JObject)Parse("{'order_ids':['" + OrderUuid + "','second','" + OrderUuid + "']," +
                "'data':{'address_alias':'Café 日本語','service_time':0,'is_pending':false,'phone':null," +
                "'address_geo':{'lat':0,'lng':-0.1234567890123456789012345678}," +
                "'custom_data':{'flags':[],'extra':{},'enabled':false}},'future':{'value':null}}");
            var owner = new JObject { ["request"] = request };
            var original = request.ToString(Formatting.None);
            const string payload = "[{'order_id':9007199254740993,'order_uuid':'" + OrderUuid + "'," +
                "'address_alias':'Café 日本語','is_pending':false,'distance':0.1234567890123456789012345678," +
                "'future':{'timestamp':'2030-01-02T03:04:05Z','value':null}}," +
                "{'order_id':29,'order_uuid':'second','service_time':0}]";

            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new UpdateTransport(payload))
                {
                    var result = transport.Manager.BatchUpdateOrdersByIds(request, out var error);

                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(payload), result));
                    Assert.Equal(JTokenType.String, result[0]["future"]["timestamp"].Type);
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
        [InlineData("{'order_ids':'fixture','data':{}}")]
        [InlineData("{'order_ids':[],'data':{}}")]
        [InlineData("{'order_ids':['fixture']}")]
        [InlineData("{'order_ids':['fixture'],'data':null}")]
        [InlineData("{'order_ids':['fixture'],'data':[]}")]
        public void RequiresTargetIdsAndADataObjectBeforeTransport(string payload)
        {
            var request = payload == null ? null : (JObject)Parse(payload);
            using (var transport = new UpdateTransport("[]"))
            {
                Assert.Null(transport.Manager.BatchUpdateOrdersByIds(request, out var error));
                Assert.False(error.Status);
                Assert.Contains("nonempty order_ids array and a data object", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語 %26")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheApiKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new UpdateTransport("[]", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.BatchUpdateOrdersByIds(Request(), out var error));
                Assert.Null(error);
                AssertPost(transport, apiKey);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void KeepsAnEmptyUpdatedListDistinctFromEmptyOrNullJson(string payload)
        {
            using (var transport = new UpdateTransport(payload))
            {
                var result = transport.Manager.BatchUpdateOrdersByIds(Request(), out var error);

                Assert.Null(error);
                if (payload == "[]") Assert.Empty(result);
                else Assert.Null(result);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("42")]
        [InlineData("[{'order_id':]")]
        public void InvalidJsonUsesTheSdkErrorShape(string payload)
        {
            using (var transport = new UpdateTransport(payload))
            {
                Assert.Null(transport.Manager.BatchUpdateOrdersByIds(Request(), out var error));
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
            const string message = "An order ID is invalid.";
            const string payload = "{\"status\":false,\"code\":406,\"messages\":{\"order_ids\":[\"" +
                message + "\"]}}";
            using (var transport = new UpdateTransport(payload, status: 406, rawErrorContent: !streamError))
            {
                var request = Request();
                request["data"] = new JObject();

                Assert.Null(transport.Manager.BatchUpdateOrdersByIds(request, out var error));
                Assert.False(error.Status);
                Assert.True(JToken.DeepEquals(request, Parse(transport.Body)));
                if (streamError)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal(message, Assert.Single(error.Messages["order_ids"]));
                }
                else
                {
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                }

                AssertPost(transport);
            }
        }

        [Fact]
        public void ReportsTransportFailureWithoutRetryingTheMutation()
        {
            using (var transport = new UpdateTransport("[]", failTransport: true))
            {
                Assert.Null(transport.Manager.BatchUpdateOrdersByIds(Request(), out var error));
                Assert.False(error.Status);
                Assert.Contains("Orders batch update transport failed.", Assert.Single(error.Messages["Error"]));
                AssertPost(transport);
            }
        }

        [Fact]
        public void ExistingFilteredBatchUpdateKeepsItsPutRequestAndEnvelope()
        {
            using (var transport = new UpdateTransport("{'status':true,'async':true}"))
            {
                var request = new JObject
                {
                    ["data"] = new JObject { ["service_time"] = 0 },
                    ["filters"] = new JObject { ["order_ids"] = new JArray(123, 456) }
                };

                var result = transport.Manager.BatchUpdateOrdersByFilters(request, out var error);

                Assert.Null(error);
                Assert.True((bool)result["status"]);
                Assert.True((bool)result["async"]);
                Assert.True(JToken.DeepEquals(request, Parse(transport.Body)));
                Assert.Equal(1, transport.SendCount);
                Assert.Equal(HttpMethod.Put, transport.Method);
                Assert.Equal(BatchUpdatePath + "/filter", transport.Uri.AbsolutePath);
                Assert.Equal(FixtureApiKey, HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
            }
        }

        private static JObject Request() => new JObject
        {
            ["order_ids"] = new JArray(OrderUuid),
            ["data"] = new JObject { ["service_time"] = 0 }
        };

        private static void AssertPost(UpdateTransport transport, string apiKey = FixtureApiKey)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(BatchUpdatePath, transport.Uri.AbsolutePath);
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

        private sealed class UpdateTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool rawErrorContent;
            private readonly bool failTransport;
            private HttpResponseMessage response;
            private HttpClient client;

            internal UpdateTransport(string payload, int status = 200, bool rawErrorContent = false,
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
                return new HttpClientHolder(client, "offline-orders-batch-update-by-id.invalid");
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

                if (failTransport) throw new HttpRequestException("Orders batch update transport failed.");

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
