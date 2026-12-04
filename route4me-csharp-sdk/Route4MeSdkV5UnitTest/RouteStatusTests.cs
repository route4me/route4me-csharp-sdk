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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteStatusTests
    {
        private const string StatusPath = "/modules/api/v5.0/route-status/";
        private const string FullPayload = "{\"route_id\":\"route-123\",\"optimization_problem_id\":\"optimization-456\"," +
            "\"status\":\"started\",\"lat\":-33.8688,\"lng\":151.2093,\"planned_at\":4102444800," +
            "\"started_at\":9007199254740993,\"paused_at\":0,\"completed_at\":null}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("tr-TR")]
        public void RetrievesTypedStatusWithoutCultureOrIntegerLoss(string culture)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new StatusTransport(FullPayload))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var status = manager.GetRouteStatus("route-123", out var error);

                    Assert.Null(error);
                    Assert.NotNull(status);
                    Assert.Equal("route-123", status.RouteId);
                    Assert.Equal("optimization-456", status.OptimizationProblemId);
                    Assert.Equal("started", status.Status);
                    Assert.Equal(-33.8688, status.Latitude);
                    Assert.Equal(151.2093, status.Longitude);
                    Assert.Equal(4102444800L, status.PlannedAt);
                    Assert.Equal(9007199254740993L, status.StartedAt);
                    Assert.Equal(0L, status.PausedAt);
                    Assert.Null(status.CompletedAt);
                    AssertRequest(transport, "route-123");
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("planned")]
        [InlineData("started")]
        [InlineData("paused")]
        [InlineData("completed")]
        [InlineData("future-server-status")]
        public void KeepsStatusValuesAsStrings(string value)
        {
            using (var transport = new StatusTransport(new JObject { ["status"] = value }.ToString()))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var status = manager.GetRouteStatus("route-123", out var error);

                Assert.Null(error);
                Assert.Equal(value, status.Status);
                AssertRequest(transport, "route-123");
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"route_id\":null,\"optimization_problem_id\":null,\"status\":null,\"lat\":null,\"lng\":null," +
            "\"planned_at\":null,\"started_at\":null,\"paused_at\":null,\"completed_at\":null}")]
        [InlineData("null")]
        public void PreservesMissingAndNullValues(string payload)
        {
            using (var transport = new StatusTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var status = manager.GetRouteStatus("route-123", out var error);

                Assert.Null(error);
                if (payload == "null") Assert.Null(status);
                else
                {
                    Assert.NotNull(status);
                    Assert.Null(status.RouteId);
                    Assert.Null(status.OptimizationProblemId);
                    Assert.Null(status.Status);
                    Assert.Null(status.Latitude);
                    Assert.Null(status.Longitude);
                    Assert.Null(status.PlannedAt);
                    Assert.Null(status.StartedAt);
                    Assert.Null(status.PausedAt);
                    Assert.Null(status.CompletedAt);
                }
                AssertRequest(transport, "route-123");
            }
        }

        [Theory]
        [InlineData(-90.0, -180.0)]
        [InlineData(0.0, 0.0)]
        [InlineData(90.0, 180.0)]
        public void PreservesValidCoordinateBoundaries(double latitude, double longitude)
        {
            var payload = new JObject { ["lat"] = latitude, ["lng"] = longitude }.ToString();
            using (var transport = new StatusTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var status = manager.GetRouteStatus("route-123", out var error);

                Assert.Null(error);
                Assert.Equal(latitude, status.Latitude);
                Assert.Equal(longitude, status.Longitude);
                AssertRequest(transport, "route-123");
            }
        }

        [Fact]
        public void EncodesRouteIdAsOnePathSegment()
        {
            using (var transport = new StatusTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var status = manager.GetRouteStatus("route /?#+%&=\u65e5\u672c\u8a9e", out var error);

                Assert.NotNull(status);
                Assert.Null(error);
                AssertRequest(transport, "route%20%2F%3F%23%2B%25%26%3D%E6%97%A5%E6%9C%AC%E8%AA%9E");
                Assert.Equal(string.Empty, transport.Uri.Fragment);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentIdsBeforeTransport(string routeId)
        {
            using (var transport = new StatusTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetRouteStatus(routeId, out var error));

                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("route ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("invalid-json")]
        [InlineData("wrong-shape")]
        [InlineData("invalid-timestamp")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "invalid-json" ? "{" :
                failure == "wrong-shape" ? "[]" :
                failure == "invalid-timestamp" ? "{\"planned_at\":\"invalid\"}" : "{}";
            using (var transport = new StatusTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetRouteStatus("route-123", out var error));

                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("404", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, "route-123");
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ModelRoundTripsWithBothSdkSerializers(bool useNewtonsoft)
        {
            var original = new RouteStatusResponse
            {
                RouteId = "route-123",
                OptimizationProblemId = "optimization-456",
                Status = "future-server-status",
                Latitude = 0,
                Longitude = -180,
                PlannedAt = 4102444800L,
                StartedAt = 9007199254740993L,
                PausedAt = 0,
                CompletedAt = null
            };
            var json = useNewtonsoft
                ? R4MeUtils.SerializeObjectToJson(original, true)
                : R4MeUtils.SerializeObjectToJson(original);
            var wire = JObject.Parse(json);
            Assert.Equal("route-123", (string)wire["route_id"]);
            Assert.Equal("optimization-456", (string)wire["optimization_problem_id"]);
            Assert.Equal("future-server-status", (string)wire["status"]);
            Assert.Equal(0.0, (double)wire["lat"]);
            Assert.Equal(-180.0, (double)wire["lng"]);
            Assert.Equal(JTokenType.Integer, wire["started_at"].Type);
            Assert.Equal(9007199254740993L, (long)wire["started_at"]);
            Assert.Equal(0L, (long)wire["paused_at"]);
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var copy = useNewtonsoft ? stream.ReadObjectNew<RouteStatusResponse>() : stream.ReadObject<RouteStatusResponse>();
                Assert.Equal(original.RouteId, copy.RouteId);
                Assert.Equal(original.OptimizationProblemId, copy.OptimizationProblemId);
                Assert.Equal(original.Status, copy.Status);
                Assert.Equal(original.Latitude, copy.Latitude);
                Assert.Equal(original.Longitude, copy.Longitude);
                Assert.Equal(original.PlannedAt, copy.PlannedAt);
                Assert.Equal(original.StartedAt, copy.StartedAt);
                Assert.Equal(original.PausedAt, copy.PausedAt);
                Assert.Null(copy.CompletedAt);
            }
        }

        [Theory]
        [InlineData(9007199254740993L, 38.251698, -85.757308)]
        [InlineData(0L, 0.0, 0.0)]
        [InlineData(null, -33.8688, 151.2093)]
        public void UpdatesStatusWithFourJsonFields(long? timestamp, double latitude, double longitude)
        {
            using (var transport = new StatusTransport(FullPayload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var update = new RouteStatusUpdateRequest
                {
                    Status = "started",
                    Latitude = latitude,
                    Longitude = longitude,
                    EventTimestamp = timestamp
                };
                var status = manager.UpdateRouteStatus("route /?#+%&=日本語", update, out var error);

                Assert.Null(error);
                Assert.Equal("started", status.Status);
                Assert.Equal(9007199254740993L, status.StartedAt);
                Assert.Equal(timestamp, update.EventTimestamp);
                AssertRequest(transport, "route%20%2F%3F%23%2B%25%26%3D%E6%97%A5%E6%9C%AC%E8%AA%9E", HttpMethod.Post);
                Assert.Equal("application/json", transport.MediaType);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(4, body.Count);
                Assert.Equal("started", (string)body["status"]);
                Assert.Equal(latitude, (double)body["lat"]);
                Assert.Equal(longitude, (double)body["lng"]);
                if (timestamp.HasValue) Assert.Equal(timestamp.Value, (long)body["event_timestamp"]);
                else Assert.Equal(JTokenType.Null, body["event_timestamp"].Type);
            }
        }

        [Theory]
        [InlineData("route-123", "route-123/rollback")]
        [InlineData("route /?#+%&=日本語", "route%20%2F%3F%23%2B%25%26%3D%E6%97%A5%E6%9C%AC%E8%AA%9E/rollback")]
        public void RollsBackThroughBodylessIdRoute(string id, string path)
        {
            using (var transport = new StatusTransport("{\"route_id\":\"route-123\",\"status\":\"planned\"}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var status = manager.RollbackRouteStatus(id, out var error);

                Assert.Null(error);
                Assert.Equal("route-123", status.RouteId);
                Assert.Equal("planned", status.Status);
                Assert.Null(status.StartedAt);
                AssertRequest(transport, path);
                Assert.Null(transport.Body);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void UpdateAndRollbackRejectTheSameInvalidIds(string id)
        {
            using (var transport = new StatusTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateRouteStatus(id, new RouteStatusUpdateRequest { Status = "started" }, out var updateError));
                Assert.Null(manager.RollbackRouteStatus(id, out var rollbackError));

                Assert.False(updateError.Status);
                Assert.False(rollbackError.Status);
                Assert.Contains("route ID", Assert.Single(updateError.Messages["Error"]));
                Assert.Equal(Assert.Single(updateError.Messages["Error"]), Assert.Single(rollbackError.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("missing", 0.0, 0.0)]
        [InlineData(" ", 0.0, 0.0)]
        [InlineData(null, 0.0, 0.0)]
        [InlineData("started", double.NaN, 0.0)]
        [InlineData("started", 0.0, double.PositiveInfinity)]
        public void InvalidUpdatesNeverAcquireTransport(string status, double latitude, double longitude)
        {
            var update = status == "missing"
                ? null
                : new RouteStatusUpdateRequest { Status = status, Latitude = latitude, Longitude = longitude };
            using (var transport = new StatusTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateRouteStatus("route-123", update, out var error));

                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.Contains(status == "started" ? "finite" : "status", message);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(false, "write-http")]
        [InlineData(false, "invalid-json")]
        [InlineData(false, "transport")]
        [InlineData(false, "canceled")]
        [InlineData(true, "http")]
        [InlineData(true, "invalid-json")]
        [InlineData(true, "transport")]
        [InlineData(true, "canceled")]
        public void MutationsReturnExistingErrorDetails(bool rollback, string failure)
        {
            var response = failure == "invalid-json" ? "{" : "{\"message\":\"Fixture rejected\"}";
            using (var transport = new StatusTransport(response, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                ResultResponse error;
                var status = rollback
                    ? manager.RollbackRouteStatus("route-123", out error)
                    : manager.UpdateRouteStatus("route-123", new RouteStatusUpdateRequest { Status = "started" }, out error);

                Assert.Null(status);
                Assert.False(error.Status);
                if (failure == "write-http") Assert.Equal(response, Assert.Single(error.Messages["ErrorMessageContent"]));
                else Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertRequest(transport, rollback ? "route-123/rollback" : "route-123",
                    rollback ? HttpMethod.Get : HttpMethod.Post);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MutationsPreserveJsonNull(bool rollback)
        {
            using (var transport = new StatusTransport("null"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                ResultResponse error;
                var status = rollback
                    ? manager.RollbackRouteStatus("route-123", out error)
                    : manager.UpdateRouteStatus("route-123", new RouteStatusUpdateRequest { Status = "started" }, out error);

                Assert.Null(status);
                Assert.Null(error);
                AssertRequest(transport, rollback ? "route-123/rollback" : "route-123",
                    rollback ? HttpMethod.Get : HttpMethod.Post);
            }
        }

        private static void AssertRequest(StatusTransport transport, string encodedRouteId, HttpMethod method = null)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            var expectedMethod = method ?? HttpMethod.Get;
            Assert.Equal(expectedMethod, transport.Method);
            Assert.Equal(StatusPath + encodedRouteId, transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(expectedMethod == HttpMethod.Post, transport.HasBody);
        }

        private sealed class StatusTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int AcquireCount { get; private set; }
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public bool HasBody { get; private set; }
            public string MediaType { get; private set; }
            public string Body { get; private set; }

            public StatusTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            public HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (HasBody)
                {
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
                if (failure == "transport")
                    throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                var statusCode = failure == "write-http" ? HttpStatusCode.NotAcceptable
                    : failure == "http" ? HttpStatusCode.NotFound : HttpStatusCode.OK;
                response = new HttpResponseMessage(statusCode)
                {
                    Content = failure == "write-http"
                        ? (HttpContent)new StringContent(payload, Encoding.UTF8, "application/json")
                        : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
