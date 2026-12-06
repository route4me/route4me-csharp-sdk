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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteCustomDataKeysTests
    {
        private const string RouteId = "0123456789ABCDEF0123456789ABCDEF";
        private const string LowerCaseRouteId = "0123456789abcdef0123456789abcdef";
        private const string FixtureApiKey = "fixture-key";

        [Fact]
        public void RetrievesBareArrayWithoutChangingKeyNames()
        {
            const string payload = "[\"priority\",\"Depot \\\"East\\\"\\\\door\",\"\\u65e5\\u672c\\u8a9e\"," +
                "\"2026-12-24T17:00:00+02:00\"]";
            using (var transport = new KeysTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var keys = manager.GetRouteCustomDataKeys(out var error);

                Assert.Null(error);
                Assert.Equal(new[] { "priority", "Depot \"East\"\\door", "\u65e5\u672c\u8a9e", "2026-12-24T17:00:00+02:00" }, keys);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("null")]
        public void PreservesEmptyAndNullResponseShapes(string payload)
        {
            using (var transport = new KeysTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var keys = manager.GetRouteCustomDataKeys(out var error);

                Assert.Null(error);
                if (payload == "[]") Assert.Empty(keys);
                else Assert.Null(keys);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("wrong-shape")]
        [InlineData("invalid-json")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "invalid-json" ? "[" : "{\"unexpected\":\"object\"}";
            using (var transport = new KeysTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetRouteCustomDataKeys(out var error));

                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("400", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(RouteId)]
        [InlineData(LowerCaseRouteId)]
        public void RetrievesTheCompleteCustomDataObject(string routeId)
        {
            const string payload = "{'priority':'high','reference':'000123','Dock café 日本語':'East / 2'," +
                "'data':{'timestamp':'2030-04-05T06:07:08+02:00','number':9007199254740993," +
                "'decimal':0.1234567890123456789012345678},'custom_data':null,'empty':''}";
            using (var transport = new KeysTransport(payload))
            {
                var manager = new Route4MeManagerV5(FixtureApiKey, transport.Acquire);
                var result = manager.GetRouteCustomData(routeId, out var error);

                Assert.Null(error);
                using (var text = new StringReader(payload))
                using (var reader = new JsonTextReader(text)
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                })
                    Assert.True(JToken.DeepEquals(JObject.Load(reader), result));
                Assert.Equal("000123", result["reference"].Value<string>());
                Assert.Equal(JTokenType.String, result["data"]["timestamp"].Type);
                Assert.Equal(JTokenType.Null, result["custom_data"].Type);
                AssertCustomDataRequest(transport, routeId, FixtureApiKey);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語 %26")]
        [InlineData(null)]
        [InlineData("")]
        public void CustomDataEncodesTheKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new KeysTransport("{}"))
            {
                var manager = new Route4MeManagerV5(apiKey, transport.Acquire);
                Assert.Empty(manager.GetRouteCustomData(RouteId, out var error));
                Assert.Null(error);
                AssertCustomDataRequest(transport, RouteId, apiKey);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("..")]
        [InlineData("01234567-89AB-CDEF-0123-456789ABCDEF")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("route/segment#")]
        public void InvalidCustomDataRouteIdsNeverReachTransport(string routeId)
        {
            using (var transport = new KeysTransport("{}"))
            {
                var manager = new Route4MeManagerV5(FixtureApiKey, transport.Acquire);
                Assert.Null(manager.GetRouteCustomData(routeId, out var error));
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal route ID", Assert.Single(error.Messages["Error"]));
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void CustomDataPreservesEmptyAndNullResponses(string payload)
        {
            using (var transport = new KeysTransport(payload))
            {
                var manager = new Route4MeManagerV5(FixtureApiKey, transport.Acquire);
                var result = manager.GetRouteCustomData(RouteId, out var error);

                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertCustomDataRequest(transport, RouteId, FixtureApiKey);
            }
        }

        [Theory]
        [InlineData("http", "{}")]
        [InlineData("transport", "{}")]
        [InlineData("canceled", "{}")]
        [InlineData("invalid-json", "{")]
        [InlineData("array", "[]")]
        [InlineData("scalar", "42")]
        public void CustomDataFailuresUseTheExistingErrorShape(string failure, string payload)
        {
            using (var transport = new KeysTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5(FixtureApiKey, transport.Acquire);
                Assert.Null(manager.GetRouteCustomData(RouteId, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.NotEmpty(message);
                if (failure == "http") Assert.Contains("400", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertCustomDataRequest(transport, RouteId, FixtureApiKey);
            }
        }

        private static void AssertCustomDataRequest(KeysTransport transport, string routeId, string apiKey)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/routes/" + routeId + "/custom-data", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey))
                Assert.Empty(query.AllKeys);
            else
            {
                Assert.Single(query.AllKeys);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private static void AssertRequest(KeysTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/routes/custom-data/keys", transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.False(transport.HasBody);
        }

        private sealed class KeysTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public bool HasBody { get; private set; }

            public KeysTransport(string payload, string failure = null)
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

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Task.FromResult(response);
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
