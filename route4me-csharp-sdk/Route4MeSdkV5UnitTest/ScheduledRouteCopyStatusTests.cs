using System;
using System.Collections.Generic;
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
    public class ScheduledRouteCopyStatusTests
    {
        private const string RouteId = "11111111111111111111111111111111";
        private const string CopyStatusPath = "/modules/api/v5.0/recurring-routes/scheduled-routes/is-copy/";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PreservesBooleanResults(bool status)
        {
            using (var transport = new CopyStatusTransport(status ? "true" : "false"))
            {
                var result = transport.Manager.GetScheduledRouteCopyStatus(RouteId, out var error);
                Assert.Null(error);
                Assert.Equal(JTokenType.Boolean, result.Type);
                Assert.Equal(status, (bool)result);
                AssertRequest(transport, RouteId);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PreservesStatusObjectsAndCompleteMetadata(bool status)
        {
            var payload = "{\"status\":" + (status ? "true" : "false") +
                ",\"status_code\":200,\"is_success_status_code\":false,\"future\":{\"at\":\"2030-01-01T10:15:30+02:00\"," +
                "\"member_id\":9007199254740993,\"ratio\":0.1234567890123456789012345678,\"values\":[null,0,false,{},[]]}}";
            using (var transport = new CopyStatusTransport(payload))
            {
                var result = transport.Manager.GetScheduledRouteCopyStatus(RouteId, out var error);
                Assert.Null(error);
                Assert.Equal(JTokenType.Object, result.Type);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal(status, (bool)result["status"]);
                Assert.False((bool)result["is_success_status_code"]);
                Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                Assert.Equal(9007199254740993L, (long)result["future"]["member_id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["ratio"]);
                AssertRequest(transport, RouteId);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"status\":null}")]
        [InlineData("{\"status\":\"false\",\"extra\":null}")]
        public void PreservesNullAndMissingStatusWithoutInferringABoolean(string payload)
        {
            using (var transport = new CopyStatusTransport(payload))
            {
                var result = transport.Manager.GetScheduledRouteCopyStatus(RouteId, out var error);
                Assert.Null(error);
                Assert.NotNull(result);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptySuccessfulResponsesRemainEmpty(string payload)
        {
            using (var transport = new CopyStatusTransport(payload))
            {
                Assert.Null(transport.Manager.GetScheduledRouteCopyStatus(RouteId, out var error));
                Assert.Null(error);
                AssertRequest(transport, RouteId);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("opaque-route-id")]
        [InlineData("route /?#+ café 日本語")]
        [InlineData("%2e%2e")]
        public void EncodesOpaqueRouteIdsAsOnePathSegment(string routeId)
        {
            using (var transport = new CopyStatusTransport("false"))
            {
                Assert.NotNull(transport.Manager.GetScheduledRouteCopyStatus(routeId, out var error));
                Assert.Null(error);
                AssertRequest(transport, routeId);
                var pathSegment = transport.Requests[0].Uri.AbsolutePath.Substring(CopyStatusPath.Length);
                Assert.DoesNotContain("/", pathSegment);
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
            using (var transport = new CopyStatusTransport("true"))
            {
                Assert.Null(transport.Manager.GetScheduledRouteCopyStatus(routeId, out var error));
                Assert.False(error.Status);
                Assert.Contains("route ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Empty(transport.Requests);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void RequestFailuresKeepExistingGetErrorConventions(string failure)
        {
            using (var transport = new CopyStatusTransport("{\"status\":false}", failure))
            {
                Assert.Null(transport.Manager.GetScheduledRouteCopyStatus(RouteId, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                else if (failure != "canceled") Assert.Contains(failure, message);
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[true,")]
        [InlineData("not-json")]
        public void InvalidJsonUsesTheExistingErrorShape(string payload)
        {
            using (var transport = new CopyStatusTransport(payload))
            {
                Assert.Null(transport.Manager.GetScheduledRouteCopyStatus(RouteId, out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertRequest(transport, RouteId);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void SharedClientHeadersTimeoutAndOtherScheduleGetsStayUnchanged()
        {
            using (var transport = new CopyStatusTransport("{\"data\":[]}"))
            {
                var originalAccept = transport.Client.DefaultRequestHeaders.Accept.ToString();
                Assert.Equal("application/json", originalAccept);
                Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
                Assert.False(transport.Client.DefaultRequestHeaders.ConnectionClose);

                var schedule = transport.Manager.GetSchedule("fixture-schedule", out var scheduleError);
                Assert.Null(scheduleError);
                Assert.Empty((JArray)schedule["data"]);

                transport.Payload = "false";
                var copyStatus = transport.Manager.GetScheduledRouteCopyStatus(RouteId, out var copyError);
                Assert.Null(copyError);
                Assert.False((bool)copyStatus);

                transport.Payload = "{\"data\":[{\"route_id\":\"" + RouteId + "\"}]}";
                var assignment = transport.Manager.GetRouteSchedule(RouteId, out var assignmentError);
                Assert.Null(assignmentError);
                Assert.Equal(RouteId, (string)assignment["data"][0]["route_id"]);

                Assert.Equal(3, transport.AcquireCount);
                Assert.Equal(3, transport.Requests.Count);
                AssertWireRequest(transport.Requests[0], "/modules/api/v5.0/recurring-routes/schedules/fixture-schedule");
                AssertWireRequest(transport.Requests[1], CopyStatusPath + RouteId);
                AssertWireRequest(transport.Requests[2], "/modules/api/v5.0/recurring-routes/route-schedules/" + RouteId);
                Assert.Equal(originalAccept, transport.Client.DefaultRequestHeaders.Accept.ToString());
                Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
                Assert.False(transport.Client.DefaultRequestHeaders.ConnectionClose);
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

        private static void AssertRequest(CopyStatusTransport transport, string routeId)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            var request = Assert.Single(transport.Requests);
            AssertWireRequest(request, CopyStatusPath + Uri.EscapeDataString(routeId));
            Assert.Equal(routeId, Uri.UnescapeDataString(request.Uri.AbsolutePath.Substring(CopyStatusPath.Length)));
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.Equal("application/json", transport.Client.DefaultRequestHeaders.Accept.ToString());
        }

        private static void AssertWireRequest(RecordedRequest request, string expectedPath)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://wh.route4me.com", request.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(expectedPath, request.Uri.AbsolutePath);
            Assert.Equal(string.Empty, request.Uri.Fragment);
            Assert.False(request.HasContent);
            Assert.Equal("application/json", request.Accept);
            var query = HttpUtility.ParseQueryString(request.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class RecordedRequest
        {
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasContent;
            internal string Accept;
        }

        private sealed class CopyStatusTransport : IDisposable
        {
            private readonly string failure;
            private readonly List<HttpResponseMessage> responses = new List<HttpResponseMessage>();
            internal readonly List<RecordedRequest> Requests = new List<RecordedRequest>();
            internal readonly HttpClient Client;
            internal readonly Route4MeManagerV5 Manager;
            internal string Payload;
            internal string Authority;
            internal int AcquireCount;
            internal TrackingStream ResponseStream;

            internal CopyStatusTransport(string payload, string failure = null)
            {
                Payload = payload;
                this.failure = failure;
                Client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", new FakeHandler(this));
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(Client, "offline-scheduled-route-copy-status.invalid");
            }

            private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                Requests.Add(new RecordedRequest
                {
                    Method = request.Method,
                    Uri = request.RequestUri,
                    HasContent = request.Content != null,
                    Accept = request.Headers.Accept.ToString()
                });
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(Payload));
                var response = new HttpResponseMessage(failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable :
                    failure == "500" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK)
                {
                    Content = new StreamContent(ResponseStream)
                };
                responses.Add(response);
                return Task.FromResult(response);
            }

            public void Dispose()
            {
                foreach (var response in responses) response.Dispose();
                Client.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly CopyStatusTransport owner;
                internal FakeHandler(CopyStatusTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken)
                {
                    return owner.SendAsync(request);
                }
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed;
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
