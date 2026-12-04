using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookJobStatusTests
    {
        [Theory]
        [InlineData("started")]
        [InlineData("processing")]
        [InlineData("exception_occurred")]
        public void PreservesPendingBodyAndRunningTimeHeader(string jobState)
        {
            var body = " { \"status\": \"" + jobState + "\", \"code\": 200, \"extra\": [0, false, null] }\r\n";
            using (var transport = new JobTransport(HttpStatusCode.OK, body, runningTime: "007"))
            {
                var status = transport.Manager.GetAddressBookJobStatus("fixture-job", out var error);

                Assert.Null(error);
                Assert.Equal(HttpStatusCode.OK, status.StatusCode);
                Assert.Equal(body, status.RawBody);
                Assert.Equal("007", status.RunningTimeHeader);
                Assert.Null(status.Location);
                Assert.True(transport.StatusHandler.BodyStream.WasDisposed);
                AssertStatusRequest(transport, "fixture-job");
            }
        }

        [Theory]
        [InlineData("/modules/api/v5.0/address-book/addresses/job-tracker/result/opaque%2Fjob?q=a%20b", "{\"status\":\"completed\"}")]
        [InlineData("https://redirect-fixture.invalid/a%20b?opaque=1", "")]
        [InlineData(null, null)]
        public void PreservesSeeOtherWithoutSendingASecondRequest(string location, string body)
        {
            using (var transport = new JobTransport(HttpStatusCode.SeeOther, body, location))
            {
                var status = transport.Manager.GetAddressBookJobStatus("fixture-job", out var error);

                Assert.Null(error);
                Assert.Equal(HttpStatusCode.SeeOther, status.StatusCode);
                Assert.Equal(location, status.Location);
                Assert.Equal(body ?? string.Empty, status.RawBody);
                Assert.Null(status.RunningTimeHeader);
                AssertStatusRequest(transport, "fixture-job");
                if (body != null) Assert.True(transport.StatusHandler.BodyStream.WasDisposed);
            }
        }

        [Theory]
        [InlineData("simple-id", "simple-id")]
        [InlineData("opaque/id", "opaque%2Fid")]
        [InlineData("a b?&#%+", "a%20b%3F%26%23%25%2B")]
        [InlineData("résumé/駅", "r%C3%A9sum%C3%A9%2F%E9%A7%85")]
        public void EncodesTheJobIdAsOnePathSegment(string jobId, string escaped)
        {
            using (var transport = new JobTransport(HttpStatusCode.OK, "{}"))
            {
                Assert.NotNull(transport.Manager.GetAddressBookJobStatus(jobId, out var error));
                Assert.Null(error);
                AssertStatusRequest(transport, escaped);
            }
        }

        [Fact]
        public void EncodesTheApiKeySeparatelyFromTheJobId()
        {
            using (var transport = new JobTransport(HttpStatusCode.OK, "{}", apiKey: "fixture&mode=x+%"))
            {
                Assert.NotNull(transport.Manager.GetAddressBookJobStatus("fixture-job", out var error));
                Assert.Null(error);
                AssertStatusRequest(transport, "fixture-job");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t ")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsBlankAndDotSegmentIdsWithoutRequests(string jobId)
        {
            using (var transport = new JobTransport(HttpStatusCode.OK, "{}"))
            {
                Assert.Null(transport.Manager.GetAddressBookJobStatus(jobId, out var error));
                Assert.Contains("job ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.StatusHandler.Count);
                Assert.Equal(0, transport.ResultHandler.Count);
            }
        }

        [Theory]
        [InlineData(404)]
        [InlineData(406)]
        [InlineData(302)]
        public void ReportsHttpFailuresWithoutReturningTheirBodies(int httpStatus)
        {
            using (var transport = new JobTransport((HttpStatusCode)httpStatus, "{\"note\":\"fixture-private\"}",
                "https://redirect-fixture.invalid"))
            {
                Assert.Null(transport.Manager.GetAddressBookJobStatus("fixture-job", out var error));
                Assert.Equal($"Address book job status request failed (HTTP {httpStatus}).",
                    Assert.Single(error.Messages["Error"]));
                AssertStatusRequest(transport, "fixture-job");
                Assert.True(transport.StatusHandler.BodyStream.WasDisposed);
            }
        }

        [Theory]
        [InlineData("network", "Address book job status request failed.")]
        [InlineData("cancel", "Address book job status request was canceled or timed out.")]
        public void ReturnsSafeErrorsFromTransportFailures(string failure, string expected)
        {
            using (var transport = new JobTransport(HttpStatusCode.OK, "{}", failure: failure))
            {
                Assert.Null(transport.Manager.GetAddressBookJobStatus("fixture-job", out var error));
                Assert.Equal(expected, Assert.Single(error.Messages["Error"]));
                AssertStatusRequest(transport, "fixture-job");
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FactoryPreservesDefaultRedirectPolicyAndHonorsOptOut(bool detectRuntime)
        {
            var origin = new Uri("https://wh.route4me.com");
            Func<OSPlatform, bool> platformDetector = _ => false;
            if (detectRuntime) platformDetector = null;

            using (var standard = HttpClientHolderManager.CreateHttpMessageHandler(origin, platformDetector))
            using (var noRedirect = HttpClientHolderManager.CreateHttpMessageHandler(origin, platformDetector, false))
            {
                Assert.True(RedirectPolicy(standard));
                Assert.False(RedirectPolicy(noRedirect));
                Assert.Equal(standard.GetType(), noRedirect.GetType());
            }
        }

        [Fact]
        public void ExistingJobResultUsesItsOwnClientAndEndpoint()
        {
            using (var transport = new JobTransport(HttpStatusCode.SeeOther, "",
                "/modules/api/v5.0/address-book/addresses/job-tracker/result/fixture-job"))
            {
                Assert.NotNull(transport.Manager.GetAddressBookJobStatus("fixture-job", out var statusError));
                Assert.Null(statusError);
                AssertStatusRequest(transport, "fixture-job");

                var result = transport.Manager.GetAddressBookJobResult("fixture-job", out var resultError);

                Assert.Null(resultError);
                Assert.True((bool)result["status"]);
                Assert.Equal(1, transport.StatusHandler.Count);
                Assert.Equal(1, transport.ResultHandler.Count);
                Assert.Equal("/modules/api/v5.0/address-book/addresses/job-tracker/result/fixture-job",
                    transport.ResultHandler.RequestUri.AbsolutePath);
            }
        }

        private static bool RedirectPolicy(HttpMessageHandler handler)
        {
            if (handler is SocketsHttpHandler sockets) return sockets.AllowAutoRedirect;
            return Assert.IsType<HttpClientHandler>(handler).AllowAutoRedirect;
        }

        private static void AssertStatusRequest(JobTransport transport, string escapedJobId)
        {
            var request = transport.StatusHandler;
            Assert.Equal(1, request.Count);
            Assert.Equal(0, transport.ResultHandler.Count);
            Assert.Equal("wh.route4me.com", request.RequestUri.Host);
            Assert.Equal("https", request.RequestUri.Scheme);
            Assert.Equal("/modules/api/v5.0/address-book/addresses/job-tracker/status/" + escapedJobId,
                request.RequestUri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.False(request.HasBody);
            Assert.Equal("application/json", request.Accept);
            var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal(transport.ApiKey, query["api_key"]);
        }

        private sealed class JobTransport : IDisposable
        {
            private readonly HttpClient statusClient;
            private readonly HttpClient resultClient;

            internal string ApiKey { get; }
            internal Route4MeManagerV5 Manager { get; }
            internal RecordingHandler StatusHandler { get; }
            internal RecordingHandler ResultHandler { get; }

            internal JobTransport(HttpStatusCode code, string body, string location = null, string runningTime = null,
                string failure = null, string apiKey = "fixture-key")
            {
                const string authority = "https://wh.route4me.com";
                ApiKey = apiKey;
                StatusHandler = new RecordingHandler(code, body, location, runningTime, failure);
                ResultHandler = new RecordingHandler(HttpStatusCode.OK, "{\"status\":true}", null, null, null);
                statusClient = HttpClientHolderManager.CreateHttpClient(authority, StatusHandler, allowAutoRedirect: false);
                resultClient = HttpClientHolderManager.CreateHttpClient(authority, ResultHandler);
                Manager = new Route4MeManagerV5(apiKey,
                    _ => new HttpClientHolder(resultClient, "offline-address-book-status.invalid"), statusClient);
            }

            public void Dispose()
            {
                statusClient.Dispose();
                resultClient.Dispose();
            }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode code;
            private readonly string body;
            private readonly string location;
            private readonly string runningTime;
            private readonly string failure;

            internal int Count { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal bool HasBody { get; private set; }
            internal string Accept { get; private set; }
            internal TrackingStream BodyStream { get; private set; }

            internal RecordingHandler(HttpStatusCode code, string body, string location, string runningTime, string failure)
            {
                this.code = code;
                this.body = body;
                this.location = location;
                this.runningTime = runningTime;
                this.failure = failure;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Count++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();

                if (failure == "network") throw new HttpRequestException("fixture-private " + request.RequestUri);
                if (failure == "cancel") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));

                var response = new HttpResponseMessage(code);
                if (body != null)
                {
                    BodyStream = new TrackingStream(Encoding.UTF8.GetBytes(body));
                    response.Content = new StreamContent(BodyStream);
                }

                if (location != null) response.Headers.TryAddWithoutValidation("Location", location);
                if (runningTime != null)
                    response.Headers.TryAddWithoutValidation("X-R4M-Async-Job-Running-Time", runningTime);
                return Task.FromResult(response);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool WasDisposed { get; private set; }

            internal TrackingStream(byte[] bytes) : base(bytes)
            {
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) WasDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
