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
    public class ArchivedOrdersTests
    {
        private const string ArchivePath = "/modules/api/v5.0/orders/archive";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SendsBodyControlsAndRetainsEveryOrderValue(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string cursor = "next /?#+%&=\"日本語";
                var days = new[] { "2026-01-01", "2026-01-02", "2026-01-01" };
                var options = new ArchivedOrdersOptions { Cursor = cursor, PerPage = 10, DayAdded = days };
                const string payload = "{\"items\":[{\"order_id\":9007199254740993,\"created_timestamp\":4102444800," +
                    "\"updated_timestamp\":4102444801,\"order_status_id\":0,\"day_added_YYMMDD\":\"2026-01-01\"," +
                    "\"day_scheduled_for_YYMMDD\":\"2026-01-02\",\"address_alias\":\"Café 東\"," +
                    "\"address_1\":\"Fixture address\",\"address_2\":null,\"member_id\":0," +
                    "\"EXT_FIELD_first_name\":\"Fixture\",\"EXT_FIELD_last_name\":\"Name\"," +
                    "\"EXT_FIELD_email\":\"fixture@example.invalid\",\"EXT_FIELD_phone\":\"fixture\"," +
                    "\"curbside_lat\":0,\"curbside_lng\":-74.12345678901234567890123456," +
                    "\"cached_lat\":40.5,\"cached_lng\":0,\"is_validated\":false,\"is_pending\":true," +
                    "\"is_accepted\":false,\"is_started\":false,\"is_completed\":0," +
                    "\"service_time\":0,\"last_visited_timestamp\":null,\"last_status\":\"future-status\"," +
                    "\"EXT_FIELD_custom_data\":{\"at\":\"2026-12-04T10:15:30+02:00\",\"values\":[false,0,null]}," +
                    "\"future_field\":{\"amount\":0.1234567890123456789012345678,\"nested\":[{},[]]}}]," +
                    "\"next_page_cursor\":\"next /?#+%&=日本語\"}";
                using (var transport = new ArchiveTransport(payload))
                {
                    var page = transport.Manager.GetArchivedOrders(options, out var error);
                    Assert.Null(error);
                    Assert.Equal("next /?#+%&=日本語", page.NextPageCursor);
                    var order = Assert.Single(page.Items);
                    Assert.True(JToken.DeepEquals(ParseJson(payload)["items"][0], order));
                    Assert.Equal(9007199254740993L, order["order_id"].Value<long>());
                    Assert.Equal(4102444800L, order["created_timestamp"].Value<long>());
                    Assert.Equal(-74.12345678901234567890123456m, order["curbside_lng"].Value<decimal>());
                    Assert.Equal(0.1234567890123456789012345678m, order["future_field"]["amount"].Value<decimal>());
                    Assert.Equal(JTokenType.String, order["EXT_FIELD_custom_data"]["at"].Type);
                    Assert.False(order["is_validated"].Value<bool>());
                    Assert.Equal(JTokenType.Integer, order["is_completed"].Type);
                    Assert.Equal(JTokenType.Null, order["address_2"].Type);
                    AssertRequest(transport);
                    var body = Assert.IsType<JObject>(ParseJson(transport.Body));
                    Assert.Equal(3, body.Count);
                    Assert.Equal(cursor, body["cursor"].Value<string>());
                    Assert.Equal(10L, body["per_page"].Value<long>());
                    Assert.Single(Assert.IsType<JObject>(body["filters"]).Properties());
                    Assert.Equal(days, body["filters"]["day_added"].ToObject<string[]>());
                    Assert.Equal(cursor, options.Cursor);
                    Assert.Equal(10L, options.PerPage);
                    Assert.Same(days, options.DayAdded);
                    Assert.Equal(new[] { "2026-01-01", "2026-01-02", "2026-01-01" }, days);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("cursor")]
        [InlineData("per_page")]
        [InlineData("filters")]
        public void EachBodyControlCanBeSuppliedIndependently(string field)
        {
            var options = new ArchivedOrdersOptions();
            if (field == "cursor") options.Cursor = "cursor";
            else if (field == "per_page") options.PerPage = 12;
            else options.DayAdded = new[] { "2026-01-01" };
            using (var transport = new ArchiveTransport("{\"items\":[]}"))
            {
                Assert.NotNull(transport.Manager.GetArchivedOrders(options, out var error));
                Assert.Null(error);
                var body = JObject.Parse(transport.Body);
                Assert.Single(body.Properties());
                Assert.NotNull(body[field]);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NullAndEmptyOptionsSendAnEmptyBodyObject(bool nullOptions)
        {
            using (var transport = new ArchiveTransport("{}"))
            {
                var page = transport.Manager.GetArchivedOrders(nullOptions ? null : new ArchivedOrdersOptions(), out var error);
                Assert.NotNull(page);
                Assert.Null(error);
                Assert.Equal("{}", transport.Body);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExplicitEmptyAndZeroControlsRemainPresent()
        {
            using (var transport = new ArchiveTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetArchivedOrders(new ArchivedOrdersOptions
                {
                    Cursor = "", PerPage = 0, DayAdded = Array.Empty<string>()
                }, out var error));
                Assert.Null(error);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(3, body.Count);
                Assert.Equal(string.Empty, body["cursor"].Value<string>());
                Assert.Equal(JTokenType.Integer, body["per_page"].Type);
                Assert.Equal(0L, body["per_page"].Value<long>());
                Assert.Empty(Assert.IsType<JArray>(body["filters"]["day_added"]));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(-1L)]
        [InlineData(long.MaxValue)]
        public void PageSizeHasNoInventedLocalBounds(long perPage)
        {
            using (var transport = new ArchiveTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetArchivedOrders(new ArchivedOrdersOptions { PerPage = perPage }, out var error));
                Assert.Null(error);
                Assert.Equal(perPage, JObject.Parse(transport.Body)["per_page"].Value<long>());
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"items\":[]}")]
        [InlineData("{\"items\":null}")]
        [InlineData("{\"items\":[null],\"next_page_cursor\":null}")]
        [InlineData("{\"items\":[],\"next_page_cursor\":\"\"}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptyMissingAndNullValuesKeepTheirMeaning(string payload)
        {
            using (var transport = new ArchiveTransport(payload))
            {
                var page = transport.Manager.GetArchivedOrders(null, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(page);
                else
                {
                    Assert.NotNull(page);
                    if (payload.Contains("[null]")) Assert.Null(Assert.Single(page.Items));
                    else if (payload.Contains("[]")) Assert.Empty(page.Items);
                    else Assert.Null(page.Items);
                    if (payload.Contains("\"next_page_cursor\":\"\"")) Assert.Equal(string.Empty, page.NextPageCursor);
                    else Assert.Null(page.NextPageCursor);
                }
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("42")]
        [InlineData("{\"items\":{}}")]
        [InlineData("{\"items\":[42]}")]
        [InlineData("{\"next_page_cursor\":{}}")]
        public void MalformedOrIncompatibleJsonReturnsTheExistingErrorShape(string payload)
        {
            using (var transport = new ArchiveTransport(payload))
            {
                Assert.Null(transport.Manager.GetArchivedOrders(null, out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(406, true)]
        [InlineData(406, false)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresRetainStructuredAndRawErrorConventions(int status, bool streamContent)
        {
            var payload = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"per_page\":[\"Fixture rejected\"]}}"
                : "{\"error\":\"Fixture failure\"}";
            using (var transport = new ArchiveTransport(payload, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.GetArchivedOrders(null, out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["per_page"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new ArchiveTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.GetArchivedOrders(null, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExistingHistoryRemainsABodylessGet()
        {
            using (var transport = new ArchiveTransport("{\"order_barcode\":\"fixture\",\"results\":[]}"))
            {
                var history = transport.Manager.GetOrderHistory(new OrderHistoryOptions { OrderId = 42 }, out var error);
                Assert.Null(error);
                Assert.Equal("fixture", history["order_barcode"].Value<string>());
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/orders/history", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("42", query["order_id"]);
                Assert.Null(transport.Body);
                Assert.Equal(1, transport.RequestCount);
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

        private static void AssertRequest(ArchiveTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(ArchivePath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
        }

        private sealed class ArchiveTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly int status;
            private readonly bool streamContent;
            private HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal ArchiveTransport(string payload, string failure = null, int status = 200, bool streamContent = true)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                this.streamContent = streamContent;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-archived-orders.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage((HttpStatusCode)status);
                if (streamContent) response.Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)));
                else response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); client?.Dispose(); }
                base.Dispose(disposing);
            }
        }
    }
}
