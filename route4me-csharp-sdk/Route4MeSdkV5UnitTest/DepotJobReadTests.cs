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
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DepotJobReadTests
    {
        private const string Key = "fixture key +/?&#% 雪";
        private const string JobId = "0007";

        [Fact]
        public void ReturnsAllRecordsAndFieldsForASingleJobId()
        {
            const string body = "[{\"id\":9007199254740993,\"name\":\"Fixture job\"," +
                "\"creation_date\":\"2030-01-02T03:04:05Z\",\"status\":\"in progress\"," +
                "\"elapsed_time\":0.1234567890123456789012345678,\"locations_count\":2," +
                "\"extra\":[false,null]}, {\"id\":8,\"name\":\"Second row\"}]";

            using (var transport = new JobTransport(body))
            {
                var result = transport.Manager.GetDepotJob(JobId, out var error);

                Assert.Empty(error);
                Assert.Equal(2, result.Count);
                Assert.Equal(9007199254740993L, (long)result[0]["id"]);
                Assert.Equal("Fixture job", (string)result[0]["name"]);
                Assert.Equal(JTokenType.String, result[0]["creation_date"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", (string)result[0]["creation_date"]);
                Assert.Equal("in progress", (string)result[0]["status"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result[0]["elapsed_time"]);
                Assert.Equal(2, (int)result[0]["locations_count"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[false,null]"), result[0]["extra"]));
                Assert.Equal("Second row", (string)result[1]["name"]);
                AssertRequest(transport, JobId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("0007", "0007")]
        [InlineData("184467440737095516160", "184467440737095516160")]
        [InlineData("job /?#%雪", "job%20%2F%3F%23%25%E9%9B%AA")]
        public void SendsTextIdsAsOnePathSegmentAndOnlyTheConfiguredKey(string id, string escapedId)
        {
            using (var transport = new JobTransport("[]"))
            {
                Assert.Empty(transport.Manager.GetDepotJob(id, out var error));
                Assert.Empty(error);
                AssertRequest(transport, escapedId);
            }
        }

        [Theory]
        [InlineData("[]", true)]
        [InlineData("null", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void KeepsEmptyArrayAndAbsentSuccessDistinct(string body, bool expectArray)
        {
            using (var transport = new JobTransport(body, status: body == null ? 204 : 200))
            {
                var result = transport.Manager.GetDepotJob(JobId, out var error);

                Assert.Empty(error);
                if (expectArray) Assert.Empty(result);
                else Assert.Null(result);
                AssertRequest(transport, JobId);
            }
        }

        [Theory]
        [InlineData("{\"internal\":\"fixture-private-response\"}")]
        [InlineData("[{\"fixture-private-response\":]}")]
        public void ReportsInvalidOrNonArrayJsonWithoutEchoingTheBody(string body)
        {
            using (var transport = new JobTransport(body))
            {
                Assert.Null(transport.Manager.GetDepotJob(JobId, out var error));
                Assert.Equal("Depot job response was not a JSON array.", error);
                AssertRequest(transport, JobId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(302)]
        [InlineData(401)]
        [InlineData(404)]
        public void ReportsHttpFailuresWithoutEchoingTheRequestOrResponse(int status)
        {
            using (var transport = new JobTransport("fixture-private-response", status))
            {
                Assert.Null(transport.Manager.GetDepotJob(JobId, out var error));
                Assert.Equal("Depot job request failed (HTTP " + status + ").", error);
                AssertRequest(transport, JobId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentIdsBeforeSending(string id)
        {
            using (var transport = new JobTransport("[]"))
            {
                Assert.Null(transport.Manager.GetDepotJob(id, out var error));
                Assert.Equal("A depot job ID other than a dot segment is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAnApiKeyBeforeSending(string key)
        {
            using (var transport = new JobTransport("[]", key: key))
            {
                Assert.Null(transport.Manager.GetDepotJob(JobId, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false, "Depot job request failed.")]
        [InlineData(true, "Depot job request was canceled or timed out.")]
        public void ReportsFixedTransportErrors(bool canceled, string expected)
        {
            using (var transport = new JobTransport(null, failure: canceled ? "canceled" : "network"))
            {
                Assert.Null(transport.Manager.GetDepotJob(JobId, out var error));
                Assert.Equal(expected, error);
                AssertRequest(transport, JobId);
            }
        }

        private static void AssertRequest(JobTransport transport, string escapedId)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://apps.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/depots/api/v0.1/jobs/" + escapedId, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasContent);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.False(transport.HasAccept);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Single(query.AllKeys);
            Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class JobTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string body;
            private readonly int status;
            private readonly string failure;

            internal JobTransport(string body, int status = 200, string key = Key, string failure = null)
            {
                this.body = body;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: null, depotJobClientOverride: client);
            }

            internal Route4MeManager Manager { get; }
            internal int Calls { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HasContent { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasAccept { get; private set; }
            internal Stream ResponseStream { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasContent = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasAccept = request.Headers.Accept.Count != 0;
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                if (failure == "network")
                    throw new HttpRequestException("fixture-private " + Uri.Query);

                var response = new HttpResponseMessage((HttpStatusCode)status);
                if (body != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(body));
                    response.Content = new StreamContent(ResponseStream);
                }
                if (status == 302) response.Headers.Location = new Uri("https://example.invalid/not-followed");
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
