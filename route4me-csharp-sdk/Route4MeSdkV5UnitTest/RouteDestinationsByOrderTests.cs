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
    public class RouteDestinationsByOrderTests
    {
        private const string OrderUuid = "0123456789ABCDEF0123456789ABCDEF";
        private const string FixtureApiKey = "fixture-key";
        private const string DestinationsPath = "/modules/api/v5.0/route-destinations";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesTheCompleteItemsEnvelope(string culture)
        {
            const string payload = "{'items':[{'route_destination_id':9007199254740993," +
                "'route_id':'first-route','order_uuid':'" + OrderUuid + "','address':'Café 日本語'," +
                "'coordinates':{'lat':0.1234567890123456789012345678,'lng':-1.125},'future':[null,false,0]}," +
                "{'route_destination_id':27,'route_id':'second-route','notes':[]}]," +
                "'future':{'timestamp':'2030-01-02T03:04:05Z','value':null}}";
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new DestinationsTransport(payload))
                {
                    var result = transport.Manager.GetDestinationsByOrder(OrderUuid, out var error);

                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(payload), result));
                    Assert.Equal(2, ((JArray)result["items"]).Count);
                    Assert.Equal(JTokenType.String, result["future"]["timestamp"].Type);
                    Assert.False(transport.ResponseStream.CanRead);
                    AssertOrderGet(transport, OrderUuid);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData(" order /?&=+# café 日本語 %26 ")]
        [InlineData("%2F%2E%2E%23")]
        public void PassesTheOrderUuidAsOneEscapedSegment(string value)
        {
            using (var transport = new DestinationsTransport("{'items':[]}"))
            {
                var result = transport.Manager.GetDestinationsByOrder(value, out var error);
                Assert.Null(error);
                Assert.Empty((JArray)result["items"]);
                AssertOrderGet(transport, value);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語 %26")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheApiKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new DestinationsTransport("{}", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.GetDestinationsByOrder(OrderUuid, out var error));
                Assert.Null(error);
                AssertOrderGet(transport, OrderUuid, apiKey);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void InvalidOrderUuidFailsBeforeTransport(string orderUuid)
        {
            using (var transport = new DestinationsTransport("{}"))
            {
                Assert.Null(transport.Manager.GetDestinationsByOrder(orderUuid, out var error));
                Assert.False(error.Status);
                Assert.Contains("order UUID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("{'items':null}")]
        public void PreservesTheMeaningOfNullOrEmptySuccess(string payload)
        {
            using (var transport = new DestinationsTransport(payload))
            {
                var result = transport.Manager.GetDestinationsByOrder(OrderUuid, out var error);

                Assert.Null(error);
                if (payload == "{'items':null}")
                    Assert.Equal(JTokenType.Null, result["items"].Type);
                else
                    Assert.Null(result);

                AssertOrderGet(transport, OrderUuid);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("17")]
        [InlineData("{'items':]")]
        public void InvalidJsonUsesTheSdkErrorShape(string payload)
        {
            using (var transport = new DestinationsTransport(payload))
            {
                Assert.Null(transport.Manager.GetDestinationsByOrder(OrderUuid, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertOrderGet(transport, OrderUuid);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void ReportsRequestFailuresThroughTheSdkErrorChannel(string failure)
        {
            using (var transport = new DestinationsTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.GetDestinationsByOrder(OrderUuid, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertOrderGet(transport, OrderUuid);
            }
        }

        [Fact]
        public void ExistingNumericLookupKeepsItsRequestAndObjectResponse()
        {
            using (var transport = new DestinationsTransport("{'route_destination_id':11,'future':[]}"))
            {
                var result = transport.Manager.GetDestination(11, out var error);

                Assert.Null(error);
                Assert.Equal(11, (int)result["route_destination_id"]);
                Assert.Empty((JArray)result["future"]);
                AssertBodylessGet(transport);
                Assert.Equal(DestinationsPath + "/11", transport.Uri.AbsolutePath);
                Assert.Equal(FixtureApiKey, HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
            }
        }

        private static void AssertOrderGet(DestinationsTransport transport, string orderUuid,
            string apiKey = FixtureApiKey)
        {
            AssertBodylessGet(transport);
            var prefix = DestinationsPath + "/order/";
            Assert.StartsWith(prefix, transport.Uri.AbsolutePath);
            var orderSegment = transport.Uri.AbsolutePath.Substring(prefix.Length);
            Assert.DoesNotContain("/", orderSegment);
            Assert.Equal(orderUuid, Uri.UnescapeDataString(orderSegment));
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 0 : 1, query.Count);
            if (!string.IsNullOrEmpty(apiKey))
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
        }

        private static void AssertBodylessGet(DestinationsTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasContent);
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

        private sealed class DestinationsTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            private HttpClient client;

            internal DestinationsTransport(string payload, string failure = null, string apiKey = FixtureApiKey)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount { get; private set; }
            internal int SendCount { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal bool HasContent { get; private set; }
            internal Stream ResponseStream { get; private set; }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-route-destinations-by-order.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                SendCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasContent = request.Content != null;
                if (failure == "transport") throw new HttpRequestException("Order destinations transport failed.");
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));

                var status = failure == "404" ? HttpStatusCode.NotFound : HttpStatusCode.OK;
                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return Task.FromResult(response);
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
