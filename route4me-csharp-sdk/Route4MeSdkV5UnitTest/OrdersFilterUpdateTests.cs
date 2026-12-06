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
using Route4MeSDK.QueryTypes;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OrdersFilterUpdateTests
    {
        private const string UpdatePath = "/modules/api/v5.0/orders-platform/batch-update/filter";
        private const string DeletePath = "/modules/api/v5.0/orders-platform/batch-delete";
        private const string FixtureOrderId = "fixture-order";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void PreservesThePayloadResponseAndCallerOwnership(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var request = Parse(@"{
                    'data':{'address_alias':'fixture /?&=+# café 日本語','service_time':0,
                        'EXT_FIELD_custom_data':{'at':'2100-01-01T10:15:30+02:00','enabled':false,
                            'amount':0.1234567890123456789012345678,'optional':null}},
                    'search':{'query':'fixture ""text"" \\ %2F','matches':{'address_alias':'fixture'}},
                    'filters':{'order_ids':['fixture-order','fixture-order'],'excluded_ids':[],
                        'only_geocoded':false,'created_timestamp':[0,9007199254740993]},
                    'future':{'items':[null,{},[]]}
                }");
                var owner = new JObject { ["request"] = request };
                var parent = request.Parent;
                var data = request["data"];
                var filters = request["filters"];
                var before = request.ToString(Formatting.None);
                const string response = @"{'status':false,'async':true,
                    'future':{'at':'2100-01-01T10:15:30+02:00','count':9007199254740993,
                        'amount':0.1234567890123456789012345678,'values':[false,0,null,{},[]]}}";
                using (var transport = new OrdersTransport(response))
                {
                    var result = transport.Manager.BatchUpdateOrdersByFilters(request, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(response), result));
                    Assert.False((bool)result["status"]);
                    Assert.True((bool)result["async"]);
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(9007199254740993L, (long)result["future"]["count"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                    Assert.Equal(before, transport.Body);
                    Assert.Equal(before, request.ToString(Formatting.None));
                    Assert.Same(parent, request.Parent);
                    Assert.Same(data, request["data"]);
                    Assert.Same(filters, request["filters"]);
                    Assert.Same(request, owner["request"]);
                    AssertPut(transport);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("{'status':true,'async':true}")]
        [InlineData("{'status':false,'async':false}")]
        [InlineData("{'success':1}")]
        [InlineData("{'success':0}")]
        [InlineData("{'status':null,'async':false,'success':null,'future':[]}")]
        public void PreservesPublishedResponseFormsWithoutInferringSuccess(string payload)
        {
            using (var transport = new OrdersTransport(payload))
            {
                var result = transport.Manager.BatchUpdateOrdersByFilters(Request(), out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertPut(transport);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new OrdersTransport("{}", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.BatchUpdateOrdersByFilters(Request(), out var error));
                Assert.Null(error);
                AssertPut(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{'data':null,'search':null,'filters':null}")]
        [InlineData("{'data':{},'search':{},'filters':{}}")]
        [InlineData("{'data':{'service_time':0},'search':{'query':''},'filters':{'order_ids':[],'only_geocoded':false}}")]
        [InlineData("{'future':{'enabled':false,'count':0,'value':null,'items':[]}}")]
        public void LeavesOmittedAndExplicitValuesForApiValidation(string json)
        {
            var request = Parse(json);
            var before = request.ToString(Formatting.None);
            using (var transport = new OrdersTransport("{}"))
            {
                Assert.Empty(transport.Manager.BatchUpdateOrdersByFilters(request, out var error));
                Assert.Null(error);
                Assert.Equal(before, transport.Body);
                Assert.Equal(before, request.ToString(Formatting.None));
                AssertPut(transport);
            }
        }

        [Fact]
        public void RejectsANullRequestBeforeTransport()
        {
            using (var transport = new OrdersTransport("{}"))
            {
                Assert.Null(transport.Manager.BatchUpdateOrdersByFilters(null, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{'status':null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesEmptyAndNullResponseSemantics(string payload)
        {
            using (var transport = new OrdersTransport(payload))
            {
                var result = transport.Manager.BatchUpdateOrdersByFilters(Request(), out var error);
                Assert.Null(error);
                if (string.IsNullOrWhiteSpace(payload) || payload == "null") Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertPut(transport);
            }
        }

        [Theory]
        [InlineData(403, false)]
        [InlineData(406, true)]
        [InlineData(500, false)]
        public void PreservesStructuredAndRawMutationErrors(int status, bool streamContent)
        {
            const string json = "{\"status\":false,\"code\":406,\"messages\":{\"fixture\":[\"Invalid order filter\"]}}";
            using (var transport = new OrdersTransport(json, status, streamContent))
            {
                Assert.Null(transport.Manager.BatchUpdateOrdersByFilters(Request(), out var error));
                Assert.False(error.Status);
                if (streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Invalid order filter", Assert.Single(error.Messages["fixture"]));
                }
                else Assert.Equal(json, Assert.Single(error.Messages["ErrorMessageContent"]));
                AssertPut(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void PreservesTransportErrors(string failure)
        {
            using (var transport = new OrdersTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.BatchUpdateOrdersByFilters(Request(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                if (failure == "transport")
                    Assert.Contains("Fixture transport failed", Assert.Single(error.Messages["Error"]));
                AssertPut(transport);
            }
        }

        [Theory]
        [InlineData("{\"invalid\":]}")]
        [InlineData("[]")]
        [InlineData("42")]
        public void MapsInvalidJsonToTheExistingErrorShape(string payload)
        {
            using (var transport = new OrdersTransport(payload))
            {
                Assert.Null(transport.Manager.BatchUpdateOrdersByFilters(Request(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertPut(transport);
            }
        }

        [Theory]
        [InlineData("archive")]
        [InlineData("history")]
        public void ExistingV5OrderReadsKeepTheirRequests(string operation)
        {
            using (var transport = new OrdersTransport(operation == "archive"
                ? "{\"items\":[],\"next_page_cursor\":null}" : "{\"results\":[]}"))
            {
                if (operation == "archive")
                {
                    var result = transport.Manager.GetArchivedOrders(null, out var error);
                    Assert.Null(error);
                    Assert.Empty(result.Items);
                    Assert.Null(result.NextPageCursor);
                }
                else
                {
                    var result = transport.Manager.GetOrderHistory(null, out var error);
                    Assert.Null(error);
                    Assert.Empty((JArray)result["results"]);
                }
                AssertCommon(transport);
                Assert.Equal(operation == "archive" ? HttpMethod.Post : HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/orders/" + operation, transport.Uri.AbsolutePath);
                if (operation == "archive")
                {
                    Assert.Equal("{}", transport.Body);
                    Assert.Equal("application/json", transport.MediaType);
                    Assert.False(transport.RequestStream.CanRead);
                }
                else Assert.Null(transport.Body);
            }
        }

        [Fact]
        public void ExistingLegacyOrderListKeepsItsTypedResponse()
        {
            using (var transport = new OrdersTransport(
                "{\"results\":[{\"order_id\":42,\"address_1\":\"Fixture\"}],\"total\":1}"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var rows = manager.GetOrders(new OrderParameters { Limit = 1 }, out var total, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal((uint)1, total);
                var row = Assert.Single(rows);
                Assert.Equal(42, row.OrderId);
                Assert.Equal("Fixture", row.Address1);
                Assert.Equal(1, transport.AcquireCount);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api.v4/order.php", transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("1", query["limit"]);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void BatchDeletionPreservesIdsInInputOrderAndTheCompleteResponse(string cultureName)
        {
            var orderIds = new[] { "second /?&=# café 日本語", FixtureOrderId, "second /?&=# café 日本語" };
            var snapshot = (string[])orderIds.Clone();
            const string payload = "{'status':false,'async':true,'future':{'at':'2030-01-02T03:04:05+01:00'," +
                "'count':9007199254740993,'amount':0.1234567890123456789012345678,'values':[null,0,false,{}]}}";
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new OrdersTransport(payload))
                {
                    var result = transport.Manager.BatchDeleteOrders(orderIds, out var error);

                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(payload), result));
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(9007199254740993L, result["future"]["count"].Value<long>());
                    Assert.Equal(0.1234567890123456789012345678m, result["future"]["amount"].Value<decimal>());
                    var body = Parse(transport.Body);
                    Assert.Equal("order_ids", Assert.Single(body.Properties()).Name);
                    Assert.Equal(snapshot, Assert.IsType<JArray>(body["order_ids"]).Values<string>());
                    Assert.Equal(snapshot, orderIds);
                    AssertBatchDeletePost(transport);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Theory]
        [InlineData("{'status':true}")]
        [InlineData("{'status':false}")]
        [InlineData("{'status':true,'async':true}")]
        [InlineData("{'status':null}")]
        [InlineData("{}")]
        public void BatchDeletionReturnsStatusWithoutInferringSuccess(string payload)
        {
            using (var transport = new OrdersTransport(payload))
            {
                var result = transport.Manager.BatchDeleteOrders(new[] { FixtureOrderId }, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertBatchDeletePost(transport);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語 %26")]
        [InlineData(null)]
        [InlineData("")]
        public void BatchDeletionEncodesTheKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new OrdersTransport("{\"status\":true}", apiKey: apiKey))
            {
                var result = transport.Manager.BatchDeleteOrders(new[] { FixtureOrderId }, out var error);
                Assert.Null(error);
                Assert.True(result["status"].Value<bool>());
                Assert.Equal("{\"order_ids\":[\"fixture-order\"]}", transport.Body);
                AssertBatchDeletePost(transport);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BatchDeletionRequiresAtLeastOneOrderId(bool empty)
        {
            using (var transport = new OrdersTransport("{}"))
            {
                Assert.Null(transport.Manager.BatchDeleteOrders(empty ? Array.Empty<string>() : null, out var error));
                Assert.False(error.Status);
                Assert.Contains("order ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void BatchDeletionPreservesEmptyAndNullResponses(string payload)
        {
            using (var transport = new OrdersTransport(payload))
            {
                Assert.Null(transport.Manager.BatchDeleteOrders(new[] { FixtureOrderId }, out var error));
                Assert.Null(error);
                AssertBatchDeletePost(transport);
            }
        }

        [Theory]
        [InlineData("validation", 406, "{\"status\":false,\"code\":406,\"messages\":{\"order_ids\":[\"Invalid order selection\"]}}")]
        [InlineData("raw", 403, "{\"error\":\"Order deletion not permitted\"}")]
        [InlineData("invalid-json", 200, "{")]
        [InlineData("array", 200, "[]")]
        [InlineData("transport", 200, "{}")]
        [InlineData("canceled", 200, "{}")]
        public void BatchDeletionReportsFailuresThroughTheSdkErrorChannel(string failure, int status, string payload)
        {
            using (var transport = new OrdersTransport(payload, status, streamContent: failure != "raw",
                failure: failure))
            {
                Assert.Null(transport.Manager.BatchDeleteOrders(new[] { FixtureOrderId }, out var error));
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Invalid order selection", Assert.Single(error.Messages["order_ids"]));
                }
                else if (failure == "raw")
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                    Assert.NotEmpty(Assert.Single(error.Messages["Error"]));
                AssertBatchDeletePost(transport);
            }
        }

        private static JObject Request() => Parse(
            "{'data':{'address_alias':'Fixture'},'filters':{'order_ids':['fixture-order']}}");

        private static JObject Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JObject.Load(reader);
        }

        private static void AssertPut(OrdersTransport transport)
        {
            AssertCommon(transport);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal(UpdatePath, transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.False(transport.RequestStream.CanRead);
        }

        private static void AssertBatchDeletePost(OrdersTransport transport)
        {
            AssertCommon(transport);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(DeletePath, transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.False(transport.RequestStream.CanRead);
        }

        private static void AssertCommon(OrdersTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.True(transport.CanBeCanceled);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? 0 : 1, query.Count);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? null : transport.ApiKey, query["api_key"]);
            if (!string.IsNullOrEmpty(transport.ApiKey))
                Assert.Equal(new[] { transport.ApiKey }, query.GetValues("api_key"));
        }

        private sealed class OrdersTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool streamContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal readonly Route4MeManagerV5 Manager;
            internal readonly string ApiKey;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Body;
            internal string MediaType;
            internal string Charset;
            internal string Accept;
            internal bool CanBeCanceled;
            internal Stream RequestStream;

            internal OrdersTransport(string payload, int status = 200, bool streamContent = true,
                string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.status = status;
                this.streamContent = streamContent;
                this.failure = failure;
                ApiKey = apiKey;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-orders-filter-update.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                CanBeCanceled = token.CanBeCanceled;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = streamContent
                        ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                        : new StringContent(payload, Encoding.UTF8, "application/json")
                };
                return response;
            }

            public void Dispose() { response?.Dispose(); Client?.Dispose(); }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly OrdersTransport owner;
                internal FakeHandler(OrdersTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
