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
    public class LocationTerritoryCountsTests
    {
        private const string FixtureKey = "synthetic +&?=/ key 日本語";
        private const string TerritoriesPath = "/modules/api/v5.0/address-book/locations/territories";

        [Fact]
        public void KeepsTheCompleteTerritoryCollectionAndCounts()
        {
            const string request = "{\"filters\":{\"search_query\":\"\"},\"territories_page\":1,\"territories_per_page\":10}";
            const string json = "{\"items\":[{\"territory_id\":\"synthetic-territory\",\"territory_name\":\"Café 北\"," +
                "\"member_id\":9007199254740993,\"locations_count\":125,\"territory\":" +
                "{\"type\":\"poly\",\"data\":[\"20,10\",\"21,11\",\"22,12\"]},\"extra\":{\"date\":\"2030-01-01T00:00:00Z\"," +
                "\"precise\":0.1234567890123456789012345678}}]," +
                "\"current_page_index\":0,\"total_items_count\":2147483650,\"current_sorting\":[[\"locations_count\",\"desc\"]]," +
                "\"subtotals\":[{\"label\":\"Total\",\"field\":\"locations_count\"}],\"other\":[null,{},[]]}";
            using (var transport = new TerritoryCountsTransport(json))
            {
                var result = transport.Manager.GetLocationsTerritories(JObject.Parse(request), out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(json), result));
                Assert.Equal(2147483650L, (long)result["total_items_count"]);
                var territory = Assert.Single(Assert.IsType<JArray>(result["items"]));
                Assert.Equal(9007199254740993L, (long)territory["member_id"]);
                Assert.Equal(125, (int)territory["locations_count"]);
                Assert.Equal(JTokenType.String, territory["extra"]["date"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)territory["extra"]["precise"]);
                AssertCountsRequest(transport, request);
            }
        }

        [Fact]
        public void SendsSuppliedSharedAndTerritoryQueryFieldsWithoutChangingThem()
        {
            var request = (JObject)ParseJson("{\"filters\":{\"search_query\":\"Café +%北\",\"nested\":{\"flag\":false," +
                "\"position\":0,\"optional\":null}},\"page\":3,\"per_page\":25,\"order_by\":[[\"address_alias\",\"asc\"]]," +
                "\"territories_page\":2,\"territories_per_page\":10,\"territories_search_query\":\"Depot + north\"," +
                "\"territories_order_by\":[[\"locations_count\",\"desc\"]],\"selected_fields\":[\"address_id\"]}");
            var original = request.DeepClone();
            using (var transport = new TerritoryCountsTransport("{\"items\":[]}"))
            {
                var result = transport.Manager.GetLocationsTerritories(request, out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["items"]));
                AssertCountsRequest(transport, original.ToString(Formatting.None));
                Assert.True(JToken.DeepEquals(original, request));
                Assert.Null(request.Parent);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NullOrEmptyRequestUsesServerDefaults(bool useNull)
        {
            using (var transport = new TerritoryCountsTransport("{\"items\":[]}"))
            {
                var result = transport.Manager.GetLocationsTerritories(useNull ? null : new JObject(), out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["items"]));
                AssertCountsRequest(transport);
            }
        }

        [Theory]
        [InlineData("{}", false)]
        [InlineData("{\"items\":[]}", false)]
        [InlineData("null", true)]
        [InlineData("", true)]
        [InlineData(" \t\r\n", true)]
        public void EmptyCollectionsAndAbsentResponsesRemainDistinct(string json, bool isAbsent)
        {
            using (var transport = new TerritoryCountsTransport(json))
            {
                var result = transport.Manager.GetLocationsTerritories(null, out var error);

                Assert.Null(error);
                if (isAbsent) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(json), result));
                AssertCountsRequest(transport);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("true")]
        [InlineData("{}[]")]
        public void MalformedOrNonObjectRepliesHaveAFixedError(string json)
        {
            using (var transport = new TerritoryCountsTransport(json))
            {
                Assert.Null(transport.Manager.GetLocationsTerritories(null, out var error));
                AssertError(error, "Location territory counts response was not a JSON object.");
                AssertCountsRequest(transport);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Accepted)]
        [InlineData(HttpStatusCode.NotAcceptable)]
        [InlineData(HttpStatusCode.ServiceUnavailable)]
        public void UnexpectedStatusesDoNotRevealProviderBodyOrCredentials(HttpStatusCode status)
        {
            using (var transport = new TerritoryCountsTransport(FixtureKey, status))
            {
                Assert.Null(transport.Manager.GetLocationsTerritories(null, out var error));
                Assert.Equal((int)status, error.Code);
                var code = ((int)status).ToString(CultureInfo.InvariantCulture);
                AssertError(error, "Location territory counts request failed (HTTP " + code + ").");
                AssertCountsRequest(transport);
            }
        }

        [Theory]
        [InlineData("send", "failed.")]
        [InlineData("body", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void TransportFailuresDoNotRevealRequestDetails(string failure, string message)
        {
            using (var transport = new TerritoryCountsTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.GetLocationsTerritories(null, out var error));
                AssertError(error, "Location territory counts request " + message);
                AssertCountsRequest(transport);
            }
        }

        [Fact]
        public void MissingManagerKeyIsNotSent()
        {
            using (var transport = new TerritoryCountsTransport("{}", key: null))
            {
                Assert.NotNull(transport.Manager.GetLocationsTerritories(null, out var error));
                Assert.Null(error);
                AssertCountsRequest(transport, key: null);
            }
        }

        [Fact]
        public void ExistingLocationListKeepsItsEndpointAndTypedResult()
        {
            const string json = "{\"items\":[{\"address_id\":1}],\"total_items_count\":2147483650}";
            using (var transport = new TerritoryCountsTransport(json, stream: true, key: "list-fixture-key"))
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

        private static void AssertCountsRequest(TerritoryCountsTransport transport, string body = "{}",
            string key = FixtureKey)
        {
            AssertRequest(transport, TerritoriesPath, body, key);
        }

        private static void AssertRequest(TerritoryCountsTransport transport, string path, string body, string key)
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

        private sealed class TerritoryCountsTransport : HttpMessageHandler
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

            internal TerritoryCountsTransport(string json, HttpStatusCode status = HttpStatusCode.OK,
                string failure = null, bool stream = false, string key = FixtureKey)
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
                return new HttpClientHolder(client, "offline-location-territory-counts.invalid");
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
