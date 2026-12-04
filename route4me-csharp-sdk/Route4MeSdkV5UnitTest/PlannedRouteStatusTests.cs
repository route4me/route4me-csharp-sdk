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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class PlannedRouteStatusTests
    {
        private const string RouteId = "11111111111111111111111111111111";
        private const string OtherRouteId = "22222222222222222222222222222222";
        private const string PlannedPath = "/modules/api/v5.0/route-status/planned";
        private const string FullPayload = "{\"data\":[{\"route_id\":\"" + RouteId + "\"," +
            "\"optimization_problem_id\":\"optimization-123\",\"status\":\"planned\",\"lat\":0,\"lng\":-85.202452," +
            "\"planned_at\":9007199254740993,\"started_at\":null,\"paused_at\":0,\"completed_at\":4102444800},{" +
            "\"route_id\":\"" + OtherRouteId + "\",\"status\":\"planned\",\"lat\":null,\"lng\":null}]}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PostsOnlyRouteIdsAndReadsTheTypedStatusCollection(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var ids = new[] { RouteId, OtherRouteId };
                using (var transport = new PlannedTransport(FullPayload))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var result = manager.SetPlannedRouteStatus(ids, out var error);
                    Assert.Null(error);
                    Assert.Equal(2, result.Data.Length);
                    var first = result.Data[0];
                    Assert.Equal(RouteId, first.RouteId);
                    Assert.Equal("optimization-123", first.OptimizationProblemId);
                    Assert.Equal("planned", first.Status);
                    Assert.Equal(0d, first.Latitude);
                    Assert.Equal(-85.202452d, first.Longitude);
                    Assert.Equal(9007199254740993L, first.PlannedAt);
                    Assert.Null(first.StartedAt);
                    Assert.Equal(0L, first.PausedAt);
                    Assert.Equal(4102444800L, first.CompletedAt);
                    Assert.Equal(OtherRouteId, result.Data[1].RouteId);
                    Assert.Equal("planned", result.Data[1].Status);
                    Assert.Null(result.Data[1].Latitude);
                    Assert.Null(result.Data[1].Longitude);
                    Assert.Null(result.Data[1].PlannedAt);
                    Assert.Equal(new[] { RouteId, OtherRouteId }, ids);
                    AssertPost(transport, ids);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void PreservesIdValuesOrderAndDuplicatesWithoutMutatingTheInput()
        {
            var ids = new[] { " route /?\"日本語 ", RouteId, RouteId, null, "" };
            var original = (string[])ids.Clone();
            using (var transport = new PlannedTransport("{\"data\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.SetPlannedRouteStatus(ids, out var error));
                Assert.Null(error);
                Assert.Equal(original, ids);
                AssertPost(transport, original);
            }
        }

        [Fact]
        public void SendsAnExplicitEmptyArrayForApiValidation()
        {
            using (var transport = new PlannedTransport("{\"data\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.SetPlannedRouteStatus(Array.Empty<string>(), out var error);
                Assert.Null(error);
                Assert.Empty(result.Data);
                AssertPost(transport, Array.Empty<string>());
            }
        }

        [Fact]
        public void RejectsANullArrayBeforeTransport()
        {
            using (var transport = new PlannedTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.SetPlannedRouteStatus(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("routeIds", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":null}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("null")]
        public void PreservesMissingNullAndEmptyCollectionResponses(string payload)
        {
            using (var transport = new PlannedTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.SetPlannedRouteStatus(new[] { RouteId }, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else if (payload == "{\"data\":[]}") Assert.Empty(result.Data);
                else Assert.Null(result.Data);
                AssertPost(transport, new[] { RouteId });
            }
        }

        [Fact]
        public void PreservesNullRowsMissingFieldsAndFutureStatusStrings()
        {
            using (var transport = new PlannedTransport("{\"data\":[null,{}, {\"status\":\"future-status\"}]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.SetPlannedRouteStatus(new[] { RouteId }, out var error);
                Assert.Null(error);
                Assert.Equal(3, result.Data.Length);
                Assert.Null(result.Data[0]);
                Assert.Null(result.Data[1].RouteId);
                Assert.Null(result.Data[1].Status);
                Assert.Null(result.Data[1].Latitude);
                Assert.Null(result.Data[1].PlannedAt);
                Assert.Equal("future-status", result.Data[2].Status);
                AssertPost(transport, new[] { RouteId });
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CollectionModelRoundTripsWithBothSdkSerializers(bool useNewtonsoft)
        {
            var original = new PlannedRouteStatusResponse
            {
                Data = new[]
                {
                    new RouteStatusResponse
                    {
                        RouteId = RouteId, OptimizationProblemId = "optimization-123", Status = "planned",
                        Latitude = 0, Longitude = -180, PlannedAt = 9007199254740993L, StartedAt = 0
                    },
                    null
                }
            };
            var json = useNewtonsoft ? R4MeUtils.SerializeObjectToJson(original, true) : R4MeUtils.SerializeObjectToJson(original);
            var wire = JObject.Parse(json);
            Assert.Equal(JTokenType.Array, wire["data"].Type);
            Assert.Equal(RouteId, (string)wire["data"][0]["route_id"]);
            Assert.Equal(9007199254740993L, (long)wire["data"][0]["planned_at"]);
            Assert.Equal(JTokenType.Null, wire["data"][1].Type);
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var copy = useNewtonsoft ? stream.ReadObjectNew<PlannedRouteStatusResponse>() : stream.ReadObject<PlannedRouteStatusResponse>();
                Assert.Equal(2, copy.Data.Length);
                Assert.Null(copy.Data[1]);
                Assert.Equal(RouteId, copy.Data[0].RouteId);
                Assert.Equal("optimization-123", copy.Data[0].OptimizationProblemId);
                Assert.Equal("planned", copy.Data[0].Status);
                Assert.Equal(0d, copy.Data[0].Latitude);
                Assert.Equal(-180d, copy.Data[0].Longitude);
                Assert.Equal(9007199254740993L, copy.Data[0].PlannedAt);
                Assert.Equal(0L, copy.Data[0].StartedAt);
                Assert.Null(copy.Data[0].PausedAt);
            }
        }

        [Theory]
        [InlineData(403, true)]
        [InlineData(406, false)]
        [InlineData(500, false)]
        public void HttpFailuresPreserveExistingParsedAndRawErrors(int status, bool stringContent)
        {
            var payload = "{\"status\":false,\"code\":" + status + ",\"messages\":{\"route_ids\":[\"Fixture rejected\"]}}";
            using (var transport = new PlannedTransport(payload, status: (HttpStatusCode)status, stringContent: stringContent))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.SetPlannedRouteStatus(new[] { RouteId }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (stringContent) Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    Assert.Equal(status, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["route_ids"]));
                }
                AssertPost(transport, new[] { RouteId });
            }
        }

        [Theory]
        [InlineData("transport", "{}")]
        [InlineData("canceled", "{}")]
        [InlineData("malformed", "{")]
        [InlineData("wrong-envelope", "[]")]
        [InlineData("wrong-data", "{\"data\":{}}")]
        public void TransportAndParsingFailuresReturnErrors(string failure, string payload)
        {
            using (var transport = new PlannedTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.SetPlannedRouteStatus(new[] { RouteId }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertPost(transport, new[] { RouteId });
            }
        }

        [Fact]
        public void ExistingStatusLookupKeepsItsGetPathAndTypedResponse()
        {
            using (var transport = new PlannedTransport("{\"route_id\":\"" + RouteId + "\",\"status\":\"planned\"}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetRouteStatus(RouteId, out var error);
                Assert.Null(error);
                Assert.Equal(RouteId, result.RouteId);
                Assert.Equal("planned", result.Status);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/route-status/" + RouteId, transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                Assert.Null(transport.ContentType);
            }
        }

        private static void AssertPost(PlannedTransport transport, string[] ids)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(PlannedPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            var body = JObject.Parse(transport.Body);
            Assert.Equal(1, body.Count);
            var sentIds = Assert.IsType<JArray>(body["route_ids"]);
            Assert.Equal(ids.Length, sentIds.Count);
            for (var index = 0; index < ids.Length; index++)
            {
                if (ids[index] == null) Assert.Equal(JTokenType.Null, sentIds[index].Type);
                else
                {
                    Assert.Equal(JTokenType.String, sentIds[index].Type);
                    Assert.Equal(ids[index], (string)sentIds[index]);
                }
            }
        }

        private sealed class PlannedTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly HttpStatusCode status;
            private readonly bool stringContent;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;

            internal PlannedTransport(string payload, string failure = null, HttpStatusCode status = HttpStatusCode.OK,
                bool stringContent = false)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                this.stringContent = stringContent;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-planned-route-status.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(status)
                {
                    Content = stringContent ? (HttpContent)new StringContent(payload)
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
