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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class PodWorkflowDeleteTests
    {
        [Theory]
        [InlineData(true, 200)]
        [InlineData(false, 409)]
        public void PreservesThePublishedStatusAndOtherJsonValues(bool status, int code)
        {
            var payload = "{\"status\":" + (status ? "true" : "false") + ",\"status_code\":" + code +
                ",\"is_success_status_code\":" + (status ? "true" : "false") +
                ",\"extra\":{\"reason\":null,\"at\":\"2026-12-04T10:15:30+02:00\"}}";
            using (var transport = new DeleteTransport(200, payload))
            {
                var result = transport.Manager.DeletePodWorkflow("test-guid", out var error);

                Assert.Null(error);
                Assert.Equal(status, (bool)result["status"]);
                Assert.Equal(code, (int)result["status_code"]);
                Assert.Equal(status, (bool)result["is_success_status_code"]);
                Assert.Equal(JTokenType.Null, result["extra"]["reason"].Type);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal("2026-12-04T10:15:30+02:00", (string)result["extra"]["at"]);
                AssertRequest(transport, "test-guid");
            }
        }

        [Fact]
        public void PreservesADataEnvelopeIfReturned()
        {
            const string payload = "{\"data\":{\"workflow_guid\":\"test-guid\",\"is_enabled\":false}}";
            using (var transport = new DeleteTransport(200, payload))
            {
                var result = transport.Manager.DeletePodWorkflow("test-guid", out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(JObject.Parse(payload), result));
                AssertRequest(transport, "test-guid");
            }
        }

        [Theory]
        [InlineData("127F0B5F-711A-4C1E-B705-96D85A859461", "127F0B5F-711A-4C1E-B705-96D85A859461")]
        [InlineData("opaque/id ?#&%+", "opaque%2Fid%20%3F%23%26%25%2B")]
        [InlineData("test-駅", "test-%E9%A7%85")]
        public void EncodesTheSuppliedGuidAsOnePathSegment(string workflowGuid, string segment)
        {
            using (var transport = new DeleteTransport(200, "{}"))
            {
                Assert.NotNull(transport.Manager.DeletePodWorkflow(workflowGuid, out var error));
                Assert.Null(error);
                AssertRequest(transport, segment);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t ")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentGuidsWithoutRequesting(string workflowGuid)
        {
            using (var transport = new DeleteTransport(200, "{}"))
            {
                Assert.Null(transport.Manager.DeletePodWorkflow(workflowGuid, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(200, "  \t\r\n")]
        [InlineData(200, "null")]
        [InlineData(204, "")]
        public void KeepsEmptyOrNullResponsesAsNull(int code, string payload)
        {
            using (var transport = new DeleteTransport(code, payload))
            {
                Assert.Null(transport.Manager.DeletePodWorkflow("test-guid", out var error));
                Assert.Null(error);
                AssertRequest(transport, "test-guid");
            }
        }

        [Theory]
        [InlineData(404, "{}")]
        [InlineData(409, "{}")]
        [InlineData(500, "{}")]
        [InlineData(200, "{\"malformed\": ]}")]
        [InlineData(200, "[]")]
        [InlineData(0, "{}")]
        public void ReportsHttpTransportAndJsonFailures(int code, string payload)
        {
            using (var transport = new DeleteTransport(code, payload))
            {
                Assert.Null(transport.Manager.DeletePodWorkflow("test-guid", out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertRequest(transport, "test-guid");
            }
        }

        private static void AssertRequest(DeleteTransport transport, string segment)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal(HttpMethod.Delete, transport.Method);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("wh.route4me.com", transport.Uri.Host);
            Assert.Equal("/modules/api/v5.0/workflows/" + segment, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Bytes);
            Assert.Null(transport.ContentType);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class DeleteTransport : HttpMessageHandler
        {
            private readonly int code;
            private readonly string payload;
            private readonly HttpClient client;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string ContentType { get; private set; }
            internal byte[] Bytes { get; private set; }

            internal DeleteTransport(int code, string payload)
            {
                this.code = code;
                this.payload = payload;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline-pod-workflow-delete.invalid"));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Bytes = request.Content == null ? Array.Empty<byte>() :
                    await request.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                if (code == 0) throw new HttpRequestException("Fixture transport failure.");

                return new HttpResponseMessage((HttpStatusCode)code)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
