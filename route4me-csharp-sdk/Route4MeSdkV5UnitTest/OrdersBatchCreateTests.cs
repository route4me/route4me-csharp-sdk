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
    public class OrdersBatchCreateTests
    {
        private const string FixtureApiKey = "fixture-key";
        private const string BatchCreatePath = "/modules/api/v5.0/orders-platform/batch-create";
        private const string SearchPath = "/modules/api/v5.0/orders-platform";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesTheCompleteRequestAndResponse(string culture)
        {
            var request = (JObject)Parse("{'data':[{'address_1':'Café 日本語','cached_lat':0," +
                "'cached_lng':-0.1234567890123456789012345678,'address_geo':{'lat':0,'lng':2.125}," +
                "'is_pending':false,'service_time':0,'custom_data':{'value':null,'flags':[]}}," +
                "{'address_1':'Second order','phone':null,'group':'fixture','pieces':2}]," +
                "'future':{'enabled':false,'value':null}}");
            var owner = new JObject { ["request"] = request };
            var original = request.ToString(Formatting.None);
            const string payload = "{'status':true,'async':true,'job_id':'fixture-job'," +
                "'data':[{'order_id':9007199254740993,'metadata':{'ratio':0.1234567890123456789012345678}}]," +
                "'future':{'timestamp':'2030-01-02T03:04:05Z','value':null}}";

            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new BatchTransport(payload))
                {
                    var result = transport.Manager.BatchCreateOrders(request, out var error);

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
        [InlineData("{'data':null}")]
        [InlineData("{'data':[]}")]
        [InlineData("{'data':{}}")]
        public void RequiresANonemptyDataArrayBeforeTransport(string payload)
        {
            var request = payload == null ? null : (JObject)Parse(payload);
            using (var transport = new BatchTransport("{}"))
            {
                Assert.Null(transport.Manager.BatchCreateOrders(request, out var error));
                Assert.False(error.Status);
                Assert.Contains("nonempty orders data array", Assert.Single(error.Messages["Error"]));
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
            using (var transport = new BatchTransport("{}", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.BatchCreateOrders(Request(), out var error));
                Assert.Null(error);
                AssertPost(transport, apiKey);
            }
        }

        [Theory]
        [InlineData("{'status':true}")]
        [InlineData("{'status':false,'async':false}")]
        [InlineData("{'status':true,'async':false}")]
        [InlineData("{'async':true}")]
        public void KeepsStatusAndAsyncAsIndependentFields(string payload)
        {
            using (var transport = new BatchTransport(payload))
            {
                var result = transport.Manager.BatchCreateOrders(Request(), out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void EmptyOrNullSuccessDoesNotCreateAnError(string payload)
        {
            using (var transport = new BatchTransport(payload))
            {
                Assert.Null(transport.Manager.BatchCreateOrders(Request(), out var error));
                Assert.Null(error);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("42")]
        [InlineData("{'status':]")]
        public void InvalidJsonUsesTheSdkErrorShape(string payload)
        {
            using (var transport = new BatchTransport(payload))
            {
                Assert.Null(transport.Manager.BatchCreateOrders(Request(), out var error));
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
            const string message = "An order address is required.";
            const string payload = "{\"status\":false,\"code\":406,\"messages\":{\"data.0.address_1\":[\"" +
                message + "\"]}}";
            using (var transport = new BatchTransport(payload, status: 406, rawErrorContent: !streamError))
            {
                var request = new JObject { ["data"] = new JArray(new JObject()) };

                Assert.Null(transport.Manager.BatchCreateOrders(request, out var error));
                Assert.False(error.Status);
                Assert.True(JToken.DeepEquals(request, Parse(transport.Body)));
                if (streamError)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal(message, Assert.Single(error.Messages["data.0.address_1"]));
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
            using (var transport = new BatchTransport("{}", failTransport: true))
            {
                Assert.Null(transport.Manager.BatchCreateOrders(Request(), out var error));
                Assert.False(error.Status);
                Assert.Contains("Orders batch creation transport failed.", Assert.Single(error.Messages["Error"]));
                AssertPost(transport);
            }
        }

        [Fact]
        public void ExistingFilteredBatchUpdateKeepsItsPutRequest()
        {
            using (var transport = new BatchTransport("{'status':true}"))
            {
                var request = new JObject
                {
                    ["data"] = new JObject { ["service_time"] = 0 },
                    ["filters"] = new JObject { ["order_ids"] = new JArray(123, 456) }
                };

                var result = transport.Manager.BatchUpdateOrdersByFilters(request, out var error);

                Assert.Null(error);
                Assert.True((bool)result["status"]);
                Assert.True(JToken.DeepEquals(request, Parse(transport.Body)));
                Assert.Equal(1, transport.SendCount);
                Assert.Equal(HttpMethod.Put, transport.Method);
                Assert.Equal("/modules/api/v5.0/orders-platform/batch-update/filter", transport.Uri.AbsolutePath);
                Assert.Equal(FixtureApiKey, HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
            }
        }

        [Theory]
        [InlineData("{'order_ids':[1,9007199254740993],'limit':10,'offset':0}")]
        [InlineData("{'filters':{'created_timestamp':[0,1893456000],'statuses':[1]},'search':'Café 日本語 +&',"
            + "'fields':['order_id'],'order_by':[['created_timestamp','desc']],"
            + "'return_provided_fields_as_map':false,'addition':null,'limit':20,'offset':0}")]
        public void PreservesOrdersPlatformCriteriaAndResultsEnvelope(string criteria)
        {
            const string payload = "{'results':[{'order_id':9007199254740993,'custom':"
                + "{'amount':0.1234567890123456789012345678,'date':'2030-01-02T03:04:05Z','active':false}},"
                + "{'order_id':123,'custom':null}],'total':9007199254740993,'fields':['order_id'],"
                + "'extra':{'cursor':null,'more':true}}";
            var request = (JObject)Parse(criteria);
            var owner = new JObject { ["request"] = request };
            var original = request.ToString(Formatting.None);

            using (var transport = new BatchTransport(payload))
            {
                var result = transport.Manager.SearchOrders(request, out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.Equal(JTokenType.String, result["results"][0]["custom"]["date"].Type);
                Assert.Equal(original, transport.Body);
                Assert.Equal(original, request.ToString(Formatting.None));
                Assert.Same(request, owner["request"]);
                AssertPost(transport, path: SearchPath);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語 %26")]
        [InlineData(null)]
        [InlineData("")]
        public void SearchEncodesOnlyTheQueryApiKey(string apiKey)
        {
            using (var transport = new BatchTransport("{'results':[]}", apiKey: apiKey))
            {
                var result = transport.Manager.SearchOrders(new JObject(), out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["results"]));
                Assert.Equal("{}", transport.Body);
                AssertPost(transport, apiKey, SearchPath);
            }
        }

        [Fact]
        public void MissingSearchCriteriaSendsAnEmptyObject()
        {
            using (var transport = new BatchTransport("{'results':[],'total':0,'fields':null}"))
            {
                var result = transport.Manager.SearchOrders(null, out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["results"]));
                Assert.Equal(0L, (long)result["total"]);
                Assert.Equal(JTokenType.Null, result["fields"].Type);
                Assert.Equal("{}", transport.Body);
                AssertPost(transport, path: SearchPath);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void EmptySearchSuccessKeepsNoError(string payload)
        {
            using (var transport = new BatchTransport(payload))
            {
                Assert.Null(transport.Manager.SearchOrders(null, out var error));
                Assert.Null(error);
                AssertPost(transport, path: SearchPath);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SearchReportsHttpFailuresThroughTheSdkErrorChannel(bool streamError)
        {
            const string payload = "{\"status\":false,\"code\":406,\"messages\":{\"limit\":[\"Invalid limit\"]}}";
            using (var transport = new BatchTransport(payload, status: 406, rawErrorContent: !streamError))
            {
                var request = new JObject { ["limit"] = -1 };
                Assert.Null(transport.Manager.SearchOrders(request, out var error));

                Assert.False(error.Status);
                if (streamError)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Invalid limit", Assert.Single(error.Messages["limit"]));
                }
                else
                {
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                }

                Assert.True(JToken.DeepEquals(request, Parse(transport.Body)));
                AssertPost(transport, path: SearchPath);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{'results':]")]
        public void SearchReportsInvalidJson(string payload)
        {
            using (var transport = new BatchTransport(payload))
            {
                Assert.Null(transport.Manager.SearchOrders(null, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertPost(transport, path: SearchPath);
            }
        }

        [Fact]
        public void SearchRetainsBusinessErrorsInTheResponseObject()
        {
            const string payload = "{'errors':['Provider rejected the search.'],'extra':{'retryable':false}}";
            using (var transport = new BatchTransport(payload))
            {
                var result = transport.Manager.SearchOrders(null, out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertPost(transport, path: SearchPath);
            }
        }

        private static JObject Request() => new JObject
        {
            ["data"] = new JArray(new JObject { ["address_1"] = "Fixture order" })
        };

        private static void AssertPost(BatchTransport transport, string apiKey = FixtureApiKey,
            string path = BatchCreatePath)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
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

        private sealed class BatchTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool rawErrorContent;
            private readonly bool failTransport;
            private HttpResponseMessage response;
            private HttpClient client;

            internal BatchTransport(string payload, int status = 200, bool rawErrorContent = false,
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
                return new HttpClientHolder(client, "offline-orders-batch-create.invalid");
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

                if (failTransport) throw new HttpRequestException("Orders batch creation transport failed.");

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
