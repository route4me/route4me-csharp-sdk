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
    public class CustomerListTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void UnsetPageControlsSendAnEmptyJsonObject(bool emptyObject)
        {
            using (var transport = new CustomerTransport("{\"items\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.ListCustomers(emptyObject ? new CustomerListParameters() : null, out var error);
                Assert.Null(error);
                Assert.Empty(result.Items);
                AssertRequest(transport);
                Assert.Equal("{}", transport.Body);
            }
        }

        [Theory]
        [InlineData("en-US", 1L, 1)]
        [InlineData("fr-FR", 9007199254740993L, 500)]
        [InlineData("de-DE", long.MaxValue, 50)]
        public void PageControlsUseJsonNumbersAndLeaveTheCallerUnchanged(string cultureName, long page, int perPage)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var parameters = new CustomerListParameters { Page = page, PerPage = perPage };
                using (var transport = new CustomerTransport("{\"items\":[]}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.NotNull(manager.ListCustomers(parameters, out var error));
                    Assert.Null(error);
                    AssertRequest(transport);
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.Equal(2, body.Count);
                    Assert.Equal(JTokenType.Integer, body["page"].Type);
                    Assert.Equal(page, (long)body["page"]);
                    Assert.Equal(JTokenType.Integer, body["per_page"].Type);
                    Assert.Equal(perPage, (int)body["per_page"]);
                    Assert.Equal(page, parameters.Page);
                    Assert.Equal(perPage, parameters.PerPage);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void EachPageControlCanBeSpecifiedIndependently(bool pageOnly)
        {
            var parameters = pageOnly
                ? new CustomerListParameters { Page = 3 }
                : new CustomerListParameters { PerPage = 20 };
            using (var transport = new CustomerTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.ListCustomers(parameters, out var error));
                Assert.Null(error);
                AssertRequest(transport);
                var body = (JObject)ParseJson(transport.Body);
                Assert.Single(body.Properties());
                Assert.Equal(pageOnly ? 3L : 20L, (long)body[pageOnly ? "page" : "per_page"]);
            }
        }

        [Theory]
        [InlineData("zero-page")]
        [InlineData("negative-page")]
        [InlineData("zero-size")]
        [InlineData("negative-size")]
        [InlineData("oversized")]
        public void InvalidPageControlsReturnAnErrorBeforeTransport(string invalid)
        {
            var parameters = new CustomerListParameters();
            if (invalid == "zero-page") parameters.Page = 0;
            if (invalid == "negative-page") parameters.Page = -1;
            if (invalid == "zero-size") parameters.PerPage = 0;
            if (invalid == "negative-size") parameters.PerPage = -1;
            if (invalid == "oversized") parameters.PerPage = 501;
            using (var transport = new CustomerTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.ListCustomers(parameters, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("Page", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void PreservesCompleteCustomerRowsWithoutCoercingStatus()
        {
            const string payload = @"{""items"":[{
                ""root_member_id"":9007199254740993,""customer_id"":""00000000000000000000000000000001"",
                ""name"":""Café customers"",""external_id"":null,""status"":0,
                ""contacts"":[{""type"":""billing"",""first_name"":""Example"",""last_name"":""Contact"",
                    ""phone"":"""",""email"":""fixture@example.invalid"",
                    ""custom_data"":{""enabled"":false,""optional"":null}}],
                ""accountable_person_id"":9007199254740993,
                ""addresses"":[{""type"":""shipping"",""address"":""Fixture address""}],
                ""currency"":""USD"",""tax_id"":null,
                ""contracts"":[{""start_date"":""07-24-2024"",""expiration"":""08-24-2024""}],
                ""creation_date"":""07-24-2024"",""created_timestamp"":1704067200,""created_day_id"":5448,
                ""created_by_member_id"":123,""updated_timestamp"":1704067201,""facility_ids"":[],
                ""future_field"":{""decimal"":0.1234567890123456789012345678,
                    ""values"":[null,false,0,[],{},""2026-12-03T10:15:30+02:00""]}
            },{""status"":1},null]}";
            using (var transport = new CustomerTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.ListCustomers(null, out var error);
                Assert.Null(error);
                Assert.Equal(3, response.Items.Length);
                var expected = ParseJson(payload);
                Assert.True(JToken.DeepEquals(expected["items"][0], response.Items[0]));
                Assert.Equal(9007199254740993L, (long)response.Items[0]["root_member_id"]);
                Assert.Equal(JTokenType.Integer, response.Items[0]["status"].Type);
                Assert.Equal(0, (int)response.Items[0]["status"]);
                Assert.Equal(JTokenType.Integer, response.Items[1]["status"].Type);
                Assert.Equal(1, (int)response.Items[1]["status"]);
                Assert.Null(response.Items[2]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)response.Items[0]["future_field"]["decimal"]);
                Assert.Equal(JTokenType.String, response.Items[0]["future_field"]["values"][5].Type);
                Assert.Equal("2026-12-03T10:15:30+02:00", (string)response.Items[0]["future_field"]["values"][5]);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"items\":[]}")]
        [InlineData("{\"items\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        public void PreservesEmptyMissingAndNullItems(string payload)
        {
            using (var transport = new CustomerTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.ListCustomers(null, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(response);
                else if (payload.Contains("[]")) Assert.Empty(response.Items);
                else
                {
                    Assert.NotNull(response);
                    Assert.Null(response.Items);
                }
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("validation")]
        [InlineData("server")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        [InlineData("scalar-item")]
        public void FailuresUseTheExistingErrorResponse(string failure)
        {
            var payload = failure == "validation"
                ? "{\"status\":false,\"code\":406,\"messages\":{\"page\":[\"Fixture rejected\"]}}"
                : failure == "server"
                    ? "{\"status\":false,\"code\":500,\"messages\":[\"Fixture server failed\"]}"
                    : failure == "array" ? "[]" : failure == "scalar" ? "42"
                        : failure == "scalar-item" ? "{\"items\":[42]}" : "{";
            using (var transport = new CustomerTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.ListCustomers(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["page"]));
                }
                else if (failure == "server")
                    Assert.Contains("Fixture server failed", Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                AssertRequest(transport);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(CustomerTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/customers/list", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.NotNull(transport.Body);
        }

        private sealed class CustomerTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal CustomerTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-customers-list.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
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
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "validation" ? HttpStatusCode.NotAcceptable :
                    failure == "server" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                response = new HttpResponseMessage(status)
                {
                    Content = failure == "server" ? (HttpContent)new StringContent(payload) :
                        new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
