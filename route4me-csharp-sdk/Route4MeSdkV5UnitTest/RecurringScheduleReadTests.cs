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
    public class RecurringScheduleReadTests
    {
        private const string ScheduleUid = "22222222222222222222222222222222";
        private const string SchedulePath = "/modules/api/v5.0/recurring-routes/schedules/";
        private const string ScheduleJson = "{\"data\":[{\"name\":\"Café deliveries 日本語\"," +
            "\"root_member_id\":9007199254740993,\"schedule_uid\":\"" + ScheduleUid + "\"," +
            "\"advance_interval\":0,\"advance_schedule_interval_days\":null," +
            "\"schedule_blacklist\":[\"2026-12-04\"],\"timezone\":\"America/New_York\"," +
            "\"schedule\":[{\"mode\":\"daily\",\"enabled\":false,\"daily\":{\"every\":1}}]," +
            "\"future\":{\"at\":\"2026-12-04T10:15:30+02:00\",\"ratio\":0.1234567890123456789012345678," +
            "\"values\":[null,false,0,[],{}]}}],\"extra\":null}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void ReadsTheCompleteScheduleEnvelopeWithoutReshapingValues(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new ScheduleTransport(ScheduleJson))
                {
                    var result = transport.Manager.GetSchedule(ScheduleUid, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(ScheduleJson), result));
                    var row = Assert.Single((JArray)result["data"]);
                    Assert.Equal(ScheduleUid, (string)row["schedule_uid"]);
                    Assert.Equal(9007199254740993L, (long)row["root_member_id"]);
                    Assert.Equal(0, (int)row["advance_interval"]);
                    Assert.Equal(JTokenType.Null, row["advance_schedule_interval_days"].Type);
                    Assert.False((bool)row["schedule"][0]["enabled"]);
                    Assert.Equal(JTokenType.String, row["schedule_blacklist"][0].Type);
                    Assert.Equal(JTokenType.String, row["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)row["future"]["ratio"]);
                    Assert.Null(result["schedule_uid"]);
                    AssertRequest(transport, ScheduleUid);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void DoesNotParseAnEmbeddedScheduleString()
        {
            const string embedded = "[{\"enabled\":false,\"mode\":\"daily\",\"daily\":{\"every\":1}}]";
            var payload = new JObject
            {
                ["data"] = new JArray(new JObject { ["schedule"] = embedded }),
                ["unknown"] = "2026-12-04T10:15:30Z"
            }.ToString(Formatting.None);
            using (var transport = new ScheduleTransport(payload))
            {
                var result = transport.Manager.GetSchedule(ScheduleUid, out var error);
                Assert.Null(error);
                Assert.Equal(JTokenType.String, result["data"][0]["schedule"].Type);
                Assert.Equal(embedded, (string)result["data"][0]["schedule"]);
                Assert.Equal(JTokenType.String, result["unknown"].Type);
                AssertRequest(transport, ScheduleUid);
            }
        }

        [Theory]
        [InlineData("opaque-schedule-id")]
        [InlineData("schedule /?#+ café 日本語")]
        public void EncodesTheSuppliedUidAsOnePathSegment(string uid)
        {
            using (var transport = new ScheduleTransport("{\"data\":[]}"))
            {
                Assert.NotNull(transport.Manager.GetSchedule(uid, out var error));
                Assert.Null(error);
                AssertRequest(transport, uid);
                Assert.Equal(1, transport.Uri.AbsolutePath.Substring(SchedulePath.Length).Split('/').Length);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentUidsBeforeTransport(string uid)
        {
            using (var transport = new ScheduleTransport("{}"))
            {
                Assert.Null(transport.Manager.GetSchedule(uid, out var error));
                Assert.False(error.Status);
                Assert.Contains("schedule UID", Assert.Single(error.Messages["Error"]));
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
        public void KeepsEmptyAndNullResponseMeanings(string payload)
        {
            using (var transport = new ScheduleTransport(payload))
            {
                var result = transport.Manager.GetSchedule(ScheduleUid, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertRequest(transport, ScheduleUid);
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
                failure == "malformed" ? "{" : "{\"status\":false,\"messages\":{\"schedule_uid\":[\"Fixture rejected\"]}}";
            using (var transport = new ScheduleTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetSchedule(ScheduleUid, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "404" || failure == "406") Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport, ScheduleUid);
            }
        }

        [Fact]
        public void ExistingScheduleCalendarKeepsItsLegacyEndpointAndResponse()
        {
            using (var transport = new ScheduleTransport("{\"address_book\":{\"2026-12-04\":2},\"orders\":{},\"routes_count\":{}}"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var result = manager.GetScheduleCalendar(new ScheduleCalendarQuery
                {
                    DateFromString = "2026-12-04", DateToString = "2026-12-05"
                }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(2, result.AddressBook["2026-12-04"]);
                Assert.Empty(result.Orders);
                Assert.Empty(result.RoutesCount);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api/schedule_calendar_data.php", transport.Uri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("2026-12-04", query["date_from_string"]);
                Assert.Equal("2026-12-05", query["date_to_string"]);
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

        private static void AssertRequest(ScheduleTransport transport, string uid)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.StartsWith(SchedulePath, transport.Uri.AbsolutePath);
            Assert.Equal(uid, Uri.UnescapeDataString(transport.Uri.AbsolutePath.Substring(SchedulePath.Length)));
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class ScheduleTransport : HttpMessageHandler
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

            internal ScheduleTransport(string payload, string failure = null)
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
                return new HttpClientHolder(client, "offline-recurring-schedule-read.invalid");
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
