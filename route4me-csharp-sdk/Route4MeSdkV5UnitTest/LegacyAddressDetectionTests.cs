using System;
using System.Globalization;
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
    public class LegacyAddressDetectionTests
    {
        private const string Key = "fixture key +/?&#% 雪";
        private const string RouteId = "route + /?#% 雪";
        private const long DestinationId = 9007199254740993L;

        [Theory]
        [InlineData(200)]
        [InlineData(202)]
        public void MoveRouteAddressesPreservesCallerFieldsAndCompleteReceipt(int status)
        {
            const string input = "{\"addresses\":[{\"route_destination_id\":9007199254740993," +
                "\"sequence_no\":0,\"is_depot\":false},{\"route_destination_id\":9007199254740994," +
                "\"is_depot\":true}],\"additional\":{\"flag\":false,\"null\":null,\"label\":\"雪\"}}";
            const string receipt = "{\"route_id\":\"fixture-route\",\"status\":false," +
                "\"addresses\":[{\"route_destination_id\":9007199254740993,\"is_depot\":false}]," +
                "\"extra\":{\"at\":\"2030-01-01T12:00:00Z\",\"ratio\":0.1234567890123456789012345678,\"item\":null}}";
            using (var transport = new DetectionTransport(receipt, status))
            {
                var changes = JObject.Parse(input);
                var result = transport.Manager.MoveAddressesFromRoute(RouteId, changes, out var error);

                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(JObject.Parse(input), changes));
                Assert.True(JToken.DeepEquals(changes, JObject.Parse(transport.Body)));
                Assert.False((bool)result["status"]);
                Assert.Equal(DestinationId, (long)result["addresses"][0]["route_destination_id"]);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["extra"]["ratio"]);
                Assert.Equal(JTokenType.Null, result["extra"]["item"].Type);
                transport.AssertMoveRequest();
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"addresses\":[]}")]
        public void MoveRouteAddressesPreservesExplicitEmptyInputs(string input)
        {
            using (var transport = new DetectionTransport("{}"))
            {
                Assert.NotNull(transport.Manager.MoveAddressesFromRoute(RouteId, JObject.Parse(input), out var error));
                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(JObject.Parse(input), JObject.Parse(transport.Body)));
                transport.AssertMoveRequest();
            }
        }

        [Theory]
        [InlineData(null, "{}")]
        [InlineData("", "{}")]
        [InlineData(" \t", "{}")]
        [InlineData(RouteId, null)]
        public void MoveRouteAddressesRequiresExplicitRouteAndObject(string routeId, string input)
        {
            using (var transport = new DetectionTransport("{}"))
            {
                var changes = input == null ? null : JObject.Parse(input);
                Assert.Null(transport.Manager.MoveAddressesFromRoute(routeId, changes, out var error));
                Assert.Equal("A route ID and JSON address changes are required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void MoveRouteAddressesRequiresAConfiguredApiKey(string key)
        {
            using (var transport = new DetectionTransport("{}", key: key))
            {
                Assert.Null(transport.Manager.MoveAddressesFromRoute(RouteId, new JObject(), out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("null")]
        public void MoveRouteAddressesRetainsEmptySuccess(string receipt)
        {
            using (var transport = new DetectionTransport(receipt))
            {
                Assert.Null(transport.Manager.MoveAddressesFromRoute(RouteId, new JObject(), out var error));
                Assert.Empty(error);
                transport.AssertMoveRequest();
            }
        }

        [Theory]
        [InlineData("fixture-private", 302, null, "request failed (HTTP 302).")]
        [InlineData("fixture-private", 307, null, "request failed (HTTP 307).")]
        [InlineData("fixture-private", 404, null, "request failed (HTTP 404).")]
        [InlineData("fixture-private", 500, null, "request failed (HTTP 500).")]
        [InlineData("[\"fixture-private\"]", 200, null, "response was not a JSON object.")]
        [InlineData("{\"fixture-private\":]}", 200, null, "response was not a JSON object.")]
        [InlineData(null, 200, "network", "request failed.")]
        [InlineData(null, 200, "timeout", "request was canceled or timed out.")]
        public void MoveRouteAddressesKeepsFailuresFixed(string receipt, int status, string failure, string expected)
        {
            using (var transport = new DetectionTransport(receipt, status, failure: failure))
            {
                Assert.Null(transport.Manager.MoveAddressesFromRoute(RouteId, new JObject(), out var error));
                Assert.Equal("Route address move " + expected, error);
                transport.AssertMoveRequest();
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void SendsOnlyTheSelectedBooleanAndReturnsTheCompleteDestination(bool departed, bool value)
        {
            const string fixture = "{\"route_destination_id\":9007199254740993," +
                "\"is_visited\":false,\"is_departed\":true,\"extra\":{\"at\":\"2030-01-01T12:00:00Z\"," +
                "\"ratio\":0.1234567890123456789012345678,\"list\":[null,false]}}";
            using (var transport = new DetectionTransport(fixture))
            {
                var result = transport.Send(departed, value, out var error);

                Assert.Empty(error);
                Assert.Equal(DestinationId, (long)result["route_destination_id"]);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["extra"]["ratio"]);
                Assert.Equal(JTokenType.Null, result["extra"]["list"][0].Type);
                var property = Assert.Single(JObject.Parse(transport.Body).Properties());
                Assert.Equal(departed ? "is_departed" : "is_visited", property.Name);
                Assert.Equal(JTokenType.Boolean, property.Value.Type);
                Assert.Equal(value, (bool)property.Value);
                transport.AssertRequest();
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null, 42L)]
        [InlineData("", 42L)]
        [InlineData(" \t", 42L)]
        [InlineData(RouteId, 0L)]
        [InlineData(RouteId, -1L)]
        public void RejectsAnUnspecifiedRouteOrInvalidDestination(string routeId, long destinationId)
        {
            using (var transport = new DetectionTransport("{}"))
            {
                Assert.Null(transport.Manager.SetAddressDetectedVisited(routeId, destinationId, true, out var error));
                Assert.Equal("A route ID and positive route destination ID are required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredApiKey(string apiKey)
        {
            using (var transport = new DetectionTransport("{}", key: apiKey))
            {
                Assert.Null(transport.Send(true, false, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false, 302)]
        [InlineData(true, 307)]
        [InlineData(false, 404)]
        [InlineData(true, 406)]
        public void ReportsFixedHttpErrorsWithoutRepeatingTheRequest(bool departed, int status)
        {
            using (var transport = new DetectionTransport("fixture-private", status))
            {
                Assert.Null(transport.Send(departed, true, out var error));
                Assert.Equal("Detected address " + (departed ? "departure" : "visit") + " request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                transport.AssertRequest();
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("null")]
        public void ReturnsNullForSuccessfulRepliesWithoutAnObject(string fixture)
        {
            using (var transport = new DetectionTransport(fixture))
            {
                Assert.Null(transport.Send(false, false, out var error));
                Assert.Empty(error);
                transport.AssertRequest();
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"fixture-private\":]}")]
        public void ReportsInvalidResponseObjects(string fixture)
        {
            using (var transport = new DetectionTransport(fixture))
            {
                Assert.Null(transport.Send(false, false, out var error));
                Assert.Equal("Detected address visit response was not a JSON object.", error);
                transport.AssertRequest();
            }
        }

        [Theory]
        [InlineData("timeout", "Detected address departure request was canceled or timed out.")]
        [InlineData("network", "Detected address departure request failed.")]
        public void ReturnsFixedTransportErrors(string failure, string expected)
        {
            using (var transport = new DetectionTransport(null, failure: failure))
            {
                Assert.Null(transport.Send(true, true, out var error));
                Assert.Equal(expected, error);
                transport.AssertRequest();
            }
        }

        [Fact]
        public void RecomputesOneRouteWithTheExactQueryAndMemberBody()
        {
            const string fixture = "{\"route_id\":\"recomputed\",\"trip_distance\":0.1234567890123456789," +
                "\"future\":{\"date\":\"2030-01-01T12:00:00Z\"}}";
            using (var transport = new DetectionTransport(fixture))
            {
                var result = transport.Manager.RecomputeRouteDirections(RouteId, DestinationId, out var error);

                Assert.Empty(error);
                Assert.Equal("recomputed", (string)result["route_id"]);
                Assert.Equal(0.1234567890123456789m, (decimal)result["trip_distance"]);
                Assert.Equal(JTokenType.String, result["future"]["date"].Type);
                transport.AssertRecomputeRequest();
                var parameters = Assert.Single(JObject.Parse(transport.Body).Properties());
                Assert.Equal("parameters", parameters.Name);
                var member = Assert.Single(Assert.IsType<JObject>(parameters.Value).Properties());
                Assert.Equal("member_id", member.Name);
                Assert.Equal(DestinationId, (long)member.Value);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null, 42L)]
        [InlineData(" \t", 42L)]
        [InlineData(RouteId, 0L)]
        [InlineData(RouteId, -1L)]
        public void ValidatesTheRecomputationRouteAndMember(string routeId, long memberId)
        {
            using (var transport = new DetectionTransport("{}"))
            {
                Assert.Null(transport.Manager.RecomputeRouteDirections(routeId, memberId, out var error));
                Assert.Equal("A route ID and positive member ID are required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Fact]
        public void RecomputationRequiresACredentialBeforeSending()
        {
            using (var transport = new DetectionTransport("{}", key: null))
            {
                Assert.Null(transport.Manager.RecomputeRouteDirections(RouteId, DestinationId, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(307)]
        [InlineData(404)]
        public void RecomputationReturnsAFixedHttpError(int status)
        {
            using (var transport = new DetectionTransport("fixture-private", status))
            {
                Assert.Null(transport.Manager.RecomputeRouteDirections(RouteId, DestinationId, out var error));
                Assert.Equal("Route direction recomputation request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                transport.AssertRecomputeRequest();
            }
        }

        [Fact]
        public void RecomputationRequiresAnObjectResponse()
        {
            using (var transport = new DetectionTransport("[]"))
            {
                Assert.Null(transport.Manager.RecomputeRouteDirections(RouteId, DestinationId, out var error));
                Assert.Equal("Route direction recomputation response was not a JSON object.", error);
                transport.AssertRecomputeRequest();
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RouteDestinationDeletionPreservesTheCompleteReceipt(bool deleted)
        {
            var fixture = "{\"deleted\":" + (deleted ? "true" : "false") +
                ",\"route_destination_id\":9007199254740993,\"extra\":{\"at\":\"2030-01-01T12:00:00Z\"," +
                "\"ratio\":0.1234567890123456789012345678,\"list\":[null,false,0]}}";
            using (var transport = new DetectionTransport(fixture))
            {
                var result = transport.Manager.RemoveRouteDestinationViaRoute(RouteId, DestinationId, out var error);

                Assert.Empty(error);
                Assert.Equal(deleted, (bool)result["deleted"]);
                Assert.Equal(JTokenType.Boolean, result["deleted"].Type);
                Assert.Equal(DestinationId, (long)result["route_destination_id"]);
                Assert.Equal("2030-01-01T12:00:00Z", (string)result["extra"]["at"]);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["extra"]["ratio"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,false,0]"), result["extra"]["list"]));
                transport.AssertDeletionRequest();
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("fr-FR", long.MaxValue)]
        [InlineData("ar-SA", 9007199254740993L)]
        [InlineData("tr-TR", 1L)]
        public void RouteDestinationDeletionUsesInvariantFullWidthIds(string culture, long destinationId)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                using (var transport = new DetectionTransport("{}"))
                {
                    var result = transport.Manager.RemoveRouteDestinationViaRoute(RouteId, destinationId, out var error);
                    Assert.Empty(error);
                    Assert.Empty(result.Properties());
                    transport.AssertDeletionRequest(destinationId);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(null, 42L)]
        [InlineData("", 42L)]
        [InlineData(" \t", 42L)]
        [InlineData(RouteId, 0L)]
        [InlineData(RouteId, -1L)]
        [InlineData(RouteId, long.MinValue)]
        public void RouteDestinationDeletionRequiresBothExplicitTargets(string routeId, long destinationId)
        {
            using (var transport = new DetectionTransport("{}"))
            {
                Assert.Null(transport.Manager.RemoveRouteDestinationViaRoute(routeId, destinationId, out var error));
                Assert.Equal("A route ID and positive route destination ID are required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RouteDestinationDeletionRequiresAConfiguredApiKey(string apiKey)
        {
            using (var transport = new DetectionTransport("{}", key: apiKey))
            {
                Assert.Null(transport.Manager.RemoveRouteDestinationViaRoute(RouteId, DestinationId, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData("fixture%26other%3Dvalue")]
        [InlineData("fixture&other=value+/?#雪")]
        public void RouteDestinationDeletionEncodesTheApiKeyOnce(string apiKey)
        {
            using (var transport = new DetectionTransport("{\"deleted\":false}", key: apiKey))
            {
                var result = transport.Manager.RemoveRouteDestinationViaRoute(RouteId, DestinationId, out var error);
                Assert.Empty(error);
                Assert.False((bool)result["deleted"]);
                transport.AssertDeletionRequest(expectedKey: apiKey);
            }
        }

        [Theory]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(404)]
        [InlineData(500)]
        public void RouteDestinationDeletionReturnsFixedHttpErrorsWithoutRetry(int status)
        {
            using (var transport = new DetectionTransport("fixture-private", status))
            {
                Assert.Null(transport.Manager.RemoveRouteDestinationViaRoute(RouteId, DestinationId, out var error));
                Assert.Equal("Route destination deletion request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                transport.AssertDeletionRequest();
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("null")]
        public void RouteDestinationDeletionDoesNotInventAnEmptySuccessReceipt(string fixture)
        {
            using (var transport = new DetectionTransport(fixture))
            {
                Assert.Null(transport.Manager.RemoveRouteDestinationViaRoute(RouteId, DestinationId, out var error));
                Assert.Empty(error);
                transport.AssertDeletionRequest();
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"fixture-private\":]}")]
        public void RouteDestinationDeletionReturnsFixedParsingErrors(string fixture)
        {
            using (var transport = new DetectionTransport(fixture))
            {
                Assert.Null(transport.Manager.RemoveRouteDestinationViaRoute(RouteId, DestinationId, out var error));
                Assert.Equal("Route destination deletion response was not a JSON object.", error);
                transport.AssertDeletionRequest();
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("timeout", "Route destination deletion request was canceled or timed out.")]
        [InlineData("network", "Route destination deletion request failed.")]
        public void RouteDestinationDeletionReturnsFixedTransportErrors(string failure, string expected)
        {
            using (var transport = new DetectionTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.RemoveRouteDestinationViaRoute(RouteId, DestinationId, out var error));
                Assert.Equal(expected, error);
                transport.AssertDeletionRequest();
            }
        }

        [Fact]
        public void RouteDestinationDeletionCompletesWithANonPumpingCallerContext()
        {
            using (var transport = new DetectionTransport("{\"deleted\":false}", asynchronous: true))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var result = transport.Manager.RemoveRouteDestinationViaRoute(RouteId, DestinationId, out var error);
                        return Tuple.Create(result, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(previous); }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.Empty(task.Result.Item2);
                Assert.False((bool)task.Result.Item1["deleted"]);
                transport.AssertDeletionRequest();
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class DetectionTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string fixture;
            private readonly int status;
            private readonly string failure;
            private readonly bool asynchronous;
            private bool disposed;
            private Uri uri;
            private HttpMethod method;
            private string contentType;
            private string accept;
            private bool hasAuthorization;
            private bool hasCookie;
            private HttpContent requestContent;

            internal DetectionTransport(string fixture, int status = 200, string key = Key, string failure = null,
                bool asynchronous = false)
            {
                this.fixture = fixture;
                this.status = status;
                this.failure = failure;
                this.asynchronous = asynchronous;
                client = HttpClientHolderManager.CreateHttpClient("https://api.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Manager = new Route4MeManager(_ => throw new InvalidOperationException("Unexpected transport."),
                    client, key);
            }

            internal Route4MeManager Manager { get; }
            internal int Calls { get; private set; }
            internal string Body { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal JObject Send(bool departed, bool value, out string error)
            {
                if (departed) return Manager.SetAddressDetectedDeparted(RouteId, DestinationId, value, out error);
                return Manager.SetAddressDetectedVisited(RouteId, DestinationId, value, out error);
            }

            internal void AssertRequest()
            {
                var query = AssertCommonRequest("/api.v4/address.php");
                Assert.Equal(DestinationId.ToString(CultureInfo.InvariantCulture),
                    Assert.Single(query.GetValues("route_destination_id")));
            }

            internal void AssertRecomputeRequest()
            {
                var query = AssertCommonRequest("/api.v4/route.php");
                Assert.Equal("1", Assert.Single(query.GetValues("recompute_directions")));
            }

            internal void AssertMoveRequest()
            {
                AssertCommonRequest("/api.v4/route.php", queryCount: 2);
                Assert.Equal("application/json", accept);
                Assert.False(hasAuthorization);
                Assert.False(hasCookie);
                Assert.Equal(TimeSpan.FromMinutes(30), client.Timeout);
            }

            internal void AssertDeletionRequest(long destinationId = DestinationId, string expectedKey = Key)
            {
                Assert.Equal(1, Calls);
                Assert.Equal(HttpMethod.Delete, method);
                Assert.Equal("https://api.route4me.com", uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal("/api.v4/route.php", uri.AbsolutePath);
                Assert.Empty(uri.Fragment);
                Assert.Equal("application/json", accept);
                Assert.Null(requestContent);
                Assert.Null(contentType);
                Assert.Null(Body);
                Assert.False(hasAuthorization);
                Assert.False(hasCookie);
                Assert.Equal(TimeSpan.FromMinutes(30), client.Timeout);
                var query = HttpUtility.ParseQueryString(uri.Query, Encoding.UTF8);
                Assert.Equal(4, query.Count);
                Assert.Equal(expectedKey, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(RouteId, Assert.Single(query.GetValues("route_id")));
                Assert.Equal(destinationId.ToString(CultureInfo.InvariantCulture),
                    Assert.Single(query.GetValues("route_destination_id")));
                Assert.Equal("json", Assert.Single(query.GetValues("format")));
            }

            private System.Collections.Specialized.NameValueCollection AssertCommonRequest(string path, int queryCount = 3)
            {
                Assert.Equal(1, Calls);
                Assert.Equal(HttpMethod.Put, method);
                Assert.Equal("https://api.route4me.com", uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal(path, uri.AbsolutePath);
                Assert.Empty(uri.Fragment);
                Assert.Equal("application/json", contentType);
                var query = HttpUtility.ParseQueryString(uri.Query, Encoding.UTF8);
                Assert.Equal(queryCount, query.Count);
                Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(RouteId, Assert.Single(query.GetValues("route_id")));
                return query;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                uri = request.RequestUri;
                method = request.Method;
                requestContent = request.Content;
                contentType = request.Content?.Headers.ContentType?.ToString();
                accept = request.Headers.Accept.ToString();
                hasAuthorization = request.Headers.Authorization != null;
                hasCookie = request.Headers.Contains("Cookie");
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (asynchronous) await Task.Yield();
                if (failure == "timeout") throw new OperationCanceledException("fixture-private");
                if (failure == "network") throw new HttpRequestException("fixture-private");

                var response = new HttpResponseMessage((HttpStatusCode)status);
                response.Headers.Location = new Uri("https://example.invalid/unused");
                if (fixture != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(fixture));
                    response.Content = new StreamContent(ResponseStream);
                }
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !disposed)
                {
                    disposed = true;
                    client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
