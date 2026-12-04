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
    public class RouteSchedulesListTests
    {
        private const string ListPath = "/modules/api/v5.0/recurring-routes/route-schedules";
        private const string RouteId = "11111111111111111111111111111111";
        private const string ScheduleUid = "22222222222222222222222222222222";
        private const string Payload = "{\"data\":[{\"member_id\":9007199254740993," +
            "\"schedule_uid\":\"" + ScheduleUid + "\",\"route_id\":\"" + RouteId + "\"," +
            "\"vehicle_id\":\"vehicle /?#+ café 日本語\",\"future\":{\"enabled\":false,\"count\":0," +
            "\"date\":\"2030-01-01T10:15:30+02:00\",\"ratio\":0.1234567890123456789012345678," +
            "\"values\":[null,[],{}]}},{\"member_id\":0,\"schedule_uid\":null,\"route_id\":\"\"," +
            "\"vehicle_id\":null},null],\"extra\":{\"label\":\"Café 日本語\",\"optional\":null}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void ReadsCompleteAssignmentRowsAndAdditionalFields(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new ListTransport(Payload))
                {
                    var result = transport.Manager.GetRouteSchedulesList(out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(Payload), result));
                    var rows = (JArray)result["data"];
                    Assert.Equal(3, rows.Count);
                    Assert.Equal(9007199254740993L, (long)rows[0]["member_id"]);
                    Assert.Equal(ScheduleUid, (string)rows[0]["schedule_uid"]);
                    Assert.Equal(RouteId, (string)rows[0]["route_id"]);
                    Assert.Equal("vehicle /?#+ café 日本語", (string)rows[0]["vehicle_id"]);
                    Assert.False((bool)rows[0]["future"]["enabled"]);
                    Assert.Equal(JTokenType.String, rows[0]["future"]["date"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)rows[0]["future"]["ratio"]);
                    Assert.Equal(0L, (long)rows[1]["member_id"]);
                    Assert.Equal(JTokenType.Null, rows[1]["schedule_uid"].Type);
                    Assert.Equal(string.Empty, (string)rows[1]["route_id"]);
                    Assert.Equal(JTokenType.Null, rows[1]["vehicle_id"].Type);
                    Assert.Equal(JTokenType.Null, rows[2].Type);
                    AssertRequest(transport);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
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
            using (var transport = new ListTransport(payload))
            {
                var result = transport.Manager.GetRouteSchedulesList(out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertRequest(transport);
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
            using (var transport = new ListTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetRouteSchedulesList(out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "404" || failure == "406") Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("route")]
        [InlineData("schedule")]
        [InlineData("preview")]
        public void ExistingScheduleReadsKeepTheirSeparatePathsAndQueries(string operation)
        {
            var payload = operation == "preview"
                ? "{\"version\":\"1\",\"dates\":[]}" : "{\"data\":[{\"schedule_uid\":\"" + ScheduleUid + "\"}]}";
            using (var transport = new ListTransport(payload))
            {
                ResultResponse error;
                JObject result;
                string path;
                if (operation == "route")
                {
                    result = transport.Manager.GetRouteSchedule(RouteId, out error);
                    path = ListPath + "/" + RouteId;
                }
                else if (operation == "schedule")
                {
                    result = transport.Manager.GetSchedule(ScheduleUid, out error);
                    path = "/modules/api/v5.0/recurring-routes/schedules/" + ScheduleUid;
                }
                else
                {
                    result = transport.Manager.GetRouteSchedulePreview(RouteId, "2030-01-01", "2030-01-31", out error);
                    path = ListPath + "/" + RouteId + "/preview";
                }
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal(1, transport.AcquireCount);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(path, transport.Uri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(operation == "preview" ? 3 : 1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(operation == "preview" ? "2030-01-01" : null, query["start"]);
                Assert.Equal(operation == "preview" ? "2030-01-31" : null, query["end"]);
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

        private static void AssertRequest(ListTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(ListPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class ListTransport : HttpMessageHandler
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

            internal ListTransport(string payload, string failure = null)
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
                return new HttpClientHolder(client, "offline-route-schedules-list.invalid");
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
