using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleJobReadsTests
    {
        private const string JobId = "fixture-job-id";
        private const string Prefix = "/modules/api/v5.0/vehicles/job-tracker/";

        [Theory]
        [InlineData(false, 202, "{\"status\":\"processing\",\"future\":[0,false]}")]
        [InlineData(true, 202, "{\"result\":\"accepted\",\"future\":null}")]
        [InlineData(false, 200, "{\"status\":true,\"code\":200}")]
        [InlineData(true, 200, "{\"data\":{\"vehicle_id\":9007199254740993}}")]
        public void KeepsTheCompleteDocumentAndActualHttpStatus(bool result, int status, string payload)
        {
            using (var transport = new JobTransport(status, payload))
            {
                var body = Read(transport, result, JobId, out var code, out var error);

                Assert.Null(error);
                Assert.Equal<HttpStatusCode?>((HttpStatusCode)status, code);
                Assert.True(JToken.DeepEquals(JObject.Parse(payload), body));
                Assert.Equal(Prefix + (result ? "result/" : "status/") + JobId, transport.RequestUri.AbsolutePath);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.False(transport.HasBody);
                Assert.Equal(1, transport.CallCount);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café %26")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheJobPathAndConfiguredQueryKeyOnce(string apiKey)
        {
            const string opaqueId = "order /?&=+# café %26";
            using (var transport = new JobTransport(202, "{}", apiKey))
            {
                Assert.NotNull(transport.Manager.GetVehicleJobStatus(opaqueId, out _, out var error));
                Assert.Null(error);
                Assert.Equal(Prefix + "status/" + Uri.EscapeDataString(opaqueId), transport.RequestUri.AbsolutePath);
                Assert.Empty(transport.RequestUri.Fragment);

                var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
                if (string.IsNullOrEmpty(apiKey))
                    Assert.Empty(query.AllKeys);
                else
                {
                    Assert.Single(query.AllKeys);
                    Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
                }
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentJobIds(string jobId)
        {
            using (var transport = new JobTransport(200, "{}"))
            {
                Assert.Null(transport.Manager.GetVehicleJobResult(jobId, out var code, out var error));
                Assert.Null(code);
                Assert.Contains("vehicle job ID", Assert.Single(error.Messages["Error"]));
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.CallCount);
            }
        }

        [Theory]
        [InlineData(204, "")]
        [InlineData(202, " \t\r\n")]
        [InlineData(200, "null")]
        [InlineData(202, "")]
        public void EmptySuccessfulResponsesKeepTheirHttpStatus(int status, string payload)
        {
            using (var transport = new JobTransport(status, payload))
            {
                Assert.Null(transport.Manager.GetVehicleJobResult(JobId, out var code, out var error));
                Assert.Equal<HttpStatusCode?>((HttpStatusCode)status, code);
                Assert.Null(error);
            }
        }

        [Theory]
        [InlineData(406, "{\"status\":false,\"messages\":{\"job_id\":[\"Fixture rejected\"]}}", "job_id", "Fixture rejected")]
        [InlineData(404, "Fixture not found", "Response", "Fixture not found")]
        public void KeepsHttpStatusAndExistingErrorDetails(int status, string payload, string key, string detail)
        {
            using (var transport = new JobTransport(status, payload))
            {
                Assert.Null(transport.Manager.GetVehicleJobResult(JobId, out var code, out var error));
                Assert.Equal<HttpStatusCode?>((HttpStatusCode)status, code);
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Equal(detail, Assert.Single(error.Messages[key]));
                Assert.Equal(1, transport.CallCount);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{broken")]
        public void InvalidJsonKeepsTheObservedHttpStatus(string payload)
        {
            using (var transport = new JobTransport(202, payload))
            {
                Assert.Null(transport.Manager.GetVehicleJobStatus(JobId, out var code, out var error));
                Assert.Equal<HttpStatusCode?>(HttpStatusCode.Accepted, code);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void TransportFailureHasNoHttpStatus()
        {
            using (var transport = new JobTransport(0, ""))
            {
                Assert.Null(transport.Manager.GetVehicleJobStatus(JobId, out var code, out var error));
                Assert.Null(code);
                Assert.Contains("Fixture transport failure", Assert.Single(error.Messages["Error"]));
                Assert.Equal(1, transport.CallCount);
            }
        }

        private static JObject Read(JobTransport transport, bool result, string jobId,
            out HttpStatusCode? code, out ResultResponse error)
        {
            return result
                ? transport.Manager.GetVehicleJobResult(jobId, out code, out error)
                : transport.Manager.GetVehicleJobStatus(jobId, out code, out error);
        }

        private sealed class JobTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly int status;
            private readonly string payload;

            internal Route4MeManagerV5 Manager { get; }
            internal string Authority { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal bool HasBody { get; private set; }
            internal int CallCount { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal JobTransport(int status, string payload, string apiKey = "fixture-key")
            {
                this.status = status;
                this.payload = payload;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5(apiKey, authority =>
                {
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-vehicle-jobs.invalid");
                });
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                CallCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                if (status == 0) throw new HttpRequestException("Fixture transport failure");

                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StreamContent(ResponseStream)
                });
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
