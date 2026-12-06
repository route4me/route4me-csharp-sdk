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
    public class LegacyRouteGeometryPostTests
    {
        private const string RouteId = "00000000000000000000000000000001";
        private const string Key = "fixture-key";

        [Theory]
        [InlineData(0, "en-US", false)]
        [InlineData(1, "fr-FR", true)]
        [InlineData(2, "ar-SA", false)]
        public void SendsExactFlagsAndPreservesCallerDocumentAndCompleteRoute(int mode, string culture,
            bool stringContent)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var document = (JObject)Parse("{\"parameters\":{\"route_name\":\"Fixture café 日本語\"," +
                    "\"member_id\":9007199254740993,\"approved_for_execution\":false,\"optional\":null}," +
                    "\"addresses\":[{\"lat\":0,\"lng\":0,\"custom\":{\"amount\":0.1234567890123456789012345678}}]," +
                    "\"future\":[false,0,null,{},[],\"2100-01-01T00:00:00Z\"]}");
                var parent = new JObject { ["document"] = document };
                var originalParent = document.Parent;
                var parameters = document["parameters"];
                var before = document.ToString(Formatting.None);
                var path = mode == 1 ? "\"opaque\\\\encoded/path~?\"" : "[[0,0],[1.25,-2.5]]";
                var response = "{\"route_id\":\"" + RouteId + "\",\"path\":" + path +
                    ",\"directions\":[{\"instructions\":\"Fixture instruction\",\"distance\":0.125}]," +
                    "\"addresses\":[{\"route_destination_id\":9007199254740993,\"path_to_next\":null}]," +
                    "\"future\":{\"text\":\"2100-01-01T00:00:00Z\",\"flag\":false," +
                    "\"decimal\":0.1234567890123456789012345678}}";
                using (var transport = new GeometryTransport(response, stringContent: stringContent))
                {
                    var result = Invoke(transport.Manager, mode, RouteId, document, out var error);
                    Assert.Empty(error);
                    Assert.True(JToken.DeepEquals(Parse(response), result));
                    Assert.Equal(mode == 1 ? JTokenType.String : JTokenType.Array, result["path"].Type);
                    Assert.Equal(JTokenType.String, result["future"]["text"].Type);
                    Assert.False((bool)result["future"]["flag"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["decimal"]);
                    Assert.Equal(9007199254740993L, (long)result["addresses"][0]["route_destination_id"]);
                    Assert.Equal(before, transport.Body);
                    Assert.Equal(before, document.ToString(Formatting.None));
                    Assert.Same(originalParent, document.Parent);
                    Assert.Same(document, parent["document"]);
                    Assert.Same(parameters, document["parameters"]);
                    AssertPost(transport, mode);
                    AssertDisposed(transport);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void SendsAnExplicitEmptyObjectWithoutInventedFields(int mode)
        {
            using (var transport = new GeometryTransport("{}"))
            {
                Assert.Empty(Invoke(transport.Manager, mode, RouteId, new JObject(), out var error));
                Assert.Empty(error);
                Assert.Equal("{}", transport.Body);
                AssertPost(transport, mode);
            }
        }

        [Theory]
        [InlineData(0, null)]
        [InlineData(1, "")]
        [InlineData(2, " \t\r\n")]
        public void RequiresAnExplicitRouteId(int mode, string routeId)
        {
            using (var transport = new GeometryTransport("{}"))
            {
                Assert.Null(Invoke(transport.Manager, mode, routeId, new JObject(), out var error));
                Assert.Equal("A route ID is required.", error);
                Assert.Equal(0, transport.RequestCount);
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData(0, null)]
        [InlineData(1, "")]
        [InlineData(2, " \t")]
        public void RequiresAConfiguredKey(int mode, string key)
        {
            using (var transport = new GeometryTransport("{}", key: key))
            {
                Assert.Null(Invoke(transport.Manager, mode, RouteId, new JObject(), out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void RequiresTheCallerDocument(int mode)
        {
            using (var transport = new GeometryTransport("{}"))
            {
                Assert.Null(Invoke(transport.Manager, mode, RouteId, null, out var error));
                Assert.Equal("An explicit route JSON object is required.", error);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(0, "fixture /?&=+# café 日本語")]
        [InlineData(1, "fixture /?&=+# café 日本語")]
        [InlineData(2, "fixture /?&=+# café 日本語")]
        [InlineData(0, "%26%3D%23%2F+")]
        [InlineData(1, "%26%3D%23%2F+")]
        [InlineData(2, "%26%3D%23%2F+")]
        public void EncodesKeyAndOpaqueRouteIdExactlyOnce(int mode, string key)
        {
            const string routeId = " route /?&=+# café 日本語 %26 ";
            using (var transport = new GeometryTransport("{}", key: key))
            {
                Invoke(transport.Manager, mode, routeId, new JObject(), out var error);
                Assert.Empty(error);
                AssertPost(transport, mode, routeId, key);
            }
        }

        [Theory]
        [InlineData(0, "")]
        [InlineData(1, " \t\r\n")]
        [InlineData(2, "null")]
        public void DoesNotInventAReceiptForEmptyOrNullSuccess(int mode, string json)
        {
            using (var transport = new GeometryTransport(json))
            {
                Assert.Null(Invoke(transport.Manager, mode, RouteId, new JObject(), out var error));
                Assert.Empty(error);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData(0, "[]")]
        [InlineData(1, "42")]
        [InlineData(2, "false")]
        [InlineData(0, "{\"untrusted\":]}")]
        [InlineData(1, "[}")]
        [InlineData(2, "not-json")]
        public void InvalidReceiptsReturnFixedErrors(int mode, string json)
        {
            using (var transport = new GeometryTransport(json))
            {
                Assert.Null(Invoke(transport.Manager, mode, RouteId, new JObject(), out var error));
                Assert.Equal("Route geometry POST response was not a JSON object.", error);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData(0, 301)]
        [InlineData(1, 302)]
        [InlineData(2, 400)]
        [InlineData(0, 403)]
        [InlineData(1, 422)]
        [InlineData(2, 500)]
        public void HttpFailuresExposeOnlyStatusAndNeverReplay(int mode, int status)
        {
            using (var transport = new GeometryTransport("{\"untrusted\":\"fixture detail\"}", status))
            {
                Assert.Null(Invoke(transport.Manager, mode, RouteId, new JObject(), out var error));
                Assert.Equal("Route geometry POST request failed (HTTP " + status + ").", error);
                Assert.Equal(1, transport.RequestCount);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        public void TransportFailuresAreFixedAndReleaseTheRequest(int mode, bool cancellation)
        {
            using (var transport = new GeometryTransport("{}"))
            {
                transport.Failure = cancellation ? (Exception)new TaskCanceledException("Untrusted fixture detail")
                    : new HttpRequestException("Untrusted fixture detail");
                Assert.Null(Invoke(transport.Manager, mode, RouteId, new JObject(), out var error));
                Assert.Equal(cancellation ? "Route geometry POST request was canceled or timed out." :
                    "Route geometry POST request failed.", error);
                Assert.Equal(1, transport.RequestCount);
                Assert.Throws<ObjectDisposedException>(() => transport.RequestContent.ReadAsStringAsync()
                    .GetAwaiter().GetResult());
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void MissingSuccessfulContentRemainsAbsent(int mode)
        {
            using (var transport = new GeometryTransport("", 204) { NoContent = true })
            {
                Assert.Null(Invoke(transport.Manager, mode, RouteId, new JObject(), out var error));
                Assert.Empty(error);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingTypedRouteReadsRemainBodylessGet(bool directions)
        {
            using (var transport = new GeometryTransport("{\"route_id\":\"" + RouteId + "\",\"directions\":[]}"))
            {
                var route = transport.Manager.GetRoute(new RouteParametersQuery
                {
                    RouteId = RouteId, Directions = directions ? (bool?)true : null,
                    RoutePathOutput = directions ? null : "Points", ShiftByTimeZone = false
                }, out var error);
                Assert.Empty(error);
                Assert.Equal(RouteId, route.RouteId);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Null(transport.RequestContent);
                Assert.Equal(1, transport.AcquireCount);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal(directions ? "1" : null, query["directions"]);
                Assert.Equal(directions ? null : "Points", query["route_path_output"]);
            }
        }

        [Fact]
        public void ExistingCompressedRouteReadRemainsBodylessGet()
        {
            using (var transport = new GeometryTransport("{\"path\":\"opaque-encoded\"}"))
            {
                var route = transport.Manager.GetRouteCompressedPathPoints(RouteId, out var error);
                Assert.Empty(error);
                Assert.Equal("opaque-encoded", (string)route["path"]);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Null(transport.RequestContent);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(4, query.Count);
                Assert.Equal("Points", query["route_path_output"]);
                Assert.Equal("true", query["compress_path_points"]);
            }
        }

        [Fact]
        public void ExistingRecomputeRemainsPutWithItsOwnBody()
        {
            using (var transport = new GeometryTransport("{\"route_id\":\"fixture\"}"))
            {
                var result = transport.Manager.RecomputeRouteDirections(RouteId, 9007199254740993L, out var error);
                Assert.Empty(error);
                Assert.Equal("fixture", (string)result["route_id"]);
                Assert.Equal(HttpMethod.Put, transport.Method);
                Assert.Equal("/api.v4/route.php", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("1", query["recompute_directions"]);
                Assert.True(JToken.DeepEquals(Parse("{\"parameters\":{\"member_id\":9007199254740993}}"),
                    Parse(transport.Body)));
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallingContext()
        {
            Exception failure = null;
            var context = new NonPumpingContext();
            var thread = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(context);
                try
                {
                    using (var transport = new GeometryTransport("{}"))
                    {
                        Assert.Empty(Invoke(transport.Manager, 2, RouteId, new JObject(), out var error));
                        Assert.Empty(error);
                        AssertPost(transport, 2);
                    }
                }
                catch (Exception exception) { failure = exception; }
            }) { IsBackground = true };
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "The request did not complete.");
            Assert.Null(failure);
            Assert.Equal(0, context.PostCount);
        }

        private static JObject Invoke(Route4MeManager manager, int mode, string routeId, JObject document,
            out string error)
        {
            switch (mode)
            {
                case 0: return manager.GetRoutePathPointsViaPost(routeId, document, out error);
                case 1: return manager.GetRouteCompressedPathPointsViaPost(routeId, document, out error);
                case 2: return manager.GetRouteDirectionsViaPost(routeId, document, out error);
                default: throw new ArgumentOutOfRangeException(nameof(mode));
            }
        }

        private static JToken Parse(string json) => JsonConvert.DeserializeObject<JToken>(json,
            new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            });

        private static void AssertPost(GeometryTransport transport, int mode, string routeId = RouteId,
            string key = Key)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(0, transport.AcquireCount);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https://api.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api.v4/route.php", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("application/json", transport.Accept);
            Assert.True(transport.Cancellable);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(mode == 1 ? 4 : 3, query.Count);
            Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
            Assert.Equal(routeId, Assert.Single(query.GetValues("route_id")));
            Assert.Equal(mode == 2 ? "1" : null, query["directions"]);
            Assert.Equal(mode == 2 ? null : "Points", query["route_path_output"]);
            Assert.Equal(mode == 1 ? "true" : null, query["compress_path_points"]);
            Assert.Null(query["recompute_directions"]);
        }

        private static void AssertDisposed(GeometryTransport transport)
        {
            Assert.Throws<ObjectDisposedException>(() => transport.RequestContent.ReadAsStringAsync()
                .GetAwaiter().GetResult());
            Assert.Throws<ObjectDisposedException>(() => transport.ResponseContent.ReadAsStringAsync()
                .GetAwaiter().GetResult());
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public int PostCount;
            public override void Post(SendOrPostCallback callback, object state) => Interlocked.Increment(ref PostCount);
        }

        private sealed class GeometryTransport : IDisposable
        {
            private readonly string responseJson;
            private readonly int status;
            private readonly bool stringContent;
            private HttpResponseMessage response;
            public GeometryTransport(string responseJson, int status = 200, bool stringContent = false, string key = Key)
            {
                this.responseJson = responseJson;
                this.status = status;
                this.stringContent = stringContent;
                Client = HttpClientHolderManager.CreateHttpClient("https://api.route4me.com", new Handler(this));
                Manager = new Route4MeManager(Acquire, Client, key);
            }
            public Route4MeManager Manager { get; }
            public HttpClient Client { get; }
            public int RequestCount { get; private set; }
            public int AcquireCount { get; private set; }
            public Uri Uri { get; private set; }
            public HttpMethod Method { get; private set; }
            public string Body { get; private set; }
            public string ContentType { get; private set; }
            public string Accept { get; private set; }
            public bool Cancellable { get; private set; }
            public bool NoContent { get; set; }
            public Exception Failure { get; set; }
            public HttpContent RequestContent { get; private set; }
            public HttpContent ResponseContent { get; private set; }
            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Assert.Equal("https://api.route4me.com", authority);
                return new HttpClientHolder(Client, "offline-geometry.invalid");
            }
            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                RequestContent = request.Content;
                ContentType = request.Content?.Headers.ContentType?.ToString();
                Accept = request.Headers.Accept.ToString();
                Cancellable = token.CanBeCanceled;
                Body = request.Content == null ? null :
                    await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                await Task.Yield();
                if (Failure != null) throw Failure;
                ResponseContent = NoContent ? null : stringContent
                    ? (HttpContent)new StringContent(responseJson)
                    : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(responseJson)));
                response = new HttpResponseMessage((HttpStatusCode)status) { Content = ResponseContent };
                if (status >= 300 && status < 400)
                    response.Headers.Location = new Uri("https://offline.invalid/not-requested");
                return response;
            }
            public void Dispose()
            {
                response?.Dispose();
                Client.Dispose();
            }
            private sealed class Handler : HttpMessageHandler
            {
                private readonly GeometryTransport owner;
                public Handler(GeometryTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
