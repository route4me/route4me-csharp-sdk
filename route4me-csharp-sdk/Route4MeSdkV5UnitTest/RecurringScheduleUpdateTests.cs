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
    public class RecurringScheduleUpdateTests
    {
        private const string ScheduleId = "fixture-schedule";
        private const string SchedulePath = "/modules/api/v5.0/recurring-routes/schedules/";
        private const string ResponseJson = @"{
            'data':[{'schedule_uid':'fixture-schedule','name':'Fixture recurrence',
                'root_member_id':9007199254740993,'advance_interval':0,
                'advance_schedule_interval_days':2,'schedule_blacklist':[],
                'timezone':'America/New_York',
                'schedule':{'enabled':false,'mode':'daily','timestamp':4102444800},
                'future':null},null],
            'future':{'at':'2030-01-01T10:15:30+02:00','amount':0.1234567890123456789012345678}
        }";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsPublishedScheduleTextAndPreservesTheCompleteResponse(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var schedule = "{\"enabled\":false,\"mode\":\"daily\",\"daily\":{\"every\":2}," +
                    "\"from\":\"2030-01-01\",\"timestamp\":4102444800}";
                var changes = new JObject
                {
                    ["name"] = "Fixture café 日本語",
                    ["root_member_id"] = 9007199254740993L,
                    ["advance_interval"] = 0,
                    ["advance_schedule_interval_days"] = 2,
                    ["schedule_blacklist"] = new JArray(),
                    ["schedule"] = schedule,
                    ["timezone"] = "America/New_York"
                };
                var owner = new JObject { ["changes"] = changes };
                var parent = changes.Parent;
                var blacklist = changes["schedule_blacklist"];
                var before = changes.ToString(Formatting.None);
                using (var transport = new ScheduleTransport(ResponseJson))
                {
                    var result = transport.Manager.UpdateSchedule(ScheduleId, changes, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(ResponseJson), result));
                    Assert.IsType<JArray>(result["data"]);
                    Assert.Equal(ScheduleId, (string)result["data"][0]["schedule_uid"]);
                    Assert.Equal(9007199254740993L, (long)result["data"][0]["root_member_id"]);
                    Assert.Equal(4102444800L, (long)result["data"][0]["schedule"]["timestamp"]);
                    Assert.False((bool)result["data"][0]["schedule"]["enabled"]);
                    Assert.Equal(JTokenType.Null, result["data"][0]["future"].Type);
                    Assert.Equal(JTokenType.Null, result["data"][1].Type);
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                    Assert.Null(result["schedule_uid"]);
                    Assert.Equal(before, transport.Body);
                    var sent = Parse(transport.Body);
                    Assert.Equal(JTokenType.String, sent["schedule"].Type);
                    Assert.Equal(schedule, (string)sent["schedule"]);
                    Assert.Equal(0, (int)sent["advance_interval"]);
                    Assert.Null(sent["schedule_uid"]);
                    Assert.Same(parent, changes.Parent);
                    Assert.Same(changes, owner["changes"]);
                    Assert.Same(blacklist, changes["schedule_blacklist"]);
                    Assert.Equal(before, changes.ToString(Formatting.None));
                    AssertPut(transport, ScheduleId);
                    Assert.False(transport.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"schedule\":[]}")]
        [InlineData("{\"schedule\":null,\"schedule_blacklist\":[],\"advance_interval\":0,\"future\":false}")]
        [InlineData("{\"schedule\":[{\"enabled\":false}],\"root_member_id\":null,\"name\":\"\",\"timezone\":null,\"schedule_uid\":\"caller-supplied\"}")]
        public void PreservesSuppliedScheduleRepresentationAndOptionalValues(string json)
        {
            var changes = (JObject)Parse(json);
            var owner = new JObject { ["changes"] = changes };
            using (var transport = new ScheduleTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateSchedule(ScheduleId, changes, out var error));
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(changes, Parse(transport.Body)));
                Assert.Equal(changes.ToString(Formatting.None), transport.Body);
                Assert.Same(changes, owner["changes"]);
                AssertPut(transport, ScheduleId);
            }
        }

        [Theory]
        [InlineData("fixture-schedule")]
        [InlineData("folder/child")]
        [InlineData("space ?#&")]
        [InlineData("%2F")]
        [InlineData("café例")]
        public void EscapesTheOpaqueScheduleUidAsOneSegment(string scheduleUid)
        {
            using (var transport = new ScheduleTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateSchedule(scheduleUid, new JObject(), out var error));
                Assert.Null(error);
                AssertPut(transport, scheduleUid);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("\t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentIdsBeforeTransport(string scheduleUid)
        {
            using (var transport = new ScheduleTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateSchedule(scheduleUid, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Contains("scheduleUid", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Fact]
        public void RejectsNullChangesBeforeTransport()
        {
            using (var transport = new ScheduleTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateSchedule(ScheduleId, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("changes", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesConfiguredKeysOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new ScheduleTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.UpdateSchedule(ScheduleId, new JObject(), out var error));
                Assert.Null(error);
                AssertPut(transport, ScheduleId);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
                else Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":null}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RetainsNullAndEmptyResponseMeanings(string json)
        {
            using (var transport = new ScheduleTransport(json))
            {
                var result = transport.Manager.UpdateSchedule(ScheduleId, new JObject(), out var error);
                Assert.Null(error);
                if (json == "null" || string.IsNullOrWhiteSpace(json)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertPut(transport, ScheduleId);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("{\"data\":]}")]
        [InlineData("[]")]
        [InlineData("false")]
        public void InvalidJsonUsesTheExistingErrorShape(string json)
        {
            using (var transport = new ScheduleTransport(json))
            {
                Assert.Null(transport.Manager.UpdateSchedule(ScheduleId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertPut(transport, ScheduleId);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(404, true)]
        [InlineData(406, true)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresPreserveStructuredAndRawErrors(int status, bool streamContent)
        {
            var payload = status == 404 ? "{\"status\":false,\"code\":404}" :
                "{\"status\":false,\"code\":" + status.ToString(CultureInfo.InvariantCulture) +
                ",\"messages\":{\"schedule\":[\"Fixture rejected\"]}}";
            using (var transport = new ScheduleTransport(payload, status, streamContent))
            {
                Assert.Null(transport.Manager.UpdateSchedule(ScheduleId, new JObject(), out var error));
                Assert.False(error.Status);
                if (!streamContent) Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else if (status == 404) Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                else
                {
                    Assert.Equal(status, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["schedule"]));
                }
                AssertPut(transport, ScheduleId);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresDisposeTheRequestContent(string failure)
        {
            using (var transport = new ScheduleTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.UpdateSchedule(ScheduleId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertPut(transport, ScheduleId);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingScheduleReadAndAssignmentUpdateKeepTheirPaths(bool updateAssignment)
        {
            const string payload = "{\"data\":[{\"schedule_uid\":\"fixture-schedule\"}]}";
            using (var transport = new ScheduleTransport(payload))
            {
                ResultResponse error;
                var result = updateAssignment
                    ? transport.Manager.UpdateRouteSchedule("fixture-route",
                        new JObject { ["schedule_uid"] = ScheduleId, ["member_id"] = 0, ["vehicle_id"] = null }, out error)
                    : transport.Manager.GetSchedule(ScheduleId, out error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertCommon(transport);
                Assert.Equal(updateAssignment ? HttpMethod.Put : HttpMethod.Get, transport.Method);
                Assert.Equal(updateAssignment
                    ? "/modules/api/v5.0/recurring-routes/route-schedules/fixture-route"
                    : SchedulePath + ScheduleId, transport.Uri.AbsolutePath);
                if (updateAssignment)
                {
                    Assert.Equal("{\"schedule_uid\":\"fixture-schedule\",\"member_id\":0,\"vehicle_id\":null}", transport.Body);
                    Assert.Equal("application/json", transport.MediaType);
                    Assert.False(transport.RequestStream.CanRead);
                }
                else Assert.Null(transport.Body);
            }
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

        private static void AssertPut(ScheduleTransport transport, string scheduleUid)
        {
            AssertCommon(transport);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal(SchedulePath + Uri.EscapeDataString(scheduleUid), transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertCommon(ScheduleTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? 0 : 1, query.Count);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? null : transport.ApiKey, query["api_key"]);
        }

        private sealed class ScheduleTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool streamContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal readonly Route4MeManagerV5 Manager;
            internal readonly string ApiKey;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Body;
            internal string MediaType;
            internal string Charset;
            internal string Accept;
            internal bool CanBeCanceled;
            internal Stream RequestStream;

            internal ScheduleTransport(string payload, int status = 200, bool streamContent = true,
                string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.status = status;
                this.streamContent = streamContent;
                this.failure = failure;
                ApiKey = apiKey;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-recurring-schedule-update.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                CanBeCanceled = token.CanBeCanceled;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = streamContent
                        ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                        : new StringContent(payload, Encoding.UTF8, "application/json")
                };
                return response;
            }

            public void Dispose() { response?.Dispose(); Client?.Dispose(); }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly ScheduleTransport owner;
                internal FakeHandler(ScheduleTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
