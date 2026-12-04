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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteScheduleReplaceTests
    {
        private const string RouteId = "11111111111111111111111111111111";
        private const string ReplacementPath = "/modules/api/v5.0/recurring-routes/route-schedules/replace/";
        private const string ScheduleJson = "{\"enabled\":false,\"mode\":\"daily\",\"daily\":{\"every\":2}," +
            "\"from\":\"2030-01-01\",\"timestamp\":1893456000}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("tr-TR")]
        public void PreservesPublishedStringScheduleAndFullResponse(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var replacement = new JObject
                {
                    ["schedule_uid"] = "fixture-schedule",
                    ["member_id"] = 9007199254740993L,
                    ["vehicle_id"] = "fixture-vehicle",
                    ["name"] = "Fixture café 日本語",
                    ["schedule_blacklist"] = new JArray("2030-01-03", "2030-01-05"),
                    ["schedule"] = ScheduleJson,
                    ["timezone"] = "America/New_York",
                    ["advance_interval"] = 86400,
                    ["advance_schedule_interval_days"] = 0,
                    ["future"] = new JObject
                    {
                        ["ratio"] = 0.1234567890123456789012345678m,
                        ["at"] = "2030-01-01T10:15:30+02:00",
                        ["values"] = new JArray(false, 0, JValue.CreateNull(), new JObject(), new JArray())
                    }
                };
                var parent = new JObject { ["replacement"] = replacement };
                var original = parent.DeepClone();
                var originalSchedule = replacement["schedule"];
                const string payload = "{\"data\":[{\"route_id\":\"fixture-route\",\"route_name\":\"Fixture route\"," +
                    "\"schedule_uid\":\"fixture-schedule\",\"member_id\":9007199254740993,\"vehicle_id\":null," +
                    "\"schedule\":{\"name\":\"Fixture schedule\",\"root_member_id\":9007199254740993," +
                    "\"schedule_uid\":\"fixture-schedule\",\"advance_interval\":0,\"advance_schedule_interval_days\":1," +
                    "\"schedule_blacklist\":[],\"timezone\":\"America/New_York\",\"schedule\":[{\"enabled\":false}]}}]," +
                    "\"future\":{\"at\":\"2030-01-01T10:15:30+02:00\",\"ratio\":0.1234567890123456789012345678," +
                    "\"values\":[false,0,null,{},[]]}}";
                using (var transport = new ReplacementTransport(payload))
                {
                    var result = transport.Manager.ReplaceRouteSchedule(RouteId, replacement, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                    Assert.Equal(9007199254740993L, (long)result["data"][0]["member_id"]);
                    Assert.Equal(JTokenType.Null, result["data"][0]["vehicle_id"].Type);
                    Assert.False((bool)result["data"][0]["schedule"]["schedule"][0]["enabled"]);
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["ratio"]);
                    var sent = Assert.IsType<JObject>(ParseJson(transport.Body));
                    Assert.True(JToken.DeepEquals(replacement, sent));
                    Assert.Equal(JTokenType.String, sent["schedule"].Type);
                    Assert.Equal(ScheduleJson, (string)sent["schedule"]);
                    Assert.Equal(9007199254740993L, (long)sent["member_id"]);
                    Assert.Equal(0, (int)sent["advance_schedule_interval_days"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)sent["future"]["ratio"]);
                    Assert.True(JToken.DeepEquals(original, parent));
                    Assert.Same(parent.Property("replacement"), replacement.Parent);
                    Assert.Same(originalSchedule, replacement["schedule"]);
                    AssertReplacementRequest(transport, RouteId);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("opaque-route")]
        [InlineData("route /?#+ café 日本語")]
        [InlineData("route%2Fpart")]
        public void EncodesTheRouteIdAsOnePathSegment(string routeId)
        {
            using (var transport = new ReplacementTransport("{}"))
            {
                Assert.NotNull(transport.Manager.ReplaceRouteSchedule(routeId, new JObject(), out var error));
                Assert.Null(error);
                AssertReplacementRequest(transport, routeId);
                Assert.DoesNotContain("/", transport.Uri.AbsolutePath.Substring(ReplacementPath.Length));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentRouteIdsBeforeTransport(string routeId)
        {
            using (var transport = new ReplacementTransport("{}"))
            {
                Assert.Null(transport.Manager.ReplaceRouteSchedule(routeId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Contains("route ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void RejectsNullPayloadBeforeTransport()
        {
            using (var transport = new ReplacementTransport("{}"))
            {
                Assert.Null(transport.Manager.ReplaceRouteSchedule(RouteId, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("replacement", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"schedule_uid\":null,\"member_id\":0,\"vehicle_id\":\"\",\"name\":\"\"}")]
        [InlineData("{\"schedule_blacklist\":[],\"schedule\":null,\"advance_interval\":0,\"future\":false}")]
        public void KeepsOmissionAndExplicitValuesWithoutAddingDefaults(string payload)
        {
            var replacement = (JObject)ParseJson(payload);
            var original = replacement.DeepClone();
            using (var transport = new ReplacementTransport("{}"))
            {
                Assert.NotNull(transport.Manager.ReplaceRouteSchedule(RouteId, replacement, out var error));
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(original, ParseJson(transport.Body)));
                Assert.True(JToken.DeepEquals(original, replacement));
                AssertReplacementRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(204, "")]
        [InlineData(202, "null")]
        [InlineData(200, "{}")]
        [InlineData(200, " \t\r\n")]
        public void EmptySuccessfulResponsesDoNotInventData(int status, string payload)
        {
            using (var transport = new ReplacementTransport(payload, status: status))
            {
                var result = transport.Manager.ReplaceRouteSchedule(RouteId, new JObject(), out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertReplacementRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("{\"data\":]}")]
        [InlineData("[]")]
        [InlineData("42")]
        public void InvalidJsonUsesTheExistingErrorShape(string payload)
        {
            using (var transport = new ReplacementTransport(payload))
            {
                Assert.Null(transport.Manager.ReplaceRouteSchedule(RouteId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertReplacementRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData(406, true)]
        [InlineData(406, false)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresKeepStructuredAndRawErrorConventions(int status, bool streamContent)
        {
            var payload = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"schedule_uid\":[\"Fixture rejected\"]}}"
                : "{\"error\":\"Fixture failure\"}";
            var replacement = new JObject { ["schedule"] = ScheduleJson };
            var original = replacement.DeepClone();
            using (var transport = new ReplacementTransport(payload, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.ReplaceRouteSchedule(RouteId, replacement, out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["schedule_uid"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                Assert.True(JToken.DeepEquals(original, replacement));
                Assert.True(JToken.DeepEquals(original, ParseJson(transport.Body)));
                AssertReplacementRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new ReplacementTransport("{}", failure))
            {
                Assert.Null(transport.Manager.ReplaceRouteSchedule(RouteId, new JObject(), out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertReplacementRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("assignment")]
        [InlineData("definition")]
        [InlineData("copies")]
        public void ExistingScheduleReadsKeepTheirDistinctContracts(string operation)
        {
            var payload = operation == "copies"
                ? "{\"parent_route_id\":\"fixture-route\",\"scheduled_routes\":[]}"
                : "{\"data\":[{\"schedule_uid\":\"fixture-schedule\"}]}";
            using (var transport = new ReplacementTransport(payload))
            {
                ResultResponse error;
                JObject result;
                string path;
                if (operation == "copies")
                {
                    result = transport.Manager.GetRouteScheduleCopies(RouteId, "fixture-schedule", "2030-01-01", out error);
                    path = "/modules/api/v5.0/recurring-routes/scheduled-routes/get-copies";
                    Assert.Equal(HttpMethod.Post, transport.Method);
                    Assert.True(transport.HasContent);
                    var body = ParseJson(transport.Body);
                    Assert.Equal(RouteId, (string)body["route_id"]);
                    Assert.Equal("fixture-schedule", (string)body["schedule_id"]);
                    Assert.Equal("2030-01-01", (string)body["route_date"]);
                    Assert.Null(body["schedule_uid"]);
                }
                else
                {
                    result = operation == "assignment"
                        ? transport.Manager.GetRouteSchedule(RouteId, out error)
                        : transport.Manager.GetSchedule(RouteId, out error);
                    path = "/modules/api/v5.0/recurring-routes/" +
                        (operation == "assignment" ? "route-schedules/" : "schedules/") + RouteId;
                    Assert.Equal(HttpMethod.Get, transport.Method);
                    Assert.False(transport.HasContent);
                }
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal(path, transport.Uri.AbsolutePath);
                AssertCommonRequest(transport);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertReplacementRequest(ReplacementTransport transport, string routeId)
        {
            AssertCommonRequest(transport);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal(ReplacementPath + Uri.EscapeDataString(routeId), transport.Uri.AbsolutePath);
            Assert.True(transport.HasContent);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.CharSet);
        }

        private static void AssertCommonRequest(ReplacementTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Null(query["schedule_uid"]);
            Assert.Null(query["route_id"]);
        }

        private sealed class ReplacementTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly int status;
            private readonly bool streamContent;
            private HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasContent;
            internal string Body;
            internal string ContentType;
            internal string CharSet;

            internal ReplacementTransport(string payload, string failure = null, int status = 200, bool streamContent = true)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                this.streamContent = streamContent;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-route-schedule-replace.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasContent = request.Content != null;
                if (HasContent)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType?.MediaType;
                    CharSet = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage((HttpStatusCode)status);
                if (streamContent) response.Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)));
                else response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); client?.Dispose(); }
                base.Dispose(disposing);
            }
        }
    }
}
