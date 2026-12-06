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
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyCompressedRoutePathTests
    {
        private const string RouteId = "0123456789ABCDEF0123456789ABCDEF";
        private const string FixtureApiKey = "fixture-key";
        private const string RoutePath = "/api.v4/route.php";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void KeepsEncodedPolylinesAndTheCompleteRoute(string culture)
        {
            const string payload = "{'route_id':'" + RouteId + "','path':'_p~iF~ps|U_ulLnnqC_mqNvxq`@'," +
                "'addresses':[{'route_destination_id':9007199254740993,'path_to_next':'_p~iF~ps|U'," +
                "'address':'Café 日本語'},{'path_to_next':''},{'path_to_next':null}]," +
                "'parameters':{'route_name':'Compressed path example'}," +
                "'extra':{'timestamp':'2030-01-02T03:04:05Z','fraction':0.1234567890123456789012345678}}";
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new RouteTransport(payload))
                {
                    var route = transport.Manager.GetRouteCompressedPathPoints(RouteId, out var error);

                    Assert.Equal(string.Empty, error);
                    Assert.True(JToken.DeepEquals(Parse(payload), route));
                    Assert.Equal(JTokenType.String, route["path"].Type);
                    Assert.Equal(JTokenType.String, route["addresses"][0]["path_to_next"].Type);
                    Assert.Equal(string.Empty, (string)route["addresses"][1]["path_to_next"]);
                    Assert.Equal(JTokenType.Null, route["addresses"][2]["path_to_next"].Type);
                    Assert.Equal(JTokenType.String, route["extra"]["timestamp"].Type);
                    Assert.False(transport.ResponseStream.CanRead);
                    AssertCompressedGet(transport, RouteId);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%23+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesIdentifiersOnceAndOmitsAbsentKeys(string apiKey)
        {
            const string routeId = " route /?&=+# café 日本語 %26 ";
            using (var transport = new RouteTransport("{}", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.GetRouteCompressedPathPoints(routeId, out var error));
                Assert.Equal(string.Empty, error);
                AssertCompressedGet(transport, routeId, apiKey);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RequiresARouteIdBeforeTransport(string routeId)
        {
            using (var transport = new RouteTransport("{}"))
            {
                Assert.Null(transport.Manager.GetRouteCompressedPathPoints(routeId, out var error));
                Assert.Equal("A route ID is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void ReturnsNullForEmptySuccessWithoutAnError(string payload)
        {
            using (var transport = new RouteTransport(payload))
            {
                Assert.Null(transport.Manager.GetRouteCompressedPathPoints(RouteId, out var error));
                Assert.Equal(string.Empty, error);
                AssertCompressedGet(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("17")]
        [InlineData("{'fixture-response-secret':]")]
        public void InvalidJsonReturnsAFixedError(string payload)
        {
            using (var transport = new RouteTransport(payload))
            {
                Assert.Null(transport.Manager.GetRouteCompressedPathPoints(RouteId, out var error));
                Assert.Equal("Compressed route path response was not a JSON object.", error);
                AssertCompressedGet(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void FailedRequestsReturnAFixedError(string failure)
        {
            using (var transport = new RouteTransport("fixture-response-secret", failure: failure))
            {
                Assert.Null(transport.Manager.GetRouteCompressedPathPoints(RouteId, out var error));
                Assert.Equal("Compressed route path request failed.", error);
                AssertCompressedGet(transport, RouteId);
            }
        }

        [Fact]
        public void ExistingUncompressedRouteReadRetainsItsQueryAndTypedPaths()
        {
            const string payload = "{\"route_id\":\"" + RouteId + "\",\"path\":[{\"lat\":1.5,\"lng\":-2.25}]," +
                "\"addresses\":[{\"path_to_next\":[{\"lat\":0.5,\"lng\":-3.25}]}]}";
            using (var transport = new RouteTransport(payload))
            {
                var route = transport.Manager.GetRoute(new RouteParametersQuery
                {
                    RouteId = RouteId,
                    RoutePathOutput = "Points"
                }, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(RouteId, route.RouteId);
                var point = Assert.Single(route.Path);
                Assert.Equal(1.5d, point.Lat);
                Assert.Equal(-2.25d, point.Lng);
                var stopPoint = Assert.Single(Assert.Single(route.Addresses).PathToNext);
                Assert.Equal(0.5d, stopPoint.Latitude);
                Assert.Equal(-3.25d, stopPoint.Longitude);

                var query = AssertRouteGet(transport);
                Assert.Equal(3, query.Count);
                Assert.Equal(FixtureApiKey, query["api_key"]);
                Assert.Equal(RouteId, query["route_id"]);
                Assert.Equal("Points", query["route_path_output"]);
                Assert.Null(query["compress_path_points"]);
            }
        }

        private static void AssertCompressedGet(RouteTransport transport, string routeId, string apiKey = FixtureApiKey)
        {
            var query = AssertRouteGet(transport);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 3 : 4, query.Count);
            if (string.IsNullOrEmpty(apiKey))
                Assert.Null(query["api_key"]);
            else
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            Assert.Equal(routeId, Assert.Single(query.GetValues("route_id")));
            Assert.Equal("Points", Assert.Single(query.GetValues("route_path_output")));
            Assert.Equal("true", Assert.Single(query.GetValues("compress_path_points")));
        }

        private static System.Collections.Specialized.NameValueCollection AssertRouteGet(RouteTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(RoutePath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasContent);
            return HttpUtility.ParseQueryString(transport.Uri.Query);
        }

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class RouteTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            private HttpClient client;

            internal RouteTransport(string payload, string failure = null, string apiKey = FixtureApiKey)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManager(apiKey, Acquire);
            }

            internal Route4MeManager Manager { get; }
            internal int AcquireCount { get; private set; }
            internal int SendCount { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal bool HasContent { get; private set; }
            internal Stream ResponseStream { get; private set; }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-legacy-route-path.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                SendCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasContent = request.Content != null;

                if (failure == "transport")
                    throw new HttpRequestException("fixture-key fixture-response-secret");
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));

                var status = failure == "404" ? HttpStatusCode.NotFound : HttpStatusCode.OK;
                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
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
