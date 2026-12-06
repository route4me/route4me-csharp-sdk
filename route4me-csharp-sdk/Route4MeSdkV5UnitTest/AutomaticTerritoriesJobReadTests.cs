using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AutomaticTerritoriesJobReadTests
    {
        private const string JobId = "job/../ +?%雪";
        private const string ExampleKey = "synthetic +&?=/ key 日本語";
        private const string TrackerPath = "/modules/api/v5.0/automatic-territories/job-tracker/";

        [Fact]
        public void ReadsProcessingStatusAndPreservesTheCompleteBody()
        {
            const string body = " \r\n{\"status\":\"processing\",\"job_id\":\"synthetic\"," +
                "\"metadata\":{\"progress\":0,\"ratio\":0.1234567890123456789012345678,\"values\":[null,{},[]]}}\n";
            using (var transport = new JobTransport(HttpStatusCode.OK, body, "/unrelated"))
            {
                var response = transport.Manager.GetAutomaticTerritoriesJobStatus(JobId, out var error);

                Assert.Null(error);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal("processing", response.Status);
                Assert.Equal("/unrelated", response.Location);
                Assert.Equal(body, response.RawBody);
                AssertRequest(transport, "status");
            }
        }

        [Theory]
        [InlineData("/modules/api/v5.0/automatic-territories/job-tracker/result/other", "opaque \n")]
        [InlineData("https://redirect.invalid/automatic-territories", "")]
        [InlineData(null, "{\"future_key\":true}")]
        public void PreservesAStatusRedirectWithoutFollowingIt(string location, string body)
        {
            using (var transport = new JobTransport(HttpStatusCode.SeeOther, body, location))
            {
                var response = transport.Manager.GetAutomaticTerritoriesJobStatus(JobId, out var error);

                Assert.Null(error);
                Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
                Assert.Equal(location, response.Location);
                Assert.Equal(body, response.RawBody);
                Assert.Null(response.Status);
                AssertRequest(transport, "status");
            }
        }

        [Theory]
        [InlineData(" \r\n{\"clusters\":[{\"id\":9007199254740993,\"label\":\"Café 雪\"}],\"extra\":[null,{},[]]}\n ")]
        [InlineData("[{\"hull\":[[33.6,-118.4]],\"mode_specific\":true}]")]
        [InlineData("null")]
        [InlineData("12345678901234567890")]
        [InlineData("\"mode-specific\"")]
        public void ResultPreservesTheExactJsonTextWithoutAssumingAShape(string body)
        {
            using (var transport = new JobTransport(HttpStatusCode.OK, body))
            {
                Assert.Equal(body, transport.Manager.GetAutomaticTerritoriesJobResult(JobId, out var error));
                Assert.Null(error);
                AssertRequest(transport, "result");
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("{\"status\":null}")]
        public void MissingStatusIsNotInferredFromA200Response(string body)
        {
            using (var transport = new JobTransport(HttpStatusCode.OK, body))
            {
                var response = transport.Manager.GetAutomaticTerritoriesJobStatus(JobId, out var error);

                Assert.Null(error);
                Assert.Null(response.Status);
                Assert.Equal(body, response.RawBody);
                AssertRequest(transport, "status");
            }
        }

        [Theory]
        [InlineData(true, "")]
        [InlineData(true, "{")]
        [InlineData(true, "{\"status\":42}")]
        [InlineData(true, "[]")]
        [InlineData(false, "")]
        [InlineData(false, "not json")]
        [InlineData(false, "{}[]")]
        public void InvalidJsonReturnsAFixedError(bool readStatus, string body)
        {
            var operation = readStatus ? "status" : "result";
            using (var transport = new JobTransport(HttpStatusCode.OK, body))
            {
                Assert.Null(ReadJob(transport, JobId, readStatus, out var error));
                AssertError(error, "Automatic territories job " + operation + " response was not valid JSON.");
                AssertRequest(transport, operation);
            }
        }

        [Theory]
        [InlineData(true, HttpStatusCode.Redirect)]
        [InlineData(true, HttpStatusCode.Unauthorized)]
        [InlineData(false, HttpStatusCode.SeeOther)]
        [InlineData(false, HttpStatusCode.Conflict)]
        [InlineData(false, HttpStatusCode.InternalServerError)]
        public void HttpErrorsReturnTheStatusWithoutReturningTheBodyOrFollowingLocation(bool readStatus,
            HttpStatusCode statusCode)
        {
            var operation = readStatus ? "status" : "result";
            using (var transport = new JobTransport(statusCode, ExampleKey + " " + JobId, "https://redirect.invalid/"))
            {
                Assert.Null(ReadJob(transport, JobId, readStatus, out var error));
                var code = ((int)statusCode).ToString(CultureInfo.InvariantCulture);
                AssertError(error, "Automatic territories job " + operation + " request failed (HTTP " + code + ").");
                AssertRequest(transport, operation);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void InvalidJobIdFailsBeforeTransport(string jobId)
        {
            using (var transport = new JobTransport(HttpStatusCode.OK, "{}"))
            {
                Assert.Null(transport.Manager.GetAutomaticTerritoriesJobStatus(jobId, out var statusError));
                Assert.Null(transport.Manager.GetAutomaticTerritoriesJobResult(jobId, out var resultError));
                AssertError(statusError, "An automatic territories job ID other than a dot segment is required.");
                AssertError(resultError, "An automatic territories job ID other than a dot segment is required.");
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("send", "failed.")]
        [InlineData("read", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void TransportFailuresDoNotReturnRequestDetails(string failure, string message)
        {
            using (var transport = new JobTransport(HttpStatusCode.OK, "{}", failure: failure))
            {
                Assert.Null(transport.Manager.GetAutomaticTerritoriesJobResult(JobId, out var error));
                AssertError(error, "Automatic territories job result request " + message);
                AssertRequest(transport, "result");
            }
        }

        [Fact]
        public void ReadOmitsTheApiKeyWhenTheManagerHasNone()
        {
            using (var transport = new JobTransport(HttpStatusCode.OK, "{}", key: null))
            {
                Assert.Equal("{}", transport.Manager.GetAutomaticTerritoriesJobResult(JobId, out var error));
                Assert.Null(error);
                AssertRequest(transport, "result", key: null);
            }
        }

        private static object ReadJob(JobTransport transport, string jobId, bool readStatus, out ResultResponse error)
        {
            if (readStatus) return transport.Manager.GetAutomaticTerritoriesJobStatus(jobId, out error);
            return transport.Manager.GetAutomaticTerritoriesJobResult(jobId, out error);
        }

        private static void AssertError(ResultResponse error, string expected)
        {
            Assert.NotNull(error);
            Assert.False(error.Status);
            Assert.Contains(expected, Assert.Single(error.Messages["Error"]));
            Assert.DoesNotContain(ExampleKey, Assert.Single(error.Messages["Error"]));
        }

        private static void AssertRequest(JobTransport transport, string operation, string key = ExampleKey)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://wh.route4me.com", transport.RequestUri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(TrackerPath + operation + "/" + Uri.EscapeDataString(JobId), transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            Assert.Equal("application/json", Assert.Single(transport.Accept));
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.ClientTimeout);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            if (key == null)
            {
                Assert.Empty(query.AllKeys);
                return;
            }
            Assert.Equal("api_key", Assert.Single(query.AllKeys));
            Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class JobTransport : HttpMessageHandler
        {
            private readonly HttpStatusCode status;
            private readonly string body;
            private readonly string location;
            private readonly string failure;
            private readonly HttpClient client;
            internal Route4MeManagerV5 Manager { get; }
            internal TimeSpan ClientTimeout => client.Timeout;
            internal int RequestCount;
            internal Uri RequestUri;
            internal HttpMethod Method;
            internal string[] Accept;
            internal bool HasBody;
            internal bool HasAuthorization;

            internal JobTransport(HttpStatusCode status, string body, string location = null, string failure = null,
                string key = ExampleKey)
            {
                this.status = status;
                this.body = body;
                this.location = location;
                this.failure = failure;
                client = new HttpClient(this, false)
                {
                    BaseAddress = new Uri("https://wh.route4me.com"),
                    Timeout = TimeSpan.FromMinutes(30)
                };
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                Manager = new Route4MeManagerV5(key,
                    _ => throw new InvalidOperationException("Unexpected use of the redirecting transport."), client);
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.Select(value => value.MediaType).ToArray();
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                var detail = request.RequestUri.ToString();
                if (failure == "send")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException(detail));
                if (failure == "timeout")
                    return Task.FromException<HttpResponseMessage>(new TaskCanceledException(detail));

                var response = new HttpResponseMessage(status)
                {
                    Content = failure == "read"
                        ? (HttpContent)new UnreadableContent(detail)
                        : new StringContent(body, Encoding.UTF8, "application/json")
                };
                if (location != null) response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class UnreadableContent : HttpContent
        {
            private readonly string detail;

            internal UnreadableContent(string detail)
            {
                this.detail = detail;
            }

            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                return Task.FromException(new IOException(detail));
            }

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
