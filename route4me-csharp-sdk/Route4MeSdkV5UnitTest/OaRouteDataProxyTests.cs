using System;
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
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaRouteDataProxyTests
    {
        private const string ApiKey = "fixture +%2F/?&#= café 日本語";
        private const string ProxyPath = "/api/v1/route-data-proxy/";
        private const string OpaqueId = "../route/?+%2F# café 日本語";
        private const string RouteJson = "{\"route_id\":\"regular\",\"addresses\":[{\"route_destination_id\":" +
            "184467440737095516160,\"lat\":0.1234567890123456789012345678}],\"directions\":[],\"path\":\"fixture\"," +
            "\"future\":{\"created\":\"2030-01-02T03:04:05Z\",\"optional\":null}}";
        private const string ActualJson = "{\"addresses\":[{\"address\":\"fixture\",\"visited\":false}]," +
            "\"raw_track\":[{\"lat\":0.1234567890123456789012345678,\"ts\":184467440737095516160}]," +
            "\"vehicle\":{\"id\":\"fixture-vehicle\"},\"trip_costs\":0,\"future\":{\"optional\":null}}";
        private const string CombinedJson = "{\"data\":{\"routes\":[{\"id\":\"fixture-route\"}],\"depots\":[]," +
            "\"savings\":{\"distance\":0.1234567890123456789012345678},\"vehicle\":null},\"metadata\":{" +
            "\"analyzed_route_id\":\"fixture-analyzed\",\"links\":{\"external\":\"https://offline.invalid/never-follow\"}}," +
            "\"future\":{\"flag\":false}}";

        [Theory]
        [InlineData("", RouteJson)]
        [InlineData("actual/", ActualJson)]
        [InlineData("combined/", CombinedJson)]
        public void ReadsTheExactResourceAndPreservesItsCompleteObject(string resource, string payload)
        {
            using (var transport = new ProxyTransport(payload))
            {
                var response = Read(transport.Manager, resource, OpaqueId, out var error);

                Assert.Equal(string.Empty, error);
                Assert.NotNull(response);
                using (var text = new StringReader(payload))
                using (var reader = new JsonTextReader(text)
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                })
                {
                    Assert.True(JToken.DeepEquals(JToken.ReadFrom(reader), response));
                }

                Assert.False(transport.ResponseStream.CanRead);
                AssertGet(transport, resource + Uri.EscapeDataString(OpaqueId));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotIdsBeforeSending(string id)
        {
            using (var transport = new ProxyTransport("{}"))
            {
                Assert.Null(transport.Manager.GetOaRouteData(id, out var regularError));
                Assert.Null(transport.Manager.GetOaActualRouteData(id, out var actualError));
                Assert.Null(transport.Manager.GetOaCombinedRouteData(id, out var combinedError));
                Assert.Equal("An OA route-data ID other than a dot segment is required.", regularError);
                Assert.Equal(regularError, actualError);
                Assert.Equal(regularError, combinedError);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresOnlyTheOaApiKey(string key)
        {
            using (var transport = new ProxyTransport("{}", apiKey: key))
            {
                Assert.Null(transport.Manager.GetOaRouteData("id", out var regularError));
                Assert.Null(transport.Manager.GetOaActualRouteData("id", out var actualError));
                Assert.Null(transport.Manager.GetOaCombinedRouteData("id", out var combinedError));
                Assert.Equal("A Route4Me API key is required.", regularError);
                Assert.Equal(regularError, actualError);
                Assert.Equal(regularError, combinedError);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData("fixture-secret", 302, null, "OA route data proxy request failed (HTTP 302).")]
        [InlineData("fixture-secret", 403, null, "OA route data proxy request failed (HTTP 403).")]
        [InlineData("[]", 200, null, "OA route data proxy response was not a JSON object.")]
        [InlineData("{\"fixture-secret\":]", 200, null, "OA route data proxy response was not a JSON object.")]
        [InlineData("{}", 200, "network", "OA route data proxy request failed.")]
        [InlineData("{}", 200, "canceled", "OA route data proxy request was canceled or timed out.")]
        public void ErrorsNeverIncludeTheKeyOrResponse(string payload, int status, string failure, string expected)
        {
            using (var transport = new ProxyTransport(payload, status: (HttpStatusCode)status, failure: failure))
            {
                Assert.Null(transport.Manager.GetOaCombinedRouteData("fixture", out var error));
                Assert.Equal(expected, error);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
                AssertGet(transport, "combined/fixture");
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void EmptyOrNullResponsesReturnWithoutAnError(string payload)
        {
            using (var transport = new ProxyTransport(payload))
            {
                Assert.Null(transport.Manager.GetOaActualRouteData("fixture", out var error));
                Assert.Equal(string.Empty, error);
                AssertGet(transport, "actual/fixture");
            }
        }

        private static JObject Read(Route4MeManager manager, string resource, string id, out string error)
        {
            switch (resource)
            {
                case "": return manager.GetOaRouteData(id, out error);
                case "actual/": return manager.GetOaActualRouteData(id, out error);
                case "combined/": return manager.GetOaCombinedRouteData(id, out error);
                default: throw new ArgumentOutOfRangeException(nameof(resource));
            }
        }

        private static void AssertGet(ProxyTransport transport, string resourcePath)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(ProxyPath + resourcePath, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal("api_key", Assert.Single(query.AllKeys));
            Assert.Equal(ApiKey, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class ProxyTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly string failure;

            internal ProxyTransport(string payload, string apiKey = ApiKey, HttpStatusCode status = HttpStatusCode.OK,
                string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(apiKey,
                    _ => throw new InvalidOperationException("Unexpected SDK transport."), client);
            }

            internal Route4MeManager Manager { get; }
            internal int Calls { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasBody { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal Stream ResponseStream { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                if (failure == "network")
                    throw new HttpRequestException("fixture-secret " + request.RequestUri.Query);

                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                var response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                if (status == HttpStatusCode.Found)
                    response.Headers.Location = new Uri("https://offline.invalid/never-follow");
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
