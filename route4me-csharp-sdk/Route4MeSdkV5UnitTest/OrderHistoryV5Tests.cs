using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OrderHistoryV5Tests
    {
        private const string HistoryPath = "/modules/api/v5.0/orders/history";
        private const string OrderUuid = "B97C3EEE6997A58B70C06E60EA0E5CF9";
        private const string TrackingNumber = "TRACK /?#+%&=日本語";
        private const string FullHistory = "{\"order_barcode\":\"TRACK123456\",\"results\":[{" +
            "\"created_timestamp\":4102444800,\"order_id\":\"3B32CF726DC2FAD2000000000031C5F8\"," +
            "\"event_type\":1,\"member_id\":9007199254740993,\"root_member_id\":1189067," +
            "\"order_diffs\":[{\"field\":\"custom_data\",\"new_value\":{\"delivered\":false,\"count\":0}}," +
            "{\"field\":\"email\",\"new_value\":null}],\"order_model\":{\"order_uuid\":\"" + OrderUuid + "\"," +
            "\"weight\":0.1234567890123456789012345678,\"address_geo\":{\"lat\":0,\"lng\":null}," +
            "\"custom_data\":{\"scheduled\":\"2026-12-03T10:15:30+02:00\",\"time_windows\":[{\"start\":\"0\",\"end\":\"3600\"}]}}," +
            "\"initiator_member_id\":0,\"related_data\":[{\"route_id\":\"route-123\",\"extra\":[]}]},null]," +
            "\"future_field\":{\"value\":\"unchanged\"}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void SendsExactQueryKeysAndPreservesTheCompleteHistory(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var options = new OrderHistoryOptions
                {
                    OrderId = 9007199254740993L, OrderUuid = OrderUuid, TrackingNumber = TrackingNumber
                };
                using (var transport = new HistoryTransport(FullHistory))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var history = manager.GetOrderHistory(options, out var error);
                    Assert.Null(error);
                    Assert.Equal("TRACK123456", (string)history["order_barcode"]);
                    var rows = Assert.IsType<JArray>(history["results"]);
                    Assert.Equal(2, rows.Count);
                    Assert.Equal(JTokenType.Null, rows[1].Type);
                    var row = rows[0];
                    Assert.Equal(4102444800L, row["created_timestamp"].Value<long>());
                    Assert.Equal(JTokenType.String, row["order_id"].Type);
                    Assert.Equal("3B32CF726DC2FAD2000000000031C5F8", (string)row["order_id"]);
                    Assert.Equal(9007199254740993L, row["member_id"].Value<long>());
                    Assert.Equal(1, row["event_type"].Value<int>());
                    Assert.Equal(1189067L, row["root_member_id"].Value<long>());
                    Assert.Equal(0L, row["initiator_member_id"].Value<long>());
                    Assert.False(row["order_diffs"][0]["new_value"]["delivered"].Value<bool>());
                    Assert.Equal(0, row["order_diffs"][0]["new_value"]["count"].Value<int>());
                    Assert.Equal(JTokenType.Null, row["order_diffs"][1]["new_value"].Type);
                    var model = row["order_model"];
                    Assert.Equal(OrderUuid, (string)model["order_uuid"]);
                    Assert.Equal(0.1234567890123456789012345678m, model["weight"].Value<decimal>());
                    Assert.Equal(0, model["address_geo"]["lat"].Value<int>());
                    Assert.Equal(JTokenType.Null, model["address_geo"]["lng"].Type);
                    Assert.Equal(JTokenType.String, model["custom_data"]["scheduled"].Type);
                    Assert.Equal("2026-12-03T10:15:30+02:00", (string)model["custom_data"]["scheduled"]);
                    Assert.Equal("0", (string)model["custom_data"]["time_windows"][0]["start"]);
                    Assert.Equal("route-123", (string)row["related_data"][0]["route_id"]);
                    Assert.Empty(Assert.IsType<JArray>(row["related_data"][0]["extra"]));
                    Assert.Equal("unchanged", (string)history["future_field"]["value"]);
                    Assert.Null(history["data"]);
                    AssertRequest(transport);
                    var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                    Assert.Equal(4, query.Count);
                    Assert.Equal("9007199254740993", query["order_id"]);
                    Assert.Equal(OrderUuid, query["order_uuid"]);
                    Assert.Equal(TrackingNumber, query["tracking_number"]);
                    Assert.Null(query["tracking_number "]);
                    Assert.Equal(9007199254740993L, options.OrderId);
                    Assert.Equal(OrderUuid, options.OrderUuid);
                    Assert.Equal(TrackingNumber, options.TrackingNumber);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("order_id")]
        [InlineData("order_uuid")]
        [InlineData("tracking_number")]
        public void EachDocumentedIdentifierCanBeSentIndependently(string key)
        {
            var options = new OrderHistoryOptions();
            var expected = key == "order_id" ? "42" : key == "order_uuid" ? OrderUuid : TrackingNumber;
            if (key == "order_id") options.OrderId = 42;
            else if (key == "order_uuid") options.OrderUuid = OrderUuid;
            else options.TrackingNumber = TrackingNumber;
            using (var transport = new HistoryTransport("{\"order_barcode\":\"TRACK123456\",\"results\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var history = manager.GetOrderHistory(options, out var error);
                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(history["results"]));
                AssertRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal(expected, query[key]);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NullOptionsAndUnsetIdentifiersAreOmitted(bool nullOptions)
        {
            using (var transport = new HistoryTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetOrderHistory(nullOptions ? null : new OrderHistoryOptions(), out var error));
                Assert.Null(error);
                AssertRequest(transport);
                Assert.Equal(1, HttpUtility.ParseQueryString(transport.Uri.Query).Count);
            }
        }

        [Fact]
        public void ExplicitZeroAndEmptyStringsRemainSuppliedForApiValidation()
        {
            using (var transport = new HistoryTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetOrderHistory(new OrderHistoryOptions
                {
                    OrderId = 0, OrderUuid = "", TrackingNumber = ""
                }, out var error));
                Assert.Null(error);
                AssertRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(4, query.Count);
                Assert.Equal("0", query["order_id"]);
                Assert.Equal(string.Empty, query["order_uuid"]);
                Assert.Equal(string.Empty, query["tracking_number"]);
            }
        }

        [Fact]
        public void PreservesPreviouslyPublishedCursorAndNumericRowIdsWithoutCoercion()
        {
            const string payload = "{\"next_page_cursor\":\"opaque cursor\",\"results\":[{\"order_id\":9007199254740993}]}";
            using (var transport = new HistoryTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var history = manager.GetOrderHistory(new OrderHistoryOptions { OrderId = 42 }, out var error);
                Assert.Null(error);
                Assert.Equal("opaque cursor", (string)history["next_page_cursor"]);
                Assert.Equal(JTokenType.Integer, history["results"][0]["order_id"].Type);
                Assert.Equal(9007199254740993L, history["results"][0]["order_id"].Value<long>());
                Assert.Null(history["order_barcode"]);
                AssertRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Null(query["next_page_cursor"]);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        public void PreservesEmptyObjectAndNullResponseSemantics(string payload)
        {
            using (var transport = new HistoryTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var history = manager.GetOrderHistory(null, out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(Assert.IsType<JObject>(history));
                else Assert.Null(history);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("forbidden", 403)]
        [InlineData("not-found", 404)]
        [InlineData("server-error", 500)]
        [InlineData("transport", 200)]
        [InlineData("canceled", 200)]
        [InlineData("malformed", 200)]
        [InlineData("array", 200)]
        [InlineData("scalar", 200)]
        public void RequestAndParsingFailuresReturnTheExistingErrorShape(string failure, int status)
        {
            var payload = failure == "malformed" ? "{" : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{}";
            using (var transport = new HistoryTransport(payload, failure, (HttpStatusCode)status))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetOrderHistory(new OrderHistoryOptions { OrderId = 42 }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (status != 200) Assert.Contains(status.ToString(CultureInfo.InvariantCulture), message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        private static void AssertRequest(HistoryTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(HistoryPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Null(transport.Body);
        }

        private sealed class HistoryTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly HttpStatusCode status;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;

            internal HistoryTransport(string payload, string failure = null, HttpStatusCode status = HttpStatusCode.OK)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-order-history.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(status)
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
