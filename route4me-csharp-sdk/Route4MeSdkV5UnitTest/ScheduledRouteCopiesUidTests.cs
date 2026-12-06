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
    public class ScheduledRouteCopiesUidTests
    {
        private const string Path = "/modules/api/v5.0/recurring-routes/scheduled-routes/get-copies";
        private const string ApiKey = "synthetic +&/?%#雪";
        private const string RouteId = "synthetic route +雪 ?";
        private const string ScheduleUid = " synthetic UID \"quoted\" ";
        private const string RouteDate = " 2030-01-01 ";

        [Theory]
        [InlineData("r1", "s1", "2030-01-01")]
        [InlineData("", "", "")]
        [InlineData(RouteId, ScheduleUid, RouteDate)]
        public void SendsOnlyTheThreePublishedStringsAndManagerKey(string routeId, string uid, string date)
        {
            using (var transport = new CopiesTransport(new byte[] { 0xFF }))
            {
                Assert.Equal(new byte[] { 0xFF },
                    transport.Manager.GetScheduledRouteCopiesByUid(routeId, uid, date, out var error));
                Assert.Null(error);
                transport.AssertUidRequest(routeId, uid, date);
                Assert.True(transport.ResponseStream.CopyCancellation.CanBeCanceled);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(200)]
        [InlineData(201)]
        [InlineData(202)]
        [InlineData(204)]
        public void ReturnsOriginalBytesForThePublishedSuccessStatuses(int status)
        {
            var fixture = status == 204 ? null : new byte[] { 0x00, 0xFF, 0x80, 0x13 };
            using (var transport = new CopiesTransport(fixture, status))
            {
                var body = transport.Manager.GetScheduledRouteCopiesByUid(RouteId, ScheduleUid, RouteDate, out var error);
                Assert.Equal(fixture ?? Array.Empty<byte>(), body);
                Assert.Null(error);
                transport.AssertUidRequest(RouteId, ScheduleUid, RouteDate);
                if (fixture != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("null")]
        [InlineData("[]")]
        [InlineData("{\"errors\":[\"synthetic\"],\"future\":9007199254740993}")]
        public void PreservesEmptyJsonAndApplicationErrorBodies(string payload)
        {
            var fixture = Encoding.UTF8.GetBytes(payload);
            using (var transport = new CopiesTransport(fixture))
            {
                Assert.Equal(fixture,
                    transport.Manager.GetScheduledRouteCopiesByUid(RouteId, ScheduleUid, RouteDate, out var error));
                Assert.Null(error);
                transport.AssertUidRequest(RouteId, ScheduleUid, RouteDate);
            }
        }

        [Theory]
        [InlineData(null, ScheduleUid, RouteDate)]
        [InlineData(RouteId, null, RouteDate)]
        [InlineData(RouteId, ScheduleUid, null)]
        public void RejectsMissingStringArgumentsBeforeTransport(string routeId, string uid, string date)
        {
            using (var transport = new CopiesTransport(null))
            {
                Assert.Null(transport.Manager.GetScheduledRouteCopiesByUid(routeId, uid, date, out var error));
                AssertFailure(error, "Supply route ID, schedule UID and route date as strings.");
                Assert.Equal(0, transport.Requests);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredApiKey(string key)
        {
            using (var transport = new CopiesTransport(null, key: key))
            {
                Assert.Null(transport.Manager.GetScheduledRouteCopiesByUid(RouteId, ScheduleUid, RouteDate, out var error));
                AssertFailure(error, "A Route4Me API key is required.");
                Assert.Equal(0, transport.Requests);
            }
        }

        [Theory]
        [InlineData(203)]
        [InlineData(205)]
        [InlineData(206)]
        [InlineData(299)]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(500)]
        public void RejectsOtherStatusesAndNeverFollowsRedirects(int status)
        {
            using (var transport = new CopiesTransport(Encoding.UTF8.GetBytes("synthetic suppressed detail"), status))
            {
                Assert.Null(transport.Manager.GetScheduledRouteCopiesByUid(RouteId, ScheduleUid, RouteDate, out var error));
                AssertFailure(error, "Scheduled route copies by UID request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").");
                transport.AssertUidRequest(RouteId, ScheduleUid, RouteDate);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("read", "failed.")]
        [InlineData("send-canceled", "was canceled or timed out.")]
        [InlineData("read-canceled", "was canceled or timed out.")]
        public void TransportAndResponseReadFailuresHaveFixedErrors(string failure, string suffix)
        {
            using (var transport = new CopiesTransport(new byte[] { 0x80 }, failure: failure))
            {
                Assert.Null(transport.Manager.GetScheduledRouteCopiesByUid(RouteId, ScheduleUid, RouteDate, out var error));
                AssertFailure(error, "Scheduled route copies by UID request " + suffix);
                transport.AssertUidRequest(RouteId, ScheduleUid, RouteDate);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallingContext()
        {
            var fixture = new byte[] { 0xFF };
            using (var transport = new CopiesTransport(fixture))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var body = transport.Manager.GetScheduledRouteCopiesByUid(RouteId, ScheduleUid, RouteDate, out var error);
                        return Tuple.Create(body, error);
                    }
                    finally
                    {
                        SynchronizationContext.SetSynchronizationContext(previous);
                    }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.Equal(fixture, task.Result.Item1);
                Assert.Null(task.Result.Item2);
                transport.AssertUidRequest(RouteId, ScheduleUid, RouteDate);
            }
        }

        [Fact]
        public void ExistingScheduleIdCallKeepsItsOriginalWireAndParsedResponse()
        {
            const string key = "synthetic-key";
            var fixture = Encoding.UTF8.GetBytes("{\"parent_route_id\":\"fixture\",\"scheduled_routes\":[]}");
            using (var transport = new CopiesTransport(fixture, key: key, allowOriginalTransport: true))
            {
                var result = transport.Manager.GetRouteScheduleCopies(RouteId, ScheduleUid, RouteDate, out var error);
                Assert.Null(error);
                Assert.Equal("fixture", (string)result["parent_route_id"]);
                Assert.Empty((JArray)result["scheduled_routes"]);
                Assert.Equal(1, transport.Requests);
                Assert.Equal(1, transport.HolderAcquisitions);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal(Path, transport.Uri.AbsolutePath);
                Assert.Equal(key, HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
                var request = ParseRequest(transport.RequestBody);
                Assert.Equal(3, request.Count);
                Assert.Equal(RouteId, (string)request["route_id"]);
                Assert.Equal(ScheduleUid, (string)request["schedule_id"]);
                Assert.Equal(RouteDate, (string)request["route_date"]);
                Assert.Null(request["schedule_uid"]);
            }
        }

        private static void AssertFailure(ResultResponse result, string expected)
        {
            Assert.NotNull(result);
            Assert.False(result.Status);
            Assert.Single(result.Messages);
            Assert.Equal(expected, Assert.Single(result.Messages["Error"]));
        }

        private static JObject ParseRequest(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                return JObject.Load(reader);
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class ResponseBodyStream : MemoryStream
        {
            private readonly string failure;

            internal ResponseBodyStream(byte[] data, string failure) : base(data)
            {
                this.failure = failure;
            }

            internal CancellationToken CopyCancellation { get; private set; }

            public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            {
                CopyCancellation = cancellationToken;
                if (failure == "read") return Task.FromException(new IOException("synthetic suppressed read failure"));
                if (failure == "read-canceled") return Task.FromCanceled(new CancellationToken(true));
                return base.CopyToAsync(destination, bufferSize, cancellationToken);
            }
        }

        private sealed class ResponseBodyContent : HttpContent
        {
            private readonly ResponseBodyStream stream;

            internal ResponseBodyContent(ResponseBodyStream stream)
            {
                this.stream = stream;
            }

            protected override Task<Stream> CreateContentReadStreamAsync()
            {
                return Task.FromResult<Stream>(stream);
            }

            protected override Task SerializeToStreamAsync(Stream destination, TransportContext context)
            {
                return stream.CopyToAsync(destination);
            }

            protected override bool TryComputeLength(out long length)
            {
                length = stream.Length;
                return true;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) stream.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class CopiesTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly byte[] fixture;
            private readonly int status;
            private readonly string failure;
            private readonly bool allowOriginalTransport;
            private string accept;
            private string contentType;
            private string charset;
            private bool hasAuthorization;
            private bool hasCookie;

            internal CopiesTransport(byte[] fixture, int status = 200, string key = ApiKey, string failure = null,
                bool allowOriginalTransport = false)
            {
                this.fixture = fixture;
                this.status = status;
                this.failure = failure;
                this.allowOriginalTransport = allowOriginalTransport;
                client = new HttpClient(this, disposeHandler: false)
                {
                    BaseAddress = new Uri("https://wh.route4me.com"),
                    Timeout = Timeout.InfiniteTimeSpan
                };
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
                Manager = new Route4MeManagerV5(key, AcquireOriginalClient, null, routeExportClient: client);
            }

            internal Route4MeManagerV5 Manager { get; }
            internal int Requests { get; private set; }
            internal int HolderAcquisitions { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string RequestBody { get; private set; }
            internal ResponseBodyStream ResponseStream { get; private set; }

            internal void AssertUidRequest(string routeId, string uid, string date)
            {
                Assert.Equal(1, Requests);
                Assert.Equal(0, HolderAcquisitions);
                Assert.Equal(HttpMethod.Post, Method);
                Assert.Equal("https://wh.route4me.com", Uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal(Path, Uri.AbsolutePath);
                Assert.Empty(Uri.Fragment);
                Assert.Equal("application/json", accept);
                Assert.Equal("application/json", contentType);
                Assert.Equal("utf-8", charset);
                Assert.False(hasAuthorization);
                Assert.False(hasCookie);

                var query = HttpUtility.ParseQueryString(Uri.Query, Encoding.UTF8);
                Assert.Equal(1, query.Count);
                var keys = query.GetValues("api_key");
                Assert.True(keys?.Length == 1 && keys[0] == ApiKey, "Expected one correctly encoded API key.");
                var body = ParseRequest(RequestBody);
                Assert.Equal(3, body.Count);
                Assert.Equal(JTokenType.String, body["route_id"].Type);
                Assert.Equal(JTokenType.String, body["schedule_uid"].Type);
                Assert.Equal(JTokenType.String, body["route_date"].Type);
                Assert.Equal(routeId, (string)body["route_id"]);
                Assert.Equal(uid, (string)body["schedule_uid"]);
                Assert.Equal(date, (string)body["route_date"]);
            }

            private HttpClientHolder AcquireOriginalClient(string authority)
            {
                HolderAcquisitions++;
                if (!allowOriginalTransport)
                    throw new InvalidOperationException("Unexpected request through the original transport.");
                return new HttpClientHolder(client, authority);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Requests++;
                Uri = request.RequestUri;
                Method = request.Method;
                accept = request.Headers.Accept.ToString();
                contentType = request.Content?.Headers.ContentType?.MediaType;
                charset = request.Content?.Headers.ContentType?.CharSet;
                hasAuthorization = request.Headers.Authorization != null;
                hasCookie = request.Headers.Contains("Cookie");
                RequestBody = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                await Task.Yield();

                if (failure == "network") throw new HttpRequestException("synthetic suppressed transport failure");
                if (failure == "send-canceled") throw new OperationCanceledException("synthetic suppressed cancel detail");
                var response = new HttpResponseMessage((HttpStatusCode)status) { RequestMessage = request };
                if (status >= 300 && status < 400) response.Headers.Location = new Uri("https://example.invalid/");
                if (fixture != null)
                {
                    // The original POST reader recognizes successful StreamContent responses.
                    if (allowOriginalTransport)
                        response.Content = new StreamContent(new MemoryStream(fixture));
                    else
                    {
                        ResponseStream = new ResponseBodyStream(fixture, failure);
                        response.Content = new ResponseBodyContent(ResponseStream);
                    }
                }
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
