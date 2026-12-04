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
    public class RouteScheduleCopiesTests
    {
        private const string RouteId = "11111111111111111111111111111111";
        private const string ScheduleId = "22222222222222222222222222222222";
        private const string RouteDate = "2030-01-01";
        private const string CopiesPath = "/modules/api/v5.0/recurring-routes/scheduled-routes/get-copies";
        private const string Payload = "{\"parent_route_id\":\"" + RouteId + "\",\"scheduled_routes\":[" +
            "{\"schedule_uid\":\"" + ScheduleId + "\",\"child_route_id\":\"33333333333333333333333333333333\"," +
            "\"route_date\":\"2030-01-01\",\"future\":{\"enabled\":false,\"count\":0,\"empty\":[],\"object\":{}," +
            "\"member_id\":9007199254740993,\"at\":\"2030-01-01T10:15:30+02:00\"," +
            "\"ratio\":0.1234567890123456789012345678}},null],\"extra\":\"Café 日本語\",\"missing\":null}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void ReadsTheCompleteCopiedRouteResponse(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new CopiesTransport(Payload))
                {
                    var result = transport.Manager.GetRouteScheduleCopies(RouteId, ScheduleId, RouteDate, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(Payload), result));
                    Assert.Equal(RouteId, (string)result["parent_route_id"]);
                    var rows = (JArray)result["scheduled_routes"];
                    Assert.Equal(2, rows.Count);
                    Assert.Equal(ScheduleId, (string)rows[0]["schedule_uid"]);
                    Assert.Equal("33333333333333333333333333333333", (string)rows[0]["child_route_id"]);
                    Assert.Equal(JTokenType.String, rows[0]["route_date"].Type);
                    Assert.Equal(RouteDate, (string)rows[0]["route_date"]);
                    Assert.Equal(JTokenType.Null, rows[1].Type);
                    Assert.False((bool)rows[0]["future"]["enabled"]);
                    Assert.Equal(9007199254740993L, (long)rows[0]["future"]["member_id"]);
                    Assert.Equal(JTokenType.String, rows[0]["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)rows[0]["future"]["ratio"]);
                    AssertRequest(transport, RouteId, ScheduleId, RouteDate);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("route_id")]
        [InlineData("schedule_id")]
        [InlineData("route_date")]
        public void OmitsOnlyUnspecifiedBodyFields(string field)
        {
            var routeId = field == "route_id" ? RouteId : null;
            var scheduleId = field == "schedule_id" ? ScheduleId : null;
            var routeDate = field == "route_date" ? RouteDate : null;
            using (var transport = new CopiesTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetRouteScheduleCopies(routeId, scheduleId, routeDate, out var error));
                Assert.Null(error);
                AssertRequest(transport, routeId, scheduleId, routeDate);
                Assert.Single(JObject.Parse(transport.Body).Properties());
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void KeepsNullOmissionAndExplicitEmptyStringsDistinct(string value)
        {
            using (var transport = new CopiesTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetRouteScheduleCopies(value, value, value, out var error));
                Assert.Null(error);
                AssertRequest(transport, value, value, value);
                if (value == null) Assert.Equal("{}", transport.Body);
                else Assert.Equal(3, JObject.Parse(transport.Body).Count);
            }
        }

        [Fact]
        public void PreservesLiteralIdentifiersAndDatesInTheJsonBody()
        {
            const string routeId = "route /?&=+#\" café 日本語";
            const string scheduleId = "schedule /?&=+#\"";
            const string routeDate = "2030-01-01 +/?&= #";
            using (var transport = new CopiesTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetRouteScheduleCopies(routeId, scheduleId, routeDate, out var error));
                Assert.Null(error);
                AssertRequest(transport, routeId, scheduleId, routeDate);
            }
        }

        [Theory]
        [InlineData("{\"scheduled_routes\":[]}")]
        [InlineData("{\"scheduled_routes\":null}")]
        [InlineData("{\"scheduled_routes\":[null]}")]
        [InlineData("{\"parent_route_id\":null}")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void KeepsEmptyAndNullResponseMeanings(string payload)
        {
            using (var transport = new CopiesTransport(payload))
            {
                var result = transport.Manager.GetRouteScheduleCopies(RouteId, ScheduleId, RouteDate, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertRequest(transport, RouteId, ScheduleId, RouteDate);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("42")]
        [InlineData("\"text\"")]
        [InlineData("false")]
        public void InvalidJsonUsesTheExistingErrorShape(string payload)
        {
            using (var transport = new CopiesTransport(payload))
            {
                Assert.Null(transport.Manager.GetRouteScheduleCopies(RouteId, ScheduleId, RouteDate, out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertRequest(transport, RouteId, ScheduleId, RouteDate);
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
                ? "{\"status\":false,\"code\":406,\"messages\":{\"schedule_id\":[\"Fixture rejected\"]}}"
                : "{\"error\":\"Fixture failure\"}";
            using (var transport = new CopiesTransport(payload, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.GetRouteScheduleCopies(RouteId, ScheduleId, RouteDate, out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["schedule_id"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertRequest(transport, RouteId, ScheduleId, RouteDate);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new CopiesTransport("{}", failure))
            {
                Assert.Null(transport.Manager.GetRouteScheduleCopies(RouteId, ScheduleId, RouteDate, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport, RouteId, ScheduleId, RouteDate);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingScheduleLookupsRemainBodylessGetRequests(bool byScheduleUid)
        {
            const string payload = "{\"data\":[{\"schedule_uid\":\"fixture-schedule\",\"extra\":false}]}";
            using (var transport = new CopiesTransport(payload))
            {
                ResultResponse error;
                var result = byScheduleUid
                    ? transport.Manager.GetSchedule(ScheduleId, out error)
                    : transport.Manager.GetRouteSchedule(RouteId, out error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(byScheduleUid
                    ? "/modules/api/v5.0/recurring-routes/schedules/" + ScheduleId
                    : "/modules/api/v5.0/recurring-routes/route-schedules/" + RouteId, transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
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

        private static void AssertRequest(CopiesTransport transport, string routeId, string scheduleId, string routeDate)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(CopiesPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            var body = JObject.Parse(transport.Body);
            Assert.Equal((routeId != null ? 1 : 0) + (scheduleId != null ? 1 : 0) + (routeDate != null ? 1 : 0), body.Count);
            Assert.Equal(routeId, (string)body["route_id"]);
            Assert.Equal(scheduleId, (string)body["schedule_id"]);
            Assert.Equal(routeDate, (string)body["route_date"]);
            Assert.Null(body["schedule_uid"]);
            Assert.Null(body["api_key"]);
        }

        private sealed class CopiesTransport : HttpMessageHandler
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
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal CopiesTransport(string payload, string failure = null, int status = 200, bool streamContent = true)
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
                return new HttpClientHolder(client, "offline-route-schedule-copies.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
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
