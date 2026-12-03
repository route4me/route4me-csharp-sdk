using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteCustomDataBulkTests
    {
        private const string FirstRoute = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
        private const string SecondRoute = "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB";
        private const string ThirdRoute = "CCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCC";

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RetrievesObjectAndArrayDataWithoutChangingValues(bool arrayData)
        {
            var first = "\"" + FirstRoute + "\":{\"priority\":\"high\",\"empty\":\"\",\"optional\":null," +
                "\"observed_at\":\"2026-12-24T17:00:00+02:00\",\"unicode\":\"\\u65e5\\u672c\\u8a9e\"," +
                "\"escaped\":\"Depot\\\\door \\\"East\\\"\"}";
            var second = "\"" + SecondRoute + "\":{}";
            var third = "\"" + ThirdRoute + "\":null";
            var data = arrayData
                ? "[{" + first + "},{" + second + "},{" + third + "}]"
                : "{" + first + "," + second + "," + third + "}";
            var routeIds = new[] { FirstRoute, SecondRoute, ThirdRoute };
            using (var transport = new BulkTransport("{\"data\":" + data + "}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetBulkRouteCustomData(routeIds, out var error);

                Assert.Null(error);
                Assert.Equal(3, result.Data.Count);
                Assert.Equal("high", result.Data[FirstRoute]["priority"]);
                Assert.Equal(string.Empty, result.Data[FirstRoute]["empty"]);
                Assert.Null(result.Data[FirstRoute]["optional"]);
                Assert.Equal("2026-12-24T17:00:00+02:00", result.Data[FirstRoute]["observed_at"]);
                Assert.Equal("\u65e5\u672c\u8a9e", result.Data[FirstRoute]["unicode"]);
                Assert.Equal("Depot\\door \"East\"", result.Data[FirstRoute]["escaped"]);
                Assert.Empty(result.Data[SecondRoute]);
                Assert.Null(result.Data[ThirdRoute]);
                AssertRequest(transport, routeIds);
                Assert.Equal(new[] { FirstRoute, SecondRoute, ThirdRoute }, routeIds);

                var serialized = JObject.Parse(R4MeUtils.SerializeObjectToJson(result, true));
                Assert.Equal("high", serialized["data"][FirstRoute]["priority"].Value<string>());
                Assert.Equal(JTokenType.Null, serialized["data"][ThirdRoute].Type);
            }
        }

        [Theory]
        [InlineData("{\"data\":{}}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null}")]
        [InlineData("{}")]
        [InlineData("null")]
        public void PreservesEmptyMissingAndNullData(string payload)
        {
            using (var transport = new BulkTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var routeIds = new[] { FirstRoute };
                var result = manager.GetBulkRouteCustomData(routeIds, out var error);

                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else if (payload == "{}" || payload == "{\"data\":null}") Assert.Null(result.Data);
                else Assert.Empty(result.Data);
                AssertRequest(transport, routeIds);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MissingRouteIdsReturnAnErrorBeforeSending(bool empty)
        {
            using (var transport = new BulkTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetBulkRouteCustomData(empty ? new string[0] : null, out var error));
                Assert.False(error.Status);
                Assert.Equal("The routeIds array is null or empty", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.RequestCount);
                Assert.Null(transport.Authority);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("wrong-shape")]
        [InlineData("invalid-entry")]
        [InlineData("invalid-json")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "http"
                ? "{\"status\":false,\"code\":400,\"messages\":{\"route_ids\":[\"Fixture route rejected\"]}}"
                : failure == "invalid-entry" ? "{\"data\":[42]}"
                : failure == "invalid-json" ? "{"
                : "{\"data\":\"unexpected\"}";
            using (var transport = new BulkTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var routeIds = new[] { FirstRoute };
                Assert.Null(manager.GetBulkRouteCustomData(routeIds, out var error));

                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "http")
                {
                    Assert.Equal(400, error.Code);
                    Assert.Equal("Fixture route rejected", Assert.Single(error.Messages["route_ids"]));
                }
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                AssertRequest(transport, routeIds);
            }
        }

        private static void AssertRequest(BulkTransport transport, string[] routeIds)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("/modules/api/v5.0/routes/custom-data/bulk", transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            var body = JObject.Parse(transport.Body);
            Assert.Single(body.Properties());
            Assert.Equal(routeIds, body["route_ids"].ToObject<string[]>());
        }

        private sealed class BulkTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public string Body { get; private set; }
            public string ContentType { get; private set; }
            public string Charset { get; private set; }

            public BulkTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                ContentType = request.Content.Headers.ContentType.MediaType;
                Charset = request.Content.Headers.ContentType.CharSet;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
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
