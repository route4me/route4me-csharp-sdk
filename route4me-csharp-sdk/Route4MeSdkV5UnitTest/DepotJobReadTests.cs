using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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

        [Fact]
        public void ViewsAllJobDetailsWithoutSendingTheConfiguredKey()
        {
            const string body = "[{\"id\":9007199254740993,\"locations\":[{\"lat\":0," +
                "\"lng\":0.1234567890123456789012345678}],\"depots\":[{\"name\":\"Fixture depot\"}]," +
                "\"creation_date\":\"2030-01-02T03:04:05Z\",\"future\":[false,null]},null]";
            using (var transport = new JobTransport(body))
            {
                var result = transport.Manager.ViewDepotJob(JobId, out var error);

                Assert.Empty(error);
                Assert.Equal(2, result.Count);
                Assert.Equal(9007199254740993L, (long)result[0]["id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result[0]["locations"][0]["lng"]);
                Assert.Equal("Fixture depot", (string)result[0]["depots"][0]["name"]);
                Assert.Equal(JTokenType.String, result[0]["creation_date"].Type);
                Assert.True(JToken.DeepEquals(JArray.Parse("[false,null]"), result[0]["future"]));
                Assert.Equal(JTokenType.Null, result[1].Type);
                AssertOutputRequest(transport, false, JobId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void DownloadsUnchangedBytesAndAllHeadersWithoutSendingTheConfiguredKey()
        {
            var bytes = new byte[] { 80, 75, 3, 4, 0, 255, 128 };
            const string contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            var disposition = new ContentDispositionHeaderValue("attachment") { FileName = "fixture.xlsx" };
            using (var transport = new JobTransport(null, status: 206, binaryBody: bytes, configure: response =>
            {
                response.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
                response.Content.Headers.ContentDisposition = disposition;
                response.Content.Headers.TryAddWithoutValidation("X-Content-Metadata", "future");
                response.Headers.TryAddWithoutValidation("X-Response-Metadata", new[] { "first", "second" });
                response.Headers.Location = new Uri("https://example.invalid/unused");
            }))
            {
                var result = transport.Manager.DownloadDepotJob(JobId, out var error);

                Assert.Empty(error);
                Assert.Equal(HttpStatusCode.PartialContent, result.StatusCode);
                Assert.Equal(bytes, result.RawBody);
                Assert.Equal(contentType, Assert.Single(result.Headers["content-type"]));
                Assert.Equal(disposition.ToString(), Assert.Single(result.Headers["CONTENT-DISPOSITION"]));
                Assert.Equal("future", Assert.Single(result.Headers["x-content-metadata"]));
                Assert.Equal(new[] { "first", "second" }, result.Headers["X-Response-Metadata"]);
                Assert.Equal("https://example.invalid/unused", Assert.Single(result.Headers["Location"]));
                AssertOutputRequest(transport, true, JobId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EncodesTheOutputIdAndAllowsAnUnconfiguredKey(bool download)
        {
            const string id = "0007 /?#%雪";
            using (var transport = new JobTransport("[]", key: null))
            {
                Assert.NotNull(ReadOutput(transport, download, id, out var error));
                Assert.Empty(error);
                AssertOutputRequest(transport, download, "0007%20%2F%3F%23%25%E9%9B%AA");
            }
        }

        [Theory]
        [InlineData("[]", true)]
        [InlineData("null", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void DistinguishesEmptyViewArrayAndAbsentBody(string body, bool expectArray)
        {
            using (var transport = new JobTransport(body, status: body == null ? 204 : 200))
            {
                var result = transport.Manager.ViewDepotJob(JobId, out var error);

                Assert.Empty(error);
                if (expectArray) Assert.Empty(result);
                else Assert.Null(result);
                AssertOutputRequest(transport, false, JobId);
            }
        }

        [Fact]
        public void ReturnsEmptyBytesForDownloadWithoutContent()
        {
            using (var transport = new JobTransport(null, 204))
            {
                var result = transport.Manager.DownloadDepotJob(JobId, out var error);

                Assert.Empty(error);
                Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
                Assert.Empty(result.RawBody);
                AssertOutputRequest(transport, true, JobId);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsInvalidIdsForBothOutputReads(string id)
        {
            using (var transport = new JobTransport(null))
            {
                Assert.Null(transport.Manager.ViewDepotJob(id, out var viewError));
                Assert.Null(transport.Manager.DownloadDepotJob(id, out var downloadError));
                Assert.Equal("A depot job ID other than a dot segment is required.", viewError);
                Assert.Equal(viewError, downloadError);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false, 302, "Depot job view request failed (HTTP 302).")]
        [InlineData(true, 302, "Depot job download request failed (HTTP 302).")]
        [InlineData(false, 404, "Depot job view request failed (HTTP 404).")]
        [InlineData(true, 404, "Depot job download request failed (HTTP 404).")]
        public void ReportsHttpErrorsWithoutEchoingOutputOrFollowingRedirect(bool download, int status, string expected)
        {
            using (var transport = new JobTransport("fixture-private", status))
            {
                Assert.Null(ReadOutput(transport, download, JobId, out var error));
                Assert.Equal(expected, error);
                AssertOutputRequest(transport, download, JobId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("{\"fixture-private\":true}")]
        [InlineData("[{\"fixture-private\":]}")]
        public void ReportsMalformedOrNonArrayViewResponses(string body)
        {
            using (var transport = new JobTransport(body))
            {
                Assert.Null(transport.Manager.ViewDepotJob(JobId, out var error));
                Assert.Equal("Depot job view response was not a JSON array.", error);
                AssertOutputRequest(transport, false, JobId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false, "network", "Depot job view request failed.")]
        [InlineData(true, "canceled", "Depot job download request was canceled or timed out.")]
        public void ReturnsFixedOutputTransportErrors(bool download, string failure, string expected)
        {
            using (var transport = new JobTransport(null, failure: failure))
            {
                Assert.Null(ReadOutput(transport, download, JobId, out var error));
                Assert.Equal(expected, error);
                AssertOutputRequest(transport, download, JobId);
            }
        }

        [Theory]
        [InlineData(false, Key)]
        [InlineData(false, null)]
        [InlineData(true, Key)]
        [InlineData(true, null)]
        public void ReadsPublicDepotMetadataWithoutSendingCredentials(bool documentation, string key)
        {
            var body = documentation
                ? "{\"swagger\":\"2.0\",\"info\":{\"title\":\"Depot API\"},\"paths\":{\"/job/\":{\"get\":{}}},\"x-date\":\"2030-01-02T03:04:05Z\"}"
                : "{\"channel\":\"fixture-channel\",\"revision\":9007199254740993,\"x-date\":\"2030-01-02T03:04:05Z\"}";
            using (var transport = new JobTransport(body, key: key))
            {
                var result = ReadDepotMetadata(transport, documentation, out var error);

                Assert.Empty(error);
                if (documentation)
                {
                    Assert.Equal("2.0", (string)result["swagger"]);
                    Assert.Equal("Depot API", (string)result["info"]["title"]);
                    Assert.NotNull(result["paths"]["/job/"]["get"]);
                }
                else
                {
                    Assert.Equal("fixture-channel", (string)result["channel"]);
                    Assert.Equal(9007199254740993L, (long)result["revision"]);
                }

                Assert.Equal(JTokenType.String, result["x-date"].Type);
                AssertDepotMetadataRequest(transport, documentation);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false, "[]", "Depot channel")]
        [InlineData(false, "{\"fixture-private\":]}", "Depot channel")]
        [InlineData(true, "[]", "Depot documentation")]
        [InlineData(true, "{\"fixture-private\":]}", "Depot documentation")]
        public void ReportsMalformedPublicDepotMetadata(bool documentation, string body, string operation)
        {
            using (var transport = new JobTransport(body))
            {
                Assert.Null(ReadDepotMetadata(transport, documentation, out var error));
                Assert.Equal(operation + " response was not a JSON object.", error);
                AssertDepotMetadataRequest(transport, documentation);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false, 302, "Depot channel")]
        [InlineData(false, 404, "Depot channel")]
        [InlineData(true, 302, "Depot documentation")]
        [InlineData(true, 404, "Depot documentation")]
        public void ReturnsFixedHttpFailuresWithoutFollowingDepotMetadataRedirects(
            bool documentation, int status, string operation)
        {
            using (var transport = new JobTransport("fixture-private", status,
                configure: response => response.Headers.Location = new Uri("https://example.invalid/unused")))
            {
                Assert.Null(ReadDepotMetadata(transport, documentation, out var error));
                Assert.Equal(operation + " request failed (HTTP " + status + ").", error);
                AssertDepotMetadataRequest(transport, documentation);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AllowsAbsentPublicDepotMetadata(bool documentation)
        {
            using (var transport = new JobTransport(null, status: 204))
            {
                Assert.Null(ReadDepotMetadata(transport, documentation, out var error));
                Assert.Empty(error);
                AssertDepotMetadataRequest(transport, documentation);
            }
        }

        [Theory]
        [InlineData("0")]
        [InlineData("1")]
        [InlineData("9007199254740993")]
        [InlineData("18446744073709551615")]
        public void ReadsExactlyOneTerritoryPageAndPreservesRawResponse(string page)
        {
            const string contentType = "application/octet-stream";
            var bytes = new byte[] { 0, 255, 128, 10, 32 };
            var location = new Uri("https://example.invalid/unused-page");
            using (var transport = new JobTransport(null, status: 206, binaryBody: bytes, configure: response =>
            {
                response.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
                response.Content.Headers.TryAddWithoutValidation("X-Fixture-Content", "opaque");
                response.Headers.TryAddWithoutValidation("X-Fixture-Response", new[] { "first", "second" });
                response.Headers.Location = location;
            }))
            {
                var result = transport.Manager.GetDepotTerritories(ulong.Parse(page, CultureInfo.InvariantCulture),
                    out var error);

                Assert.Empty(error);
                Assert.Equal(HttpStatusCode.PartialContent, result.StatusCode);
                Assert.Equal(bytes, result.RawBody);
                Assert.Equal(contentType, Assert.Single(result.Headers["CONTENT-TYPE"]));
                Assert.Equal("opaque", Assert.Single(result.Headers["x-fixture-content"]));
                Assert.Equal(new[] { "first", "second" }, result.Headers["x-fixture-response"]);
                Assert.Equal(location.OriginalString, Assert.Single(result.Headers["location"]));
                AssertTerritoryRequest(transport, page);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null, 204)]
        [InlineData("", 200)]
        public void ReturnsEmptyTerritoryBytesForAbsentOrEmptySuccessfulContent(string body, int status)
        {
            using (var transport = new JobTransport(body, status))
            {
                var result = transport.Manager.GetDepotTerritories(1, out var error);

                Assert.Empty(error);
                Assert.Equal((HttpStatusCode)status, result.StatusCode);
                Assert.Empty(result.RawBody);
                AssertTerritoryRequest(transport, "1");
            }
        }

        [Theory]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(400)]
        [InlineData(500)]
        public void ReportsFixedTerritoryHttpFailuresWithoutFollowingAnotherRequest(int status)
        {
            using (var transport = new JobTransport("fixture-private", status,
                configure: response => response.Headers.Location = new Uri("https://example.invalid/not-followed")))
            {
                Assert.Null(transport.Manager.GetDepotTerritories(1, out var error));
                Assert.Equal("Depot territory request failed (HTTP " + status + ").", error);
                AssertTerritoryRequest(transport, "1");
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAnApiKeyBeforeReadingTerritories(string key)
        {
            using (var transport = new JobTransport(null, key: key))
            {
                Assert.Null(transport.Manager.GetDepotTerritories(1, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData("network", "Depot territory request failed.")]
        [InlineData("canceled", "Depot territory request was canceled or timed out.")]
        public void UsesFixedTransportErrorsForTerritoryRequests(string failure, string expected)
        {
            using (var transport = new JobTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.GetDepotTerritories(1, out var error));
                Assert.Equal(expected, error);
                AssertTerritoryRequest(transport, "1");
            }
        }

        private static void AssertTerritoryRequest(JobTransport transport, string page)
        {
            AssertBodylessRequest(transport, "/depots/territory/api/v1.0/territory/");
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Equal(2, query.AllKeys.Length);
            Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
            Assert.Equal(page, Assert.Single(query.GetValues("page")));
        }

        private static JObject ReadDepotMetadata(JobTransport transport, bool documentation, out string error)
        {
            if (documentation) return transport.Manager.GetDepotDocumentation(out error);
            return transport.Manager.GetDepotChannel(out error);
        }

        private static void AssertDepotMetadataRequest(JobTransport transport, bool documentation)
        {
            AssertBodylessRequest(transport, documentation ? "/depots/docs/" : "/depots/api/v0.1/channel/");
            Assert.Empty(transport.Uri.Query);
        }

        private static object ReadOutput(JobTransport transport, bool download, string id, out string error)
        {
            if (download) return transport.Manager.DownloadDepotJob(id, out error);
            return transport.Manager.ViewDepotJob(id, out error);
        }

        private static void AssertOutputRequest(JobTransport transport, bool download, string escapedId)
        {
            var operation = download ? "download" : "view";
            AssertBodylessRequest(transport, "/depots/api/v0.1/job/" + operation + "/" + escapedId);
            Assert.Empty(transport.Uri.Query);
        }

        private static void AssertRequest(JobTransport transport, string escapedId)
        {
            AssertBodylessRequest(transport, "/depots/api/v0.1/jobs/" + escapedId);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Single(query.AllKeys);
            Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
        }

        private static void AssertBodylessRequest(JobTransport transport, string expectedPath)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://apps.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(expectedPath, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasContent);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.False(transport.HasAccept);
        }

        private sealed class JobTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly byte[] body;
            private readonly int status;
            private readonly string failure;
            private readonly Action<HttpResponseMessage> configure;

            internal JobTransport(string body, int status = 200, string key = Key, string failure = null,
                byte[] binaryBody = null, Action<HttpResponseMessage> configure = null)
            {
                this.body = binaryBody ?? (body == null ? null : Encoding.UTF8.GetBytes(body));
                this.status = status;
                this.failure = failure;
                this.configure = configure;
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
                    ResponseStream = new MemoryStream(body);
                    response.Content = new StreamContent(ResponseStream);
                }
                if (status == 302) response.Headers.Location = new Uri("https://example.invalid/not-followed");
                configure?.Invoke(response);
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
