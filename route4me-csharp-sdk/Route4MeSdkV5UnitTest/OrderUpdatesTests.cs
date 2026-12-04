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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OrderUpdatesTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void RetainsThePublishedDataAndAdditionalValues(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "{\"data\":[{\"order_id\":9007199254740993,\"updated_timestamp\":\"4102444800\"," +
                    "\"EXT_FIELD_custom_data\":{\"name\":\"Café 東\",\"at\":\"2026-12-04T10:15:30+02:00\"," +
                    "\"empty\":\"\",\"nested\":{\"values\":[false,0,null,[],{}]}}}," +
                    "{\"order_id\":0,\"updated_timestamp\":4102444801,\"EXT_FIELD_custom_data\":null}]," +
                    "\"future\":{\"amount\":0.1234567890123456789012345678,\"enabled\":false}}";
                using (var transport = new UpdatesTransport(payload))
                {
                    var updates = transport.Manager.GetOrdersUpdates(4102444800L, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), updates));
                    Assert.Equal(2, ((JArray)updates["data"]).Count);
                    Assert.Equal(9007199254740993L, updates["data"][0]["order_id"].Value<long>());
                    Assert.Equal(JTokenType.String, updates["data"][0]["updated_timestamp"].Type);
                    Assert.Equal("4102444800", updates["data"][0]["updated_timestamp"].Value<string>());
                    Assert.Equal(JTokenType.String, updates["data"][0]["EXT_FIELD_custom_data"]["at"].Type);
                    Assert.Equal(JTokenType.Null, updates["data"][1]["EXT_FIELD_custom_data"].Type);
                    Assert.Equal(4102444801L, updates["data"][1]["updated_timestamp"].Value<long>());
                    Assert.Equal(0.1234567890123456789012345678m, updates["future"]["amount"].Value<decimal>());
                    AssertRequest(transport, 4102444800L);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(-1L)]
        [InlineData(4102444800L)]
        [InlineData(long.MinValue)]
        [InlineData(long.MaxValue)]
        public void SendsTheCompleteTimestampWithoutLocalBounds(long timestamp)
        {
            using (var transport = new UpdatesTransport("{\"data\":[]}"))
            {
                Assert.NotNull(transport.Manager.GetOrdersUpdates(timestamp, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, timestamp);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null}")]
        [InlineData("{\"data\":[null]}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptyAndNullValuesKeepTheirMeaning(string payload)
        {
            using (var transport = new UpdatesTransport(payload))
            {
                var updates = transport.Manager.GetOrdersUpdates(1767225600L, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(updates);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), updates));
                AssertRequest(transport, 1767225600L);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void FailuresUseTheExistingLegacyErrorConvention(string failure)
        {
            var payload = failure == "malformed" ? "{" : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{}";
            using (var transport = new UpdatesTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetOrdersUpdates(1767225600L, out var error));
                Assert.False(string.IsNullOrEmpty(error));
                if (failure == "404" || failure == "406") Assert.Contains(failure, error);
                if (failure == "transport") Assert.Contains("Fixture transport failure", error);
                AssertRequest(transport, 1767225600L);
                if (failure == "malformed" || failure == "array" || failure == "scalar")
                    Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingOrderListingKeepsItsEndpointAndTypedRows()
        {
            using (var transport = new UpdatesTransport("{\"results\":[{\"order_id\":42,\"address_1\":\"Fixture\"}],\"total\":1}"))
            {
                var orders = transport.Manager.GetOrders(new OrderParameters { Limit = 1 }, out var total, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal((uint)1, total);
                var order = Assert.Single(orders);
                Assert.Equal(42, order.OrderId);
                Assert.Equal("Fixture", order.Address1);
                Assert.Equal(1, transport.AcquireCount);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api.v4/order.php", transport.Uri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("1", query["limit"]);
                Assert.Null(query["last_known_ts"]);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            }) return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(UpdatesTransport transport, long timestamp)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/api.v4/orders/changes.php", transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(2, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(timestamp.ToString(CultureInfo.InvariantCulture), query["last_known_ts"]);
        }

        private sealed class UpdatesTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManager Manager { get; }
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal TrackingStream ResponseStream;

            internal UpdatesTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManager("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-order-updates.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(ResponseStream)
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); client?.Dispose(); }
                base.Dispose(disposing);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            internal bool IsDisposed;
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
