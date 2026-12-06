using System;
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
    public class RouteScheduleDeleteTests
    {
        private const string RouteId = "11111111111111111111111111111111";
        private const string AssignmentPath = "/modules/api/v5.0/recurring-routes/route-schedules/";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PreservesReturnedStatusAndCompleteMetadata(bool status)
        {
            var payload = "{\"status\":" + (status ? "true" : "false") +
                ",\"status_code\":202,\"is_success_status_code\":false,\"future\":{\"at\":\"2030-01-01T10:15:30+02:00\"," +
                "\"member_id\":9007199254740993,\"ratio\":0.1234567890123456789012345678,\"values\":[null,0,false,{},[]]}}";
            using (var transport = new DeleteTransport(payload))
            {
                var result = transport.Manager.DeleteRouteSchedule(RouteId, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal(status, (bool)result["status"]);
                Assert.Equal(202, (int)result["status_code"]);
                Assert.False((bool)result["is_success_status_code"]);
                Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                Assert.Equal(9007199254740993L, (long)result["future"]["member_id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["ratio"]);
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("true", true)]
        [InlineData("false", false)]
        [InlineData(" \ttrue\r\n", true)]
        [InlineData(" \r\nfalse\t", false)]
        public void MapsThePublishedBooleanReceiptToStatus(string payload, bool status)
        {
            using (var transport = new DeleteTransport(payload))
            {
                var result = transport.Manager.DeleteRouteSchedule(RouteId, out var error);

                Assert.Null(error);
                var property = Assert.Single(result.Properties());
                Assert.Equal("status", property.Name);
                Assert.Equal(JTokenType.Boolean, property.Value.Type);
                Assert.Equal(status, (bool)property.Value);
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("opaque-route-id")]
        [InlineData("route /?#+ café 日本語")]
        public void EncodesTheRouteIdAsOnePathSegment(string routeId)
        {
            using (var transport = new DeleteTransport("{\"status\":true}"))
            {
                Assert.NotNull(transport.Manager.DeleteRouteSchedule(routeId, out var error));
                Assert.Null(error);
                AssertRequest(transport, routeId);
                Assert.DoesNotContain("/", transport.Uri.AbsolutePath.Substring(AssignmentPath.Length));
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
            using (var transport = new DeleteTransport("{}"))
            {
                Assert.Null(transport.Manager.DeleteRouteSchedule(routeId, out var error));
                Assert.False(error.Status);
                Assert.Contains("route ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(204, "")]
        [InlineData(202, "null")]
        [InlineData(200, "{}")]
        [InlineData(200, " \t\r\n")]
        public void EmptySuccessfulResponsesDoNotInventAStatus(int status, string payload)
        {
            using (var transport = new DeleteTransport(payload, status: status))
            {
                var result = transport.Manager.DeleteRouteSchedule(RouteId, out var error);
                Assert.Null(error);
                if (payload == "{}")
                {
                    Assert.Empty(result);
                    Assert.Null(result["status"]);
                }
                else Assert.Null(result);
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("42")]
        [InlineData("\"true\"")]
        public void InvalidJsonUsesTheExistingErrorShape(string payload)
        {
            using (var transport = new DeleteTransport(payload))
            {
                Assert.Null(transport.Manager.DeleteRouteSchedule(RouteId, out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertRequest(transport, RouteId);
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
                ? "{\"status\":false,\"code\":406,\"messages\":{\"route_id\":[\"Fixture rejected\"]}}"
                : "{\"error\":\"Fixture failure\"}";
            using (var transport = new DeleteTransport(payload, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.DeleteRouteSchedule(RouteId, out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["route_id"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new DeleteTransport("{}", failure))
            {
                Assert.Null(transport.Manager.DeleteRouteSchedule(RouteId, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingScheduleLookupsRemainBodylessGets(bool byScheduleUid)
        {
            const string payload = "{\"data\":[{\"schedule_uid\":\"fixture-schedule\",\"extra\":false}]}";
            using (var transport = new DeleteTransport(payload))
            {
                ResultResponse error;
                var result = byScheduleUid
                    ? transport.Manager.GetSchedule(RouteId, out error)
                    : transport.Manager.GetRouteSchedule(RouteId, out error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(byScheduleUid
                    ? "/modules/api/v5.0/recurring-routes/schedules/" + RouteId
                    : AssignmentPath + RouteId, transport.Uri.AbsolutePath);
                Assert.False(transport.HasContent);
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

        private static void AssertRequest(DeleteTransport transport, string routeId)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Delete, transport.Method);
            Assert.StartsWith(AssignmentPath, transport.Uri.AbsolutePath);
            Assert.Equal(routeId, Uri.UnescapeDataString(transport.Uri.AbsolutePath.Substring(AssignmentPath.Length)));
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.True(transport.HasContent);
            Assert.Empty(transport.Body);
            Assert.Equal(0L, transport.ContentLength);
            Assert.Null(transport.ContentType);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class DeleteTransport : HttpMessageHandler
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
            internal byte[] Body;
            internal long? ContentLength;
            internal string ContentType;

            internal DeleteTransport(string payload, string failure = null, int status = 200, bool streamContent = true)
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
                return new HttpClientHolder(client, "offline-route-schedule-delete.invalid");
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
                    Body = await request.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    ContentLength = request.Content.Headers.ContentLength;
                    ContentType = request.Content.Headers.ContentType?.MediaType;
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
