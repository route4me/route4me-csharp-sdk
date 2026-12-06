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
    public class LocationClusteringTests
    {
        private const string FixtureKey = "synthetic +&?=/ key 日本語";
        private const string ClusteringPath = "/modules/api/v5.0/address-book/locations/clustering";

        [Fact]
        public void KeepsCompleteClustersAndLocationsIncludingBoundsAndPrecision()
        {
            const string request = "{\"filters\":{\"search_query\":\"\"},\"clustering\":{\"zoom\":10},\"with_clusters\":true}";
            const string json = "{\"clusters\":[{\"cluster\":{\"lat\":40.09999997,\"lng\":-80.10000005," +
                "\"bounding_box\":{\"top\":40.49999999,\"left\":-81.1,\"bottom\":39.9,\"right\":-79.1}," +
                "\"locations_count\":125},\"extra\":{\"size\":0.1234567890123456789012345678,\"unknown\":null}}]," +
                "\"locations\":[{\"address_id\":9007199254740993,\"lat\":0,\"lng\":0,\"address_alias\":null," +
                "\"extra\":{\"at\":\"2030-01-01T00:00:00Z\"}}],\"with_clusters\":true,\"future\":[null,false,{},[]]}";
            using (var transport = new ClusteringTransport(json))
            {
                var result = transport.Manager.GetLocationsClustering(JObject.Parse(request), out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(json), result));
                var clusterRow = Assert.Single(Assert.IsType<JArray>(result["clusters"]));
                Assert.Equal(125, (int)clusterRow["cluster"]["locations_count"]);
                Assert.Equal(40.49999999m, (decimal)clusterRow["cluster"]["bounding_box"]["top"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)clusterRow["extra"]["size"]);
                var location = Assert.Single(Assert.IsType<JArray>(result["locations"]));
                Assert.Equal(9007199254740993L, (long)location["address_id"]);
                Assert.Equal(JTokenType.String, location["extra"]["at"].Type);
                Assert.Equal(JTokenType.Null, location["address_alias"].Type);
                AssertClusteringRequest(transport, request);
            }
        }

        [Fact]
        public void SendsNestedZoomZeroAndExplicitWithClustersFalse()
        {
            var request = (JObject)ParseJson("{\"filters\":{\"search_query\":\"Café +%北\",\"nested\":{\"flag\":false," +
                "\"position\":0,\"optional\":null}},\"page\":2,\"per_page\":20,\"order_by\":[[\"address_alias\",\"desc\"]]," +
                "\"group_by\":\"customer_id\",\"selected_fields\":[\"address_id\"],\"clustering\":{\"zoom\":0}," +
                "\"with_clusters\":false}");
            var original = request.DeepClone();
            using (var transport = new ClusteringTransport("{\"clusters\":[],\"locations\":[],\"with_clusters\":false}"))
            {
                var result = transport.Manager.GetLocationsClustering(request, out var error);

                Assert.Null(error);
                Assert.False((bool)result["with_clusters"]);
                AssertClusteringRequest(transport, original.ToString(Formatting.None));
                Assert.Null(request.Parent);
                Assert.True(JToken.DeepEquals(original, request));
                var body = ParseJson(transport.Payload);
                Assert.Equal(0, (int)body["clustering"]["zoom"]);
                Assert.False((bool)body["with_clusters"]);
                Assert.Null(body["zoom"]);
            }
        }

        [Fact]
        public void ExplicitEmptyClusteringAndNullableFlagArePreserved()
        {
            const string request = "{\"clustering\":{},\"with_clusters\":null}";
            using (var transport = new ClusteringTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetLocationsClustering(JObject.Parse(request), out var error));
                Assert.Null(error);
                AssertClusteringRequest(transport, request);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnsetOptionsUseProviderDefaults(bool useNull)
        {
            using (var transport = new ClusteringTransport("{}"))
            {
                var result = transport.Manager.GetLocationsClustering(useNull ? null : new JObject(), out var error);

                Assert.Null(error);
                Assert.Empty(result.Properties());
                AssertClusteringRequest(transport);
            }
        }

        [Theory]
        [InlineData("{}", false)]
        [InlineData("{\"clusters\":[],\"locations\":[]}", false)]
        [InlineData("null", true)]
        [InlineData("", true)]
        [InlineData(" \t\r\n", true)]
        public void EmptyCollectionsAndAbsentRepliesRemainDistinct(string json, bool isAbsent)
        {
            using (var transport = new ClusteringTransport(json))
            {
                var result = transport.Manager.GetLocationsClustering(null, out var error);

                Assert.Null(error);
                if (isAbsent) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(json), result));
                AssertClusteringRequest(transport);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("true")]
        [InlineData("{}[]")]
        public void MalformedOrNonObjectRepliesHaveAFixedError(string json)
        {
            using (var transport = new ClusteringTransport(json))
            {
                Assert.Null(transport.Manager.GetLocationsClustering(null, out var error));
                AssertError(error, "Locations clustering response was not a JSON object.");
                AssertClusteringRequest(transport);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Accepted)]
        [InlineData(HttpStatusCode.NotAcceptable)]
        [InlineData(HttpStatusCode.ServiceUnavailable)]
        public void UnexpectedStatusesDoNotExposeTheResponseBodyOrKey(HttpStatusCode status)
        {
            using (var transport = new ClusteringTransport(FixtureKey, status))
            {
                Assert.Null(transport.Manager.GetLocationsClustering(null, out var error));
                Assert.Equal((int)status, error.Code);
                var code = ((int)status).ToString(CultureInfo.InvariantCulture);
                AssertError(error, "Locations clustering request failed (HTTP " + code + ").");
                AssertClusteringRequest(transport);
            }
        }

        [Theory]
        [InlineData("send", "failed.")]
        [InlineData("body", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void TransportFailuresDoNotEchoRequestDetails(string failure, string message)
        {
            using (var transport = new ClusteringTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.GetLocationsClustering(null, out var error));
                AssertError(error, "Locations clustering request " + message);
                AssertClusteringRequest(transport);
            }
        }

        [Fact]
        public void MissingManagerKeyDoesNotAddAnApiKeyParameter()
        {
            using (var transport = new ClusteringTransport("{}", key: null))
            {
                Assert.NotNull(transport.Manager.GetLocationsClustering(null, out var error));
                Assert.Null(error);
                AssertClusteringRequest(transport, key: null);
            }
        }

        [Fact]
        public void ExistingLocationListKeepsItsEndpointAndTypedResponse()
        {
            const string json = "{\"items\":[{\"address_id\":1}],\"total_items_count\":2147483650}";
            using (var transport = new ClusteringTransport(json, stream: true, key: "list-fixture-key"))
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

        private static void AssertClusteringRequest(ClusteringTransport transport, string body = "{}",
            string key = FixtureKey)
        {
            AssertRequest(transport, ClusteringPath, body, key);
        }

        private static void AssertRequest(ClusteringTransport transport, string path, string body, string key)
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

        private sealed class ClusteringTransport : HttpMessageHandler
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

            internal ClusteringTransport(string json, HttpStatusCode status = HttpStatusCode.OK,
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
                return new HttpClientHolder(client, "offline-location-clustering.invalid");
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
