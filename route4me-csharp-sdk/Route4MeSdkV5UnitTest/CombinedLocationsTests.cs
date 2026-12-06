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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class CombinedLocationsTests
    {
        private const string FixtureKey = "synthetic +&?=/ key 日本語";
        private const string CombinedPath = "/modules/api/v5.0/address-book/locations/list/combined";

        [Fact]
        public void ReturnsTheCompleteLocationDataAndColumnConfiguration()
        {
            const string request = "{\"filters\":{\"search_query\":\"\"},\"page\":1,\"per_page\":10}";
            const string json = "{\"data\":{\"items\":[{\"address_id\":9007199254740993,\"address_alias\":\"Café 北\"," +
                "\"extra\":{\"at\":\"2030-01-01T00:00:00Z\",\"precision\":0.1234567890123456789012345678}}]," +
                "\"current_page_index\":0,\"total_items_count\":2147483650,\"groups_subtotals\":{\"fixture\":1}}," +
                "\"config\":{\"columns\":[{\"field_name\":\"address_alias\",\"allowed\":false," +
                "\"formatting\":{\"optional\":null}}],\"columns_configurator_key\":\"fixture\",\"extra\":[{},[]]}," +
                "\"future\":{\"version\":2}}";
            using (var transport = new CombinedTransport(json))
            {
                var result = transport.Manager.GetLocationsCombined(JObject.Parse(request), out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(json), result));
                Assert.Equal(2147483650L, (long)result["data"]["total_items_count"]);
                var location = Assert.Single(Assert.IsType<JArray>(result["data"]["items"]));
                Assert.Equal(9007199254740993L, (long)location["address_id"]);
                Assert.Equal(JTokenType.String, location["extra"]["at"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)location["extra"]["precision"]);
                var column = Assert.Single(Assert.IsType<JArray>(result["config"]["columns"]));
                Assert.False((bool)column["allowed"]);
                Assert.Equal(JTokenType.Null, column["formatting"]["optional"].Type);
                AssertCombinedRequest(transport, request);
            }
        }

        [Fact]
        public void SendsSuppliedQueryFieldsWithoutChangingTheRequestObject()
        {
            var request = (JObject)ParseJson("{\"filters\":{\"search_query\":\"Café +%北\",\"nested\":{\"flag\":false," +
                "\"position\":0,\"optional\":null}},\"selected_areas\":{\"fixture\":[]},\"page\":2,\"per_page\":20," +
                "\"order_by\":[[\"address_alias\",\"asc\"],[\"address_id\",\"desc\"]],\"group_by\":\"customer_id\"," +
                "\"selected_fields\":[\"address_id\",\"customer_id\"]}");
            var original = request.DeepClone();
            using (var transport = new CombinedTransport("{\"data\":{\"items\":[]},\"config\":{\"columns\":[]}}"))
            {
                var result = transport.Manager.GetLocationsCombined(request, out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["data"]["items"]));
                AssertCombinedRequest(transport, original.ToString(Formatting.None));
                Assert.True(JToken.DeepEquals(original, request));
                Assert.Null(request.Parent);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NullAndEmptyOptionsSendTheServerDefaultRequest(bool useNull)
        {
            using (var transport = new CombinedTransport("{}"))
            {
                var result = transport.Manager.GetLocationsCombined(useNull ? null : new JObject(), out var error);

                Assert.Null(error);
                Assert.Empty(result.Properties());
                AssertCombinedRequest(transport);
            }
        }

        [Theory]
        [InlineData("{}", false)]
        [InlineData("{\"data\":null,\"config\":null}", false)]
        [InlineData("{\"future_field\":{\"data\":[null,false]}}", false)]
        [InlineData("null", true)]
        [InlineData("", true)]
        [InlineData(" \r\n", true)]
        public void RetainsEmptyObjectsAndDistinguishesAbsentReplies(string json, bool absent)
        {
            using (var transport = new CombinedTransport(json))
            {
                var result = transport.Manager.GetLocationsCombined(null, out var error);

                Assert.Null(error);
                if (absent) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(json), result));
                AssertCombinedRequest(transport);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("true")]
        [InlineData("{}[]")]
        public void MalformedOrNonObjectResponsesAreRejected(string body)
        {
            using (var transport = new CombinedTransport(body))
            {
                Assert.Null(transport.Manager.GetLocationsCombined(null, out var error));
                AssertError(error, "Combined locations request failed.");
                AssertCombinedRequest(transport);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Accepted)]
        [InlineData(HttpStatusCode.NotAcceptable)]
        [InlineData(HttpStatusCode.ServiceUnavailable)]
        public void UnexpectedStatusesReturnOnlyAFixedDescriptionAndTheStatus(HttpStatusCode status)
        {
            using (var transport = new CombinedTransport(FixtureKey, status))
            {
                Assert.Null(transport.Manager.GetLocationsCombined(null, out var error));
                Assert.Equal((int)status, error.Code);
                var code = ((int)status).ToString(CultureInfo.InvariantCulture);
                AssertError(error, "Combined locations request failed (HTTP " + code + ").");
                AssertCombinedRequest(transport);
            }
        }

        [Theory]
        [InlineData("send")]
        [InlineData("body")]
        [InlineData("timeout")]
        public void TransportFailuresDoNotExposeRequestDetails(string failure)
        {
            using (var transport = new CombinedTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.GetLocationsCombined(null, out var error));
                AssertError(error, "Combined locations request failed.");
                AssertCombinedRequest(transport);
            }
        }

        [Fact]
        public void OmitsTheApiKeyWhenTheManagerHasNone()
        {
            using (var transport = new CombinedTransport("{}", key: null))
            {
                Assert.NotNull(transport.Manager.GetLocationsCombined(null, out var error));
                Assert.Null(error);
                AssertCombinedRequest(transport, key: null);
            }
        }

        [Fact]
        public void ExistingLocationListKeepsItsEndpointAndTypedResponse()
        {
            const string json = "{\"items\":[{\"address_id\":1}],\"total_items_count\":2147483650}";
            using (var transport = new CombinedTransport(json, stream: true, key: "list-fixture-key"))
            {
                var result = transport.Manager.ListAddressBookLocations(
                    new AddressBookLocationListRequest { Page = 2 }, out var error);

                Assert.Null(error);
                Assert.Equal(2147483650L, result.TotalItemsCount);
                Assert.Equal(1, (int)Assert.Single(result.Items)["address_id"]);
                AssertRequest(transport, "/modules/api/v5.0/address-book/locations/list", "{\"page\":2}",
                    "list-fixture-key");
            }
        }

        private static JToken ParseJson(string json)
        {
            return JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            });
        }

        private static void AssertError(ResultResponse error, string expected)
        {
            Assert.NotNull(error);
            Assert.False(error.Status);
            Assert.Equal(expected, Assert.Single(error.Messages["Error"]));
        }

        private static void AssertCombinedRequest(CombinedTransport transport, string body = "{}", string key = FixtureKey)
        {
            AssertRequest(transport, CombinedPath, body, key);
        }

        private static void AssertRequest(CombinedTransport transport, string path, string body, string key)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(path, transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            Assert.Equal("application/json", transport.ContentType);
            Assert.False(transport.HasAuthorization);
            Assert.True(transport.CanCancel);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.ClientTimeout);
            Assert.True(JToken.DeepEquals(ParseJson(body), ParseJson(transport.Payload)));
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            if (key == null) Assert.Empty(query.AllKeys);
            else
            {
                Assert.Equal("api_key", Assert.Single(query.AllKeys));
                Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class CombinedTransport : HttpMessageHandler
        {
            private readonly string json;
            private readonly HttpStatusCode status;
            private readonly string failure;
            private readonly bool stream;
            private readonly HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal TimeSpan ClientTimeout => client.Timeout;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri RequestUri;
            internal HttpMethod Method;
            internal string ContentType;
            internal string Payload;
            internal bool HasAuthorization;
            internal bool CanCancel;

            internal CombinedTransport(string json, HttpStatusCode status = HttpStatusCode.OK, string failure = null,
                bool stream = false, string key = FixtureKey)
            {
                this.json = json;
                this.status = status;
                this.failure = failure;
                this.stream = stream;
                client = new HttpClient(this, false)
                {
                    BaseAddress = new Uri("https://offline.invalid"),
                    Timeout = TimeSpan.FromMinutes(30)
                };
                Manager = new Route4MeManagerV5(key, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(client, "offline-combined-locations.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Payload = request.Content == null ? null :
                    await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                HasAuthorization = request.Headers.Authorization != null;
                CanCancel = cancellationToken.CanBeCanceled;
                var detail = request.RequestUri.ToString();
                if (failure == "send") throw new HttpRequestException(detail);
                if (failure == "timeout") throw new TaskCanceledException(detail);

                HttpContent content;
                if (failure == "body") content = new UnreadableContent(detail);
                else if (stream) content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json)));
                else content = new StringContent(json, Encoding.UTF8, "application/json");
                response = new HttpResponseMessage(status) { Content = content };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client.Dispose();
                }

                base.Dispose(disposing);
            }
        }

        private sealed class UnreadableContent : HttpContent
        {
            private readonly string detail;

            internal UnreadableContent(string detail)
            {
                this.detail = detail;
            }

            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                return Task.FromException(new IOException(detail));
            }

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
