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
    public class RouteScheduleUpdateTests
    {
        private const string RouteId = "11111111111111111111111111111111";
        private const string ScheduleUid = "22222222222222222222222222222222";
        private const string VehicleId = "33333333333333333333333333333333";
        private const string AssignmentPath = "/modules/api/v5.0/recurring-routes/route-schedules/";
        private const string Payload = "{\"data\":[{\"route_id\":\"" + RouteId + "\",\"schedule_uid\":\"" +
            ScheduleUid + "\",\"member_id\":9007199254740993,\"vehicle_id\":\"" + VehicleId +
            "\",\"future\":{\"at\":\"2030-01-01T10:15:30+02:00\",\"ratio\":0.1234567890123456789012345678," +
            "\"values\":[null,0,false,{},[]]}},null],\"status\":false,\"extra\":null}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void SendsThePublishedFieldsAndPreservesTheCompleteEnvelope(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var changes = new JObject
                {
                    ["schedule_uid"] = ScheduleUid,
                    ["member_id"] = 9007199254740993L,
                    ["vehicle_id"] = VehicleId
                };
                var owner = new JArray(changes);
                var original = changes.DeepClone();
                using (var transport = new UpdateTransport(Payload))
                {
                    var result = transport.Manager.UpdateRouteSchedule(RouteId, changes, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(Payload), result));
                    Assert.Equal(2, ((JArray)result["data"]).Count);
                    Assert.Equal(JTokenType.Null, result["data"][1].Type);
                    Assert.Equal(9007199254740993L, (long)result["data"][0]["member_id"]);
                    Assert.Equal(JTokenType.String, result["data"][0]["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["data"][0]["future"]["ratio"]);
                    Assert.False((bool)result["status"]);
                    Assert.Equal(JTokenType.Null, result["extra"].Type);
                    AssertPut(transport, RouteId, original);
                    Assert.Same(owner, changes.Parent);
                    Assert.Same(changes, owner[0]);
                    Assert.True(JToken.DeepEquals(original, changes));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"schedule_uid\":\"fixture-schedule\"}")]
        [InlineData("{\"vehicle_id\":\"\"}")]
        [InlineData("{\"member_id\":0}")]
        [InlineData("{\"member_id\":9223372036854775807}")]
        [InlineData("{\"schedule_uid\":null,\"member_id\":null,\"vehicle_id\":null}")]
        public void KeepsOmittedNullEmptyAndZeroFieldsAsSupplied(string body)
        {
            var changes = (JObject)ParseJson(body);
            using (var transport = new UpdateTransport("{\"data\":[]}"))
            {
                Assert.NotNull(transport.Manager.UpdateRouteSchedule(RouteId, changes, out var error));
                Assert.Null(error);
                AssertPut(transport, RouteId, ParseJson(body));
                Assert.True(JToken.DeepEquals(ParseJson(body), changes));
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
            using (var transport = new UpdateTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateRouteSchedule(routeId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Contains("route ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void RejectsANullPayloadBeforeTransport()
        {
            using (var transport = new UpdateTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateRouteSchedule(RouteId, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("changes", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("opaque-route-id")]
        [InlineData("route /?#+ café 日本語")]
        public void EncodesTheRouteIdAsOnePathSegment(string routeId)
        {
            using (var transport = new UpdateTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateRouteSchedule(routeId, new JObject(), out var error));
                Assert.Null(error);
                AssertPut(transport, routeId, new JObject());
                Assert.DoesNotContain("/", transport.Uri.AbsolutePath.Substring(AssignmentPath.Length));
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null}")]
        public void PreservesEmptyAndNullResponseSemantics(string payload)
        {
            using (var transport = new UpdateTransport(payload))
            {
                var result = transport.Manager.UpdateRouteSchedule(RouteId, new JObject(), out var error);
                Assert.Null(error);
                if (string.IsNullOrWhiteSpace(payload) || payload == "null") Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertPut(transport, RouteId, new JObject());
            }
        }

        [Theory]
        [InlineData(404, true)]
        [InlineData(404, false)]
        [InlineData(406, true)]
        [InlineData(406, false)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresKeepStructuredAndRawMutationErrors(int status, bool streamContent)
        {
            var payload = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"schedule_uid\":[\"Fixture rejected\"]}}"
                : "{\"error\":\"Fixture failure\"}";
            using (var transport = new UpdateTransport(payload, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.UpdateRouteSchedule(RouteId, new JObject(), out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["schedule_uid"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertPut(transport, RouteId, new JObject());
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new UpdateTransport("{}", failure))
            {
                Assert.Null(transport.Manager.UpdateRouteSchedule(RouteId, new JObject(), out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertPut(transport, RouteId, new JObject());
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("false")]
        public void InvalidResponseJsonUsesTheExistingErrorShape(string payload)
        {
            using (var transport = new UpdateTransport(payload))
            {
                Assert.Null(transport.Manager.UpdateRouteSchedule(RouteId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertPut(transport, RouteId, new JObject());
            }
        }

        [Fact]
        public void ExistingAssignmentLookupRemainsABodylessGet()
        {
            using (var transport = new UpdateTransport(Payload))
            {
                var result = transport.Manager.GetRouteSchedule(RouteId, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(Payload), result));
                AssertRequest(transport, RouteId, HttpMethod.Get);
                Assert.False(transport.HasContent);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ExistingAssignmentDeletionKeepsItsBodylessDeleteAndStatus(bool status)
        {
            using (var transport = new UpdateTransport(status ? "{\"status\":true}" : "{\"status\":false}"))
            {
                var result = transport.Manager.DeleteRouteSchedule(RouteId, out var error);
                Assert.Null(error);
                Assert.Equal(status, (bool)result["status"]);
                AssertRequest(transport, RouteId, HttpMethod.Delete);
                Assert.True(transport.HasContent);
                Assert.Empty(transport.Body);
                Assert.Null(transport.MediaType);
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

        private static void AssertPut(UpdateTransport transport, string routeId, JToken expectedBody)
        {
            AssertRequest(transport, routeId, HttpMethod.Put);
            Assert.True(transport.HasContent);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            var actualBody = (JObject)ParseJson(transport.Body);
            Assert.True(JToken.DeepEquals(expectedBody, actualBody));
            Assert.Null(actualBody["api_key"]);
            Assert.Null(actualBody["route_id"]);
        }

        private static void AssertRequest(UpdateTransport transport, string routeId, HttpMethod expectedMethod)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(expectedMethod, transport.Method);
            Assert.Equal(AssignmentPath + Uri.EscapeDataString(routeId), transport.Uri.AbsolutePath);
            Assert.Equal(routeId, Uri.UnescapeDataString(transport.Uri.AbsolutePath.Substring(AssignmentPath.Length)));
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private sealed class UpdateTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private readonly int status;
            private readonly bool streamContent;
            private HttpResponseMessage response;
            internal readonly HttpClient Client;
            internal readonly Route4MeManagerV5 Manager;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasContent;
            internal string Body;
            internal string MediaType;
            internal string Charset;
            internal string Accept;

            internal UpdateTransport(string payload, string failure = null, int status = 200, bool streamContent = true)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                this.streamContent = streamContent;
                Client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", new FakeHandler(this));
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(Client, "offline-route-schedule-update.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasContent = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                if (HasContent)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage((HttpStatusCode)status);
                if (streamContent) response.Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)));
                else response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                Client.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly UpdateTransport owner;
                internal FakeHandler(UpdateTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken)
                {
                    return owner.SendAsync(request);
                }
            }
        }
    }
}
