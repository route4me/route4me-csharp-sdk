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
    public class LocationHeatmapTests
    {
        private const string FixtureKey = "synthetic +&?=/ key 日本語";
        private const string HeatmapPath = "/modules/api/v5.0/address-book/locations/heatmap";
        private const string ColumnsPath = "/modules/api/v5.0/address-book/locations/export/columns";

        [Fact]
        public void KeepsHeatmapPointsAndOrderedFieldLabels()
        {
            const string request = "{\"filters\":{\"search_query\":\"\"},\"zoom\":10}";
            const string json = "{\"data\":[[40.09999997,-80.10000005,125],[0,1.0000000000000001,0]]," +
                "\"fields\":[\"lat\",\"lng\",\"intensity\"],\"metadata\":{\"extra\":true}}";
            using (var transport = new HeatmapTransport(json))
            {
                var result = transport.Manager.GetLocationsHeatmap(JObject.Parse(request), out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(json), result));
                Assert.Equal("intensity", (string)result["fields"][2]);
                Assert.Equal(-80.10000005m, (decimal)result["data"][0][1]);
                Assert.Equal(125, (int)result["data"][0][2]);
                Assert.Equal(0, (int)result["data"][1][2]);
                AssertHeatmapRequest(transport, request);
            }
        }

        [Fact]
        public void RetainsEmptyAndNullableRowsAndCellsWithoutChangingTheirWidth()
        {
            const string json = "{\"data\":[[1.1234567890123456789,0],[],null,[null,184467440737095516160]]," +
                "\"fields\":[\"synthetic_first\",\"synthetic_second\"],\"future\":{\"at\":\"2030-01-01T00:00:00Z\"}}";
            using (var transport = new HeatmapTransport(json))
            {
                var result = transport.Manager.GetLocationsHeatmap(null, out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(json), result));
                Assert.Equal(1.1234567890123456789m, (decimal)result["data"][0][0]);
                Assert.Empty(Assert.IsType<JArray>(result["data"][1]));
                Assert.Equal(JTokenType.Null, result["data"][2].Type);
                Assert.Equal(JTokenType.Null, result["data"][3][0].Type);
                Assert.Equal("184467440737095516160", result["data"][3][1].ToString(Formatting.None));
                Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                AssertHeatmapRequest(transport);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(22)]
        public void SendsTopLevelZoomAndSuppliedLocationQueryFieldsUnchanged(int zoom)
        {
            var request = (JObject)ParseJson("{\"filters\":{\"search_query\":\"Café +%北\",\"nested\":{\"flag\":false," +
                "\"position\":0,\"optional\":null}},\"page\":2,\"per_page\":20,\"order_by\":[[\"address_alias\",\"desc\"]]," +
                "\"group_by\":\"customer_id\",\"selected_fields\":[\"address_id\"]}");
            request["zoom"] = zoom;
            var original = request.DeepClone();
            using (var transport = new HeatmapTransport("{\"data\":[],\"fields\":[]}"))
            {
                var result = transport.Manager.GetLocationsHeatmap(request, out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["data"]));
                AssertHeatmapRequest(transport, original.ToString(Formatting.None));
                Assert.Null(request.Parent);
                Assert.True(JToken.DeepEquals(original, request));
                Assert.Equal(zoom, (int)ParseJson(transport.Payload)["zoom"]);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnsetOptionsUseProviderDefaults(bool useNull)
        {
            using (var transport = new HeatmapTransport("{}"))
            {
                var result = transport.Manager.GetLocationsHeatmap(useNull ? null : new JObject(), out var error);

                Assert.Null(error);
                Assert.Empty(result.Properties());
                AssertHeatmapRequest(transport);
            }
        }

        [Theory]
        [InlineData("{}", false)]
        [InlineData("{\"data\":[],\"fields\":[]}", false)]
        [InlineData("{\"data\":null,\"fields\":null}", false)]
        [InlineData("null", true)]
        [InlineData("", true)]
        [InlineData(" \t\r\n", true)]
        public void EmptyHeatmapFieldsAndAbsentResponsesRemainDistinct(string json, bool isAbsent)
        {
            using (var transport = new HeatmapTransport(json))
            {
                var result = transport.Manager.GetLocationsHeatmap(null, out var error);

                Assert.Null(error);
                if (isAbsent) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(json), result));
                AssertHeatmapRequest(transport);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("true")]
        [InlineData("{}[]")]
        public void MalformedOrNonObjectRepliesHaveAFixedError(string json)
        {
            using (var transport = new HeatmapTransport(json))
            {
                Assert.Null(transport.Manager.GetLocationsHeatmap(null, out var error));
                AssertError(error, "Location heatmap response was not a JSON object.");
                AssertHeatmapRequest(transport);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Accepted)]
        [InlineData(HttpStatusCode.NotAcceptable)]
        [InlineData(HttpStatusCode.ServiceUnavailable)]
        public void UnexpectedStatusesDoNotExposeTheResponseBodyOrKey(HttpStatusCode status)
        {
            using (var transport = new HeatmapTransport(FixtureKey, status))
            {
                Assert.Null(transport.Manager.GetLocationsHeatmap(null, out var error));
                Assert.Equal((int)status, error.Code);
                var code = ((int)status).ToString(CultureInfo.InvariantCulture);
                AssertError(error, "Location heatmap request failed (HTTP " + code + ").");
                AssertHeatmapRequest(transport);
            }
        }

        [Theory]
        [InlineData("send", "failed.")]
        [InlineData("body", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void TransportFailuresDoNotEchoRequestDetails(string failure, string message)
        {
            using (var transport = new HeatmapTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.GetLocationsHeatmap(null, out var error));
                AssertError(error, "Location heatmap request " + message);
                AssertHeatmapRequest(transport);
            }
        }

        [Fact]
        public void MissingManagerKeyDoesNotAddAnApiKeyParameter()
        {
            using (var transport = new HeatmapTransport("{}", key: null))
            {
                Assert.NotNull(transport.Manager.GetLocationsHeatmap(null, out var error));
                Assert.Null(error);
                AssertHeatmapRequest(transport, key: null);
            }
        }

        [Fact]
        public void ExistingExportColumnsRetainsItsArrayResponseAndDefaultRequest()
        {
            using (var transport = new HeatmapTransport("[{\"field_name\":\"fixture\"}]"))
            {
                var result = transport.Manager.GetLocationsExportColumns(null, out var error);

                Assert.Null(error);
                Assert.Equal("fixture", (string)Assert.Single(Assert.IsType<JArray>(result))["field_name"]);
                AssertRequest(transport, ColumnsPath, "{\"filters\":{}}", FixtureKey);
            }
        }

        [Fact]
        public void ExistingExportColumnsRetainsItsOwnErrorMessageAndStatus()
        {
            using (var transport = new HeatmapTransport(FixtureKey, HttpStatusCode.NotAcceptable))
            {
                Assert.Null(transport.Manager.GetLocationsExportColumns(null, out var error));
                AssertError(error, "Location export columns request failed (HTTP 406).");
                Assert.Equal(406, error.Code);
                AssertRequest(transport, ColumnsPath, "{\"filters\":{}}", FixtureKey);
            }
        }

        [Fact]
        public void ExistingLocationListKeepsItsEndpointAndTypedResponse()
        {
            const string json = "{\"items\":[{\"address_id\":1}],\"total_items_count\":2147483650}";
            using (var transport = new HeatmapTransport(json, stream: true, key: "list-fixture-key"))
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

        private static void AssertHeatmapRequest(HeatmapTransport transport, string body = "{}", string key = FixtureKey)
        {
            AssertRequest(transport, HeatmapPath, body, key);
        }

        private static void AssertRequest(HeatmapTransport transport, string path, string body, string key)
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

        private sealed class HeatmapTransport : HttpMessageHandler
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

            internal HeatmapTransport(string json, HttpStatusCode status = HttpStatusCode.OK,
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
                return new HttpClientHolder(client, "offline-location-heatmap.invalid");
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
