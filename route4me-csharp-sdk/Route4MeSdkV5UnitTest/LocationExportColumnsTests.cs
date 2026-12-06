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
    public class LocationExportColumnsTests
    {
        private const string FixtureKey = "synthetic +&?=/ key 日本語";
        private const string ColumnsPath = "/modules/api/v5.0/address-book/locations/export/columns";
        private const string DefaultRequest = "{\"filters\":{}}";

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PreservesTheArrayOrEnvelopeAndAllColumnMetadata(bool enveloped)
        {
            const string rows = "[{\"field_name\":\"fixture_field\",\"field_title\":\"Café 北\"," +
                "\"group\":\"fixture\",\"scope\":\"location\",\"allowed\":false,\"other\":{\"when\":\"2030-01-01T00:00:00Z\"," +
                "\"precision\":0.1234567890123456789012345678,\"items\":[null,false,{},[]]}}]";
            var json = enveloped ? "{\"items\":" + rows + ",\"extra\":9007199254740993}" : rows;
            using (var transport = new ColumnsTransport(json))
            {
                var response = transport.Manager.GetLocationsExportColumns(null, out var error);

                Assert.Null(error);
                Assert.Equal(enveloped ? JTokenType.Object : JTokenType.Array, response.Type);
                Assert.True(JToken.DeepEquals(ParseJson(json), response));
                var field = enveloped ? response["items"][0] : response[0];
                Assert.False((bool)field["allowed"]);
                Assert.Equal(JTokenType.String, field["other"]["when"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)field["other"]["precision"]);
                AssertMetadataRequest(transport);
            }
        }

        [Fact]
        public void SendsSuppliedFiltersAndIdsWithoutChangingTheRequestObject()
        {
            var request = (JObject)ParseJson("{\"filters\":{\"search_query\":\"Café +%北\",\"nested\":{\"flag\":false," +
                "\"position\":0,\"excluded\":null}},\"address_ids\":[9007199254740993],\"excluded_ids\":[7]," +
                "\"page\":1,\"per_page\":20,\"order_by\":[[\"fixture_alias\",\"desc\"]]}");
            var original = request.DeepClone();
            using (var transport = new ColumnsTransport("[]"))
            {
                var result = transport.Manager.GetLocationsExportColumns(request, out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result));
                AssertMetadataRequest(transport, original.ToString(Formatting.None));
                Assert.True(JToken.DeepEquals(original, request));
                Assert.Null(request.Parent);
            }
        }

        [Fact]
        public void ExplicitEmptyRequestIsSentWithoutAddingFilters()
        {
            using (var transport = new ColumnsTransport("{\"items\":[]}"))
            {
                Assert.NotNull(transport.Manager.GetLocationsExportColumns(new JObject(), out var error));
                Assert.Null(error);
                AssertMetadataRequest(transport, "{}");
            }
        }

        [Theory]
        [InlineData("[]", JTokenType.Array)]
        [InlineData("{}", JTokenType.Object)]
        [InlineData("{\"items\":[]}", JTokenType.Object)]
        [InlineData("null", JTokenType.Null)]
        [InlineData("", JTokenType.Null)]
        [InlineData(" \t\r\n", JTokenType.Null)]
        public void EmptyContainersAndAbsentResponsesRemainDistinct(string json, JTokenType expected)
        {
            using (var transport = new ColumnsTransport(json))
            {
                var response = transport.Manager.GetLocationsExportColumns(null, out var error);

                Assert.Null(error);
                if (expected == JTokenType.Null) Assert.Null(response);
                else
                {
                    Assert.Equal(expected, response.Type);
                    Assert.True(JToken.DeepEquals(ParseJson(json), response));
                }
                AssertMetadataRequest(transport);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("true")]
        [InlineData("{}[]")]
        [InlineData("17")]
        public void MalformedOrScalarMetadataHasAFixedError(string json)
        {
            using (var transport = new ColumnsTransport(json))
            {
                Assert.Null(transport.Manager.GetLocationsExportColumns(null, out var error));
                AssertError(error, "Location export columns response was not a JSON object or array.");
                AssertMetadataRequest(transport);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Accepted)]
        [InlineData(HttpStatusCode.NotAcceptable)]
        [InlineData(HttpStatusCode.ServiceUnavailable)]
        public void UnexpectedStatusesDoNotExposeTheResponseBodyOrCredential(HttpStatusCode status)
        {
            using (var transport = new ColumnsTransport(FixtureKey, status))
            {
                Assert.Null(transport.Manager.GetLocationsExportColumns(null, out var error));
                Assert.Equal((int)status, error.Code);
                var code = ((int)status).ToString(CultureInfo.InvariantCulture);
                AssertError(error, "Location export columns request failed (HTTP " + code + ").");
                AssertMetadataRequest(transport);
            }
        }

        [Theory]
        [InlineData("send", "failed.")]
        [InlineData("body", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void RequestFailuresDoNotEchoRequestDetails(string failure, string message)
        {
            using (var transport = new ColumnsTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.GetLocationsExportColumns(null, out var error));
                AssertError(error, "Location export columns request " + message);
                AssertMetadataRequest(transport);
            }
        }

        [Fact]
        public void AnUnsetManagerKeyIsOmitted()
        {
            using (var transport = new ColumnsTransport("[]", key: null))
            {
                Assert.Empty(Assert.IsType<JArray>(transport.Manager.GetLocationsExportColumns(null, out var error)));
                Assert.Null(error);
                AssertMetadataRequest(transport, key: null);
            }
        }

        [Fact]
        public void ExistingLocationListKeepsItsEndpointAndTypedResult()
        {
            const string json = "{\"items\":[{\"address_id\":1}],\"total_items_count\":2147483650}";
            using (var transport = new ColumnsTransport(json, stream: true, key: "list-fixture-key"))
            {
                var response = transport.Manager.ListAddressBookLocations(
                    new AddressBookLocationListRequest { Page = 2 }, out var error);

                Assert.Null(error);
                Assert.Equal(2147483650L, response.TotalItemsCount);
                Assert.Equal(1, (int)Assert.Single(response.Items)["address_id"]);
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

        private static void AssertError(ResultResponse error, string message)
        {
            Assert.NotNull(error);
            Assert.False(error.Status);
            Assert.Equal(message, Assert.Single(error.Messages["Error"]));
        }

        private static void AssertMetadataRequest(ColumnsTransport transport, string body = DefaultRequest,
            string key = FixtureKey)
        {
            AssertRequest(transport, ColumnsPath, body, key);
        }

        private static void AssertRequest(ColumnsTransport transport, string path, string body, string key)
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

        private sealed class ColumnsTransport : HttpMessageHandler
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

            internal ColumnsTransport(string json, HttpStatusCode status = HttpStatusCode.OK, string failure = null,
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
                return new HttpClientHolder(client, "offline-location-export-columns.invalid");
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
