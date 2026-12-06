using System;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaAnalysisReadTests
    {
        private const string ApiKey = "fixture +%2F/?&#= café 日本語";
        private const string AnalysisPath = "/api/v1/analysis";
        private const string OpaqueId = "../id/?+%2F# café 日本語";
        private const string LargeInteger = "184467440737095516160";
        private const string SummaryJson = "{\"metadata\":{\"r4m_api_key\":\"fixture-returned-value\"," +
            "\"date\":\"2030-01-02T03:04:05Z\",\"route_value\":" + LargeInteger + "},\"savings_summary\":{}," +
            "\"aggregate_analysis_summary\":{\"decimal\":0.1234567890123456789012345678,\"unknown\":[false,null]}," +
            "\"future\":{\"version\":1}}";

        [Theory]
        [InlineData("report", "/report/", false)]
        [InlineData("original", "/summary/", true)]
        [InlineData("analyzed", "/route/", false)]
        public void ReadsTheDistinctIdPathAndKeepsTheWholeSummary(string operation, string path, bool hasRange)
        {
            using (var transport = new AnalysisTransport(SummaryJson))
            {
                var options = AllFlags();
                var result = ReadById(transport.Manager, operation, OpaqueId, out var error, options);

                Assert.Equal(string.Empty, error);
                AssertSummary(result);
                Assert.False(transport.ResponseStream.CanRead);
                var query = AssertGet(transport, path + Uri.EscapeDataString(OpaqueId), hasRange ? 8 : 6);
                AssertFlags(query);
                if (hasRange) AssertRange(query);
                else
                {
                    Assert.Null(query.GetValues("from_ts"));
                    Assert.Null(query.GetValues("trim_ts"));
                }
            }
        }

        [Fact]
        public void ReadsTheMemberSummaryWithOptionalFlagsAndAnExactMemberId()
        {
            var memberId = BigInteger.Parse(LargeInteger, CultureInfo.InvariantCulture);
            using (var transport = new AnalysisTransport(SummaryJson))
            {
                var result = transport.Manager.GetOaAnalysisMemberSummary(memberId, out var error, AllFlags());

                Assert.Equal(string.Empty, error);
                AssertSummary(result);
                var query = AssertGet(transport, "/summary", 9);
                Assert.Equal(LargeInteger, Assert.Single(query.GetValues("member_id")));
                AssertFlags(query);
                AssertRange(query);
            }
        }

        [Fact]
        public void MonitoringAlwaysSendsFourIntegersAndPreservesPaginationAndData()
        {
            var previousCulture = CultureInfo.CurrentCulture;
            var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
            culture.NumberFormat.NegativeSign = "minus";
            try
            {
                CultureInfo.CurrentCulture = culture;
                var large = BigInteger.Parse(LargeInteger, CultureInfo.InvariantCulture);
                const string json = "{\"data\":[{\"routes\":0,\"distance_saving\":1.25}],\"recordsFiltered\":1," +
                    "\"recordsTotal\":" + LargeInteger + ",\"next\":null}";
                using (var transport = new AnalysisTransport(json))
                {
                    var result = transport.Manager.GetOaAnalysisMonitoring(BigInteger.Zero, large, BigInteger.Zero,
                        -large, out var error);

                    Assert.Equal(string.Empty, error);
                    var row = Assert.Single(Assert.IsType<JArray>(result["data"]));
                    Assert.Equal(0, (int)row["routes"]);
                    Assert.Equal(1.25m, (decimal)row["distance_saving"]);
                    Assert.Equal(1, (int)result["recordsFiltered"]);
                    Assert.Equal(LargeInteger, result["recordsTotal"].ToString(Formatting.None));
                    Assert.Equal(JTokenType.Null, result["next"].Type);
                    Assert.False(transport.ResponseStream.CanRead);
                    var query = AssertGet(transport, "/monitoring", 5);
                    Assert.Equal("0", Assert.Single(query.GetValues("start")));
                    Assert.Equal(LargeInteger, Assert.Single(query.GetValues("length")));
                    Assert.Equal("0", Assert.Single(query.GetValues("ts_from")));
                    Assert.Equal("-" + LargeInteger, Assert.Single(query.GetValues("ts_to")));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("report", "/report/fixture", 1)]
        [InlineData("member", "/summary", 2)]
        [InlineData("original", "/summary/fixture", 1)]
        [InlineData("analyzed", "/route/fixture", 1)]
        public void MissingOptionsDoNotAddFilters(string operation, string path, int expectedQueryCount)
        {
            using (var transport = new AnalysisTransport("{}"))
            {
                string error;
                var result = operation == "member"
                    ? transport.Manager.GetOaAnalysisMemberSummary(17, out error)
                    : ReadById(transport.Manager, operation, "fixture", out error);

                Assert.Equal(string.Empty, error);
                Assert.Empty(result);
                var query = AssertGet(transport, path, expectedQueryCount);
                if (operation == "member") Assert.Equal("17", Assert.Single(query.GetValues("member_id")));
            }
        }

        [Fact]
        public void RangeOptionsMayOmitEitherBoundIndependently()
        {
            using (var member = new AnalysisTransport("{}"))
            using (var originalRoute = new AnalysisTransport("{}"))
            {
                Assert.NotNull(member.Manager.GetOaAnalysisMemberSummary(0, out var memberError,
                    new OaAnalysisSummaryRangeOptions { FromTimestamp = 0 }));
                Assert.NotNull(originalRoute.Manager.GetOaAnalysisOriginalRouteSummary("fixture", out var routeError,
                    new OaAnalysisSummaryRangeOptions { TrimTimestamp = 0 }));
                Assert.Equal(string.Empty, memberError);
                Assert.Equal(string.Empty, routeError);

                var memberQuery = AssertGet(member, "/summary", 3);
                Assert.Equal("0", Assert.Single(memberQuery.GetValues("from_ts")));
                Assert.Null(memberQuery.GetValues("trim_ts"));
                var originalQuery = AssertGet(originalRoute, "/summary/fixture", 2);
                Assert.Equal("0", Assert.Single(originalQuery.GetValues("trim_ts")));
                Assert.Null(originalQuery.GetValues("from_ts"));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("..")]
        public void InvalidIdsDoNotReachTheTransport(string id)
        {
            using (var transport = new AnalysisTransport("{}"))
            {
                Assert.Null(transport.Manager.GetOaAnalysisReport(id, out var reportError));
                Assert.Null(transport.Manager.GetOaAnalysisOriginalRouteSummary(id, out var originalError));
                Assert.Null(transport.Manager.GetOaAnalysisAnalyzedRouteSummary(id, out var analyzedError));
                Assert.Equal("An OA analysis ID other than a dot segment is required.", reportError);
                Assert.Equal(reportError, originalError);
                Assert.Equal(reportError, analyzedError);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void AllReadsRequireTheOaApiKey(string apiKey)
        {
            using (var transport = new AnalysisTransport("{}", apiKey: apiKey))
            {
                Assert.Null(transport.Manager.GetOaAnalysisReport("report", out var reportError));
                Assert.Null(transport.Manager.GetOaAnalysisMonitoring(0, 0, 0, 0, out var monitoringError));
                Assert.Null(transport.Manager.GetOaAnalysisMemberSummary(0, out var memberError));
                Assert.Null(transport.Manager.GetOaAnalysisOriginalRouteSummary("route", out var originalError));
                Assert.Null(transport.Manager.GetOaAnalysisAnalyzedRouteSummary("route", out var analyzedError));
                Assert.Equal("An Operational Assessment API key is required.", reportError);
                Assert.Equal(reportError, monitoringError);
                Assert.Equal(reportError, memberError);
                Assert.Equal(reportError, originalError);
                Assert.Equal(reportError, analyzedError);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("fixture-secret", 302, false, "OA analysis request failed (HTTP 302).")]
        [InlineData("fixture-secret", 403, false, "OA analysis request failed (HTTP 403).")]
        [InlineData("{\"fixture-secret\":]", 200, false, "OA analysis response was not a JSON object.")]
        [InlineData("[]", 200, false, "OA analysis response was not a JSON object.")]
        [InlineData("{}", 200, true, "OA analysis request failed.")]
        public void FailuresDoNotExposeCredentialsOrResponsePayloads(string payload, int status, bool transportFailure,
            string expected)
        {
            using (var transport = new AnalysisTransport(payload, status: (HttpStatusCode)status,
                transportFailure: transportFailure))
            {
                Assert.Null(transport.Manager.GetOaAnalysisReport("fixture", out var error));
                Assert.Equal(expected, error);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
                AssertGet(transport, "/report/fixture", 1);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void EmptyOrNullRepliesReturnNullWithoutAnError(string payload)
        {
            using (var transport = new AnalysisTransport(payload))
            {
                Assert.Null(transport.Manager.GetOaAnalysisReport("fixture", out var error));
                Assert.Equal(string.Empty, error);
                AssertGet(transport, "/report/fixture", 1);
            }
        }

        private static JObject ReadById(Route4MeManager manager, string operation, string id, out string error,
            OaAnalysisSummaryRangeOptions options = null)
        {
            switch (operation)
            {
                case "report": return manager.GetOaAnalysisReport(id, out error, options);
                case "original": return manager.GetOaAnalysisOriginalRouteSummary(id, out error, options);
                case "analyzed": return manager.GetOaAnalysisAnalyzedRouteSummary(id, out error, options);
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static OaAnalysisSummaryRangeOptions AllFlags()
        {
            var large = BigInteger.Parse(LargeInteger, CultureInfo.InvariantCulture);
            return new OaAnalysisSummaryRangeOptions
            {
                ShowSavings = 0,
                ShowBusinessSummary = 1,
                ShowLocationAnalysisSummary = -1,
                ShowLocationAnalysis = large,
                ShowDetailedRoutesAnalysis = 2,
                FromTimestamp = 0,
                TrimTimestamp = -large
            };
        }

        private static void AssertSummary(JObject result)
        {
            var metadata = result["metadata"];
            Assert.Equal("fixture-returned-value", (string)metadata["r4m_api_key"]);
            Assert.Equal(JTokenType.String, metadata["date"].Type);
            Assert.Equal("2030-01-02T03:04:05Z", (string)metadata["date"]);
            Assert.Equal(LargeInteger, metadata["route_value"].ToString(Formatting.None));
            Assert.Empty((JObject)result["savings_summary"]);
            Assert.Equal(0.1234567890123456789012345678m, (decimal)result["aggregate_analysis_summary"]["decimal"]);
            Assert.Equal(JTokenType.Null, result["aggregate_analysis_summary"]["unknown"][1].Type);
            Assert.Equal(1, (int)result["future"]["version"]);
        }

        private static void AssertFlags(NameValueCollection query)
        {
            Assert.Equal("0", Assert.Single(query.GetValues("show_savings")));
            Assert.Equal("1", Assert.Single(query.GetValues("show_business_summary")));
            Assert.Equal("-1", Assert.Single(query.GetValues("show_location_analysis_summary")));
            Assert.Equal(LargeInteger, Assert.Single(query.GetValues("show_location_analysis")));
            Assert.Equal("2", Assert.Single(query.GetValues("show_detailed_routes_analysis")));
        }

        private static void AssertRange(NameValueCollection query)
        {
            Assert.Equal("0", Assert.Single(query.GetValues("from_ts")));
            Assert.Equal("-" + LargeInteger, Assert.Single(query.GetValues("trim_ts")));
        }

        private static NameValueCollection AssertGet(AnalysisTransport transport, string path, int queryCount)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(AnalysisPath + path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasBody);
            Assert.Null(transport.Authorization);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(queryCount, query.Count);
            Assert.Equal(ApiKey, Assert.Single(query.GetValues("api_key")));
            return query;
        }

        private sealed class AnalysisTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly bool transportFailure;
            private readonly HttpClient client;

            internal AnalysisTransport(string payload, string apiKey = ApiKey, HttpStatusCode status = HttpStatusCode.OK,
                bool transportFailure = false)
            {
                this.payload = payload;
                this.status = status;
                this.transportFailure = transportFailure;
                client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(apiKey, client);
            }

            internal Route4MeManager Manager { get; }
            internal int RequestCount { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string Accept { get; private set; }
            internal string Authorization { get; private set; }
            internal bool HasBody { get; private set; }
            internal Stream ResponseStream { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                Authorization = request.Headers.Authorization?.ToString();
                HasBody = request.Content != null;
                if (transportFailure) throw new HttpRequestException("fixture-secret " + ApiKey);

                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                var response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                if (status == HttpStatusCode.Redirect)
                    response.Headers.Location = new Uri("https://offline.invalid/never-follow");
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
