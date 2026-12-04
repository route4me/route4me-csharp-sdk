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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteScheduleReadTests
    {
        private const string RouteId = "11111111111111111111111111111111";
        private const string ScheduleUid = "22222222222222222222222222222222";
        private const string RouteSchedulePath = "/modules/api/v5.0/recurring-routes/route-schedules/";
        private const string Payload = "{\"data\":[{\"route_id\":\"" + RouteId + "\"," +
            "\"route_name\":\"Café deliveries 日本語\",\"schedule_uid\":\"" + ScheduleUid + "\"," +
            "\"member_id\":9007199254740993,\"vehicle_id\":null,\"schedule\":{" +
            "\"name\":\"Weekday delivery\",\"root_member_id\":9223372036854775807," +
            "\"schedule_uid\":\"" + ScheduleUid + "\",\"advance_interval\":0," +
            "\"advance_schedule_interval_days\":null,\"schedule_blacklist\":[\"2026-12-04\"]," +
            "\"timezone\":\"America/New_York\",\"schedule\":[{\"enabled\":false,\"mode\":\"daily\",\"daily\":{\"every\":1}}]," +
            "\"future\":{\"at\":\"2026-12-04T10:15:30+02:00\",\"ratio\":0.1234567890123456789012345678}}," +
            "\"extra\":[null,false,0,[],{}]}],\"unknown\":null}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesRouteAssignmentsAndTheirNestedScheduleDefinitions(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new RouteScheduleTransport(Payload))
                {
                    var result = transport.Manager.GetRouteSchedule(RouteId, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(Payload), result));
                    var row = Assert.Single((JArray)result["data"]);
                    Assert.Equal(RouteId, (string)row["route_id"]);
                    Assert.Equal("Café deliveries 日本語", (string)row["route_name"]);
                    Assert.Equal(ScheduleUid, (string)row["schedule_uid"]);
                    Assert.Equal(9007199254740993L, (long)row["member_id"]);
                    Assert.Equal(JTokenType.Null, row["vehicle_id"].Type);
                    var schedule = (JObject)row["schedule"];
                    Assert.Equal(ScheduleUid, (string)schedule["schedule_uid"]);
                    Assert.Equal(long.MaxValue, (long)schedule["root_member_id"]);
                    Assert.Equal(0, (int)schedule["advance_interval"]);
                    Assert.Equal(JTokenType.Null, schedule["advance_schedule_interval_days"].Type);
                    Assert.False((bool)schedule["schedule"][0]["enabled"]);
                    Assert.Equal(JTokenType.String, schedule["schedule_blacklist"][0].Type);
                    Assert.Equal(JTokenType.String, schedule["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)schedule["future"]["ratio"]);
                    Assert.Null(result["route_id"]);
                    AssertRequest(transport, RouteId);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"schedule\":null}")]
        public void KeepsMissingAndNullNestedScheduleValues(string nested)
        {
            var payload = "{\"data\":[{\"route_id\":\"" + RouteId + "\",\"schedule\":" + nested + "}]}";
            using (var transport = new RouteScheduleTransport(payload))
            {
                var result = transport.Manager.GetRouteSchedule(RouteId, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("opaque-route-id")]
        [InlineData("route /?#+ café 日本語")]
        public void EncodesTheSuppliedRouteIdAsOnePathSegment(string routeId)
        {
            using (var transport = new RouteScheduleTransport("{\"data\":[]}"))
            {
                Assert.NotNull(transport.Manager.GetRouteSchedule(routeId, out var error));
                Assert.Null(error);
                AssertRequest(transport, routeId);
                Assert.Equal(1, transport.Uri.AbsolutePath.Substring(RouteSchedulePath.Length).Split('/').Length);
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
            using (var transport = new RouteScheduleTransport("{}"))
            {
                Assert.Null(transport.Manager.GetRouteSchedule(routeId, out var error));
                Assert.False(error.Status);
                Assert.Contains("route ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null}")]
        [InlineData("{\"data\":[null]}")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void KeepsEmptyAndNullEnvelopeMeanings(string payload)
        {
            using (var transport = new RouteScheduleTransport(payload))
            {
                var result = transport.Manager.GetRouteSchedule(RouteId, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void FailuresUseExistingGetAndParsingErrors(string failure)
        {
            var payload = failure == "array" ? "[]" : failure == "scalar" ? "42" :
                failure == "malformed" ? "{" : "{\"status\":false,\"messages\":{\"route_id\":[\"Fixture rejected\"]}}";
            using (var transport = new RouteScheduleTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetRouteSchedule(RouteId, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "404" || failure == "406") Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport, RouteId);
            }
        }

        [Fact]
        public void ExistingRouteStatusLookupKeepsItsSeparatePathAndResponse()
        {
            using (var transport = new RouteScheduleTransport("{\"route_id\":\"" + RouteId + "\",\"status\":\"started\"}"))
            {
                var status = transport.Manager.GetRouteStatus(RouteId, out var error);
                Assert.Null(error);
                Assert.Equal(RouteId, status.RouteId);
                Assert.Equal("started", status.Status);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/route-status/" + RouteId, transport.Uri.AbsolutePath);
                Assert.False(transport.HasBody);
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

        private static void AssertRequest(RouteScheduleTransport transport, string routeId)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.StartsWith(RouteSchedulePath, transport.Uri.AbsolutePath);
            Assert.Equal(routeId, Uri.UnescapeDataString(transport.Uri.AbsolutePath.Substring(RouteSchedulePath.Length)));
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class RouteScheduleTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal string Authority;
            internal int AcquireCount;
            internal int RequestCount;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal TrackingStream ResponseStream;

            internal RouteScheduleTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-route-schedule-read.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(ResponseStream)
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

        private sealed class TrackingStream : MemoryStream
        {
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            internal bool IsDisposed;
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
