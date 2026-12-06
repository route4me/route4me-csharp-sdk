using System;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaAnalysisDownloadTests
    {
        private const string ApiKey = "fixture +%2F/?&#= café 日本語";
        private const string AnalysisPath = "/api/v1/analysis";
        private const string MemberPath = "/download/report";
        private const string ComparisonPath = "/routes_comparison/fixture/download/report";
        private const string SpreadsheetMime =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string RouteId = "../route/?+%2F# café 日本語";
        private const string LargeInteger = "184467440737095516160";

        [Fact]
        public void DownloadsMemberReportWithExactIntegersFormatAndBytes()
        {
            var payload = new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0x00, 0xFF, 0x0D, 0x0A };
            const string format = " XLS+&%# 日本語 ";
            var large = BigInteger.Parse(LargeInteger, CultureInfo.InvariantCulture);
            var originalCulture = CultureInfo.CurrentCulture;
            var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
            culture.NumberFormat.NegativeSign = "minus";
            try
            {
                CultureInfo.CurrentCulture = culture;
                using (var transport = new DownloadTransport(payload))
                {
                    var result = transport.Manager.DownloadOaAnalysisReport(large, BigInteger.Zero, -large,
                        format, out var error);

                    Assert.Equal(string.Empty, error);
                    Assert.Equal(payload, result);
                    Assert.False(transport.ResponseStream.CanRead);
                    var query = AssertGet(transport, MemberPath, 5);
                    Assert.Equal(LargeInteger, Assert.Single(query.GetValues("member_id")));
                    Assert.Equal("0", Assert.Single(query.GetValues("from_ts")));
                    Assert.Equal("-" + LargeInteger, Assert.Single(query.GetValues("trim_ts")));
                    Assert.Equal(format, Assert.Single(query.GetValues("format")));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        [Fact]
        public void DownloadsComparisonWithTheSameIdEncodedSeparatelyInPathAndQuery()
        {
            var payload = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x00, 0xFF, 0x80 };
            using (var transport = new DownloadTransport(payload))
            {
                var result = transport.Manager.DownloadOaAnalysisRoutesComparisonReport(RouteId, "xlsx+custom",
                    out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(payload, result);
                Assert.False(transport.ResponseStream.CanRead);
                var path = "/routes_comparison/" + Uri.EscapeDataString(RouteId) + "/download/report";
                var query = AssertGet(transport, path, 3);
                Assert.Equal(RouteId, Assert.Single(query.GetValues("analyzed_route_id")));
                Assert.Equal("xlsx+custom", Assert.Single(query.GetValues("format")));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BothDownloadsSendAnExplicitEmptyFormat(bool comparison)
        {
            using (var transport = new DownloadTransport(new byte[] { 0xFF }))
            {
                var result = Download(transport.Manager, comparison, "", out var error);

                Assert.Equal(string.Empty, error);
                Assert.Single(result);
                var query = AssertGet(transport, comparison ? ComparisonPath : MemberPath, comparison ? 3 : 5);
                Assert.Equal(string.Empty, Assert.Single(query.GetValues("format")));
            }
        }

        [Fact]
        public void ComparisonDoesNotNormalizeFormatWhitespace()
        {
            const string format = " xls ";
            using (var transport = new DownloadTransport(new byte[] { 0xFF }))
            {
                Assert.NotNull(transport.Manager.DownloadOaAnalysisRoutesComparisonReport("fixture", format,
                    out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(format, Assert.Single(AssertGet(transport, ComparisonPath, 3).GetValues("format")));
            }
        }

        [Fact]
        public void MissingFormatsAreRejectedBeforeEitherDownload()
        {
            using (var transport = new DownloadTransport(Array.Empty<byte>()))
            {
                Assert.Null(transport.Manager.DownloadOaAnalysisReport(0, 0, 0, null, out var memberError));
                Assert.Null(transport.Manager.DownloadOaAnalysisRoutesComparisonReport("fixture", null, out var routeError));
                Assert.Equal("An OA analysis report format is required.", memberError);
                Assert.Equal(memberError, routeError);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("..")]
        public void InvalidComparisonIdsDoNotReachTheTransport(string id)
        {
            using (var transport = new DownloadTransport(Array.Empty<byte>()))
            {
                Assert.Null(transport.Manager.DownloadOaAnalysisRoutesComparisonReport(id, "xls", out var error));
                Assert.Equal("An analyzed route ID other than a dot segment is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void BothDownloadsRequireTheOperationalAssessmentApiKey(string key)
        {
            using (var transport = new DownloadTransport(Array.Empty<byte>(), apiKey: key))
            {
                Assert.Null(transport.Manager.DownloadOaAnalysisReport(0, 0, 0, "xls", out var memberError));
                Assert.Null(transport.Manager.DownloadOaAnalysisRoutesComparisonReport("fixture", "xls", out var routeError));
                Assert.Equal("An Operational Assessment API key is required.", memberError);
                Assert.Equal(memberError, routeError);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EmptySuccessfulDownloadsReturnAnEmptyArray(bool comparison)
        {
            using (var transport = new DownloadTransport(Array.Empty<byte>(), withoutContent: comparison))
            {
                var result = Download(transport.Manager, comparison, "xls", out var error);

                Assert.Equal(string.Empty, error);
                Assert.Empty(result);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
                AssertGet(transport, comparison ? ComparisonPath : MemberPath, comparison ? 3 : 5);
            }
        }

        [Theory]
        [InlineData(302, null, "OA analysis download failed (HTTP 302).")]
        [InlineData(403, null, "OA analysis download failed (HTTP 403).")]
        [InlineData(503, null, "OA analysis download failed (HTTP 503).")]
        [InlineData(200, "network", "OA analysis download failed.")]
        [InlineData(200, "canceled", "OA analysis download was canceled or timed out.")]
        public void DownloadFailuresNeverExposeTheResponseOrCredentials(int status, string failure, string expected)
        {
            var payload = Encoding.UTF8.GetBytes("fixture-secret " + ApiKey);
            using (var transport = new DownloadTransport(payload, status: (HttpStatusCode)status, failure: failure))
            {
                Assert.Null(transport.Manager.DownloadOaAnalysisRoutesComparisonReport("fixture", "xls", out var error));
                Assert.Equal(expected, error);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
                AssertGet(transport, ComparisonPath, 3);
            }
        }

        private static byte[] Download(Route4MeManager manager, bool comparison, string format, out string error)
        {
            return comparison
                ? manager.DownloadOaAnalysisRoutesComparisonReport("fixture", format, out error)
                : manager.DownloadOaAnalysisReport(0, 0, 0, format, out error);
        }

        private static NameValueCollection AssertGet(DownloadTransport transport, string path, int expectedQueryCount)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(AnalysisPath + path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal(SpreadsheetMime, transport.Accept);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(expectedQueryCount, query.Count);
            Assert.Equal(ApiKey, Assert.Single(query.GetValues("api_key")));
            return query;
        }

        private sealed class DownloadTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly byte[] payload;
            private readonly HttpStatusCode status;
            private readonly string failure;
            private readonly bool withoutContent;

            internal DownloadTransport(byte[] payload, string apiKey = ApiKey, HttpStatusCode status = HttpStatusCode.OK,
                string failure = null, bool withoutContent = false)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                this.withoutContent = withoutContent;
                client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(apiKey, client);
            }

            internal Route4MeManager Manager { get; }
            internal int Calls { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasBody { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal Stream ResponseStream { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                if (failure == "network")
                    throw new HttpRequestException("fixture-secret " + request.RequestUri.Query);

                var response = new HttpResponseMessage(status);
                if (status == HttpStatusCode.Found)
                    response.Headers.Location = new Uri("https://offline.invalid/never-follow");
                if (!withoutContent)
                {
                    ResponseStream = new MemoryStream(payload);
                    response.Content = new StreamContent(ResponseStream);
                    response.Content.Headers.ContentType =
                        new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
                }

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
