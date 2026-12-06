using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AssetRouteLookupTests
    {
        private const string AssetRoutePath = "/api/asset/find_route.php";
        private const string ExampleKey = "synthetic-example-key";
        private const string ExampleQuery = "synthetic-asset-query";

        [Theory]
        [InlineData(" \r\n{\"future_id\":9007199254740993,\"label\":\"Café 雪\"}\n")]
        [InlineData("[{\"status\":false},null]\r\n")]
        [InlineData("null")]
        [InlineData("line one \t line two\r\n")]
        [InlineData("")]
        public void PreservesOpaqueSuccessfulResponseText(string payload)
        {
            using (var transport = new AssetTransport(payload))
            {
                var manager = new Route4MeManager(ExampleKey, transport.Acquire);
                var response = manager.FindAssetRoute(ExampleQuery, out var error);

                Assert.Equal(payload, response);
                Assert.Equal(string.Empty, error);
                AssertLookupRequest(transport, ExampleKey, ExampleQuery);
            }
        }

        [Theory]
        [InlineData(ExampleKey, "trailer 1")]
        [InlineData("synthetic &?+#%=/ key 日本語", " Café +&?=/ %2F#北 ")]
        [InlineData(null, "000042")]
        public void EncodesOnlyTheConfiguredKeyAndTheUnchangedQuery(string key, string query)
        {
            using (var transport = new AssetTransport("{}"))
            {
                var manager = new Route4MeManager(key, transport.Acquire);
                manager.FindAssetRoute(query, out var error);

                Assert.Equal(string.Empty, error);
                AssertLookupRequest(transport, key, query);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RejectsMissingOrBlankQueriesBeforeTransport(string query)
        {
            using (var transport = new AssetTransport("{}"))
            {
                var manager = new Route4MeManager(ExampleKey, transport.Acquire);
                Assert.Null(manager.FindAssetRoute(query, out var error));
                Assert.Equal("An asset query is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.NotFound, null)]
        [InlineData(HttpStatusCode.Unauthorized, null)]
        [InlineData(HttpStatusCode.OK, "send")]
        [InlineData(HttpStatusCode.OK, "read")]
        [InlineData(HttpStatusCode.OK, "timeout")]
        public void ReturnsAFixedErrorWithoutIncludingLookupDetails(HttpStatusCode status, string failure)
        {
            using (var transport = new AssetTransport(ExampleQuery + " " + ExampleKey, status, failure))
            {
                var manager = new Route4MeManager(ExampleKey, transport.Acquire);
                Assert.Null(manager.FindAssetRoute(ExampleQuery, out var error));
                Assert.Equal("Asset route lookup request failed.", error);
                AssertLookupRequest(transport, ExampleKey, ExampleQuery);
            }
        }

        [Fact]
        public void ExistingFindAssetKeepsTheTrackingNumberEndpointAndResult()
        {
            using (var transport = new AssetTransport("{\"tracking_number\":\"synthetic-tracking\"}"))
            {
                var manager = new Route4MeManager(ExampleKey, transport.Acquire);
                var asset = manager.FindAsset("synthetic-tracking", out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal("synthetic-tracking", asset.TrackingNumber);
                AssertRequest(transport, "/api.v4/status.php");
                var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal(ExampleKey, Assert.Single(query.GetValues("api_key")));
                Assert.Equal("synthetic-tracking", Assert.Single(query.GetValues("tracking")));
            }
        }

        private static void AssertLookupRequest(AssetTransport transport, string key, string expectedQuery)
        {
            AssertRequest(transport, AssetRoutePath);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(key == null ? 1 : 2, query.Count);
            Assert.Equal(expectedQuery, Assert.Single(query.GetValues("query")));
            if (key == null) Assert.Null(query.GetValues("api_key"));
            else Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
        }

        private static void AssertRequest(AssetTransport transport, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
        }

        private sealed class AssetTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly string failure;
            private readonly HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri RequestUri;
            internal HttpMethod Method;
            internal bool HasBody;
            internal bool HasAuthorization;

            internal AssetTransport(string payload, HttpStatusCode status = HttpStatusCode.OK, string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://offline.invalid") };
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(client, "offline-asset-route.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                var detail = request.RequestUri.ToString();
                if (failure == "send")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException(detail));
                if (failure == "timeout")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(status)
                {
                    Content = failure == "read"
                        ? (HttpContent)new UnreadableContent(detail)
                        : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Task.FromResult(response);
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
