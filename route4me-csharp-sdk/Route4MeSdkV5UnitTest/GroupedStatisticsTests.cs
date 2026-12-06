using System;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class GroupedStatisticsTests
    {
        [Theory]
        [InlineData(GroupedStatistic.GpsTracksReceived, "gps-track/received")]
        [InlineData(GroupedStatistic.AnalysisSessionsCreated, "analysis-session/created")]
        [InlineData(GroupedStatistic.DepotsDetected, "depot/detected")]
        [InlineData(GroupedStatistic.RoutesCreated, "route/created")]
        [InlineData(GroupedStatistic.RouteDestinationsCreated, "route-destination/created")]
        [InlineData(GroupedStatistic.StopsDetected, "stop/detected")]
        [InlineData(GroupedStatistic.TelematicsConnectionsCreated, "telematic-connection/created")]
        public void SendsTheExactMetricAndReturnsTheCompleteResponse(GroupedStatistic statistic, string segment)
        {
            const string json =
                "{\"data\":[{\"time\":\"2026-12-06T10:15:30+02:00\",\"counter\":9007199254740993}," +
                "{\"time\":1526736068,\"counter\":0,\"extra\":null}]," +
                "\"extra\":{\"at\":\"2026-12-06T10:15:30+02:00\",\"present\":false,\"value\":1.234567890123456789}}";
            using (var transport = new StatisticTransport(json))
            {
                var result = transport.Manager.GetGroupedStatistics(statistic, 1526649668, 1529328068, out var error);

                Assert.Empty(error);
                var rows = Assert.IsType<JArray>(result["data"]);
                Assert.Equal(JTokenType.String, rows[0]["time"].Type);
                Assert.Equal("2026-12-06T10:15:30+02:00", (string)rows[0]["time"]);
                Assert.Equal(1526736068L, (long)rows[1]["time"]);
                Assert.Equal(9007199254740993L, (long)rows[0]["counter"]);
                Assert.Equal(0L, (long)rows[1]["counter"]);
                Assert.Equal(JTokenType.Null, rows[1]["extra"].Type);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal("2026-12-06T10:15:30+02:00", (string)result["extra"]["at"]);
                Assert.False((bool)result["extra"]["present"]);
                Assert.Equal(1.234567890123456789m, (decimal)result["extra"]["value"]);
                var query = AssertRequest(transport, segment, "1526649668", "1529328068");
                Assert.Equal(3, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        [Theory]
        [InlineData("fixture%2f+?/&=例")]
        [InlineData("fixture&two")]
        [InlineData("")]
        [InlineData(null)]
        public void PreservesConfiguredApiKeyAsOneQueryValue(string apiKey)
        {
            using (var transport = new StatisticTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.GetGroupedStatistics(GroupedStatistic.RoutesCreated, 1, 2, out var error));
                Assert.Empty(error);
                var query = AssertRequest(transport, "route/created", "1", "2");
                if (string.IsNullOrEmpty(apiKey))
                {
                    Assert.Equal(2, query.Count);
                    Assert.Null(query["api_key"]);
                }
                else
                {
                    Assert.Equal(3, query.Count);
                    Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
                }
            }
        }

        [Theory]
        [InlineData("en-US", 0L, 0L)]
        [InlineData("fr-FR", -17L, 22L)]
        [InlineData("ar-SA", long.MinValue, long.MaxValue)]
        public void UsesInvariantFullWidthTimestamps(string cultureName, long from, long trim)
        {
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new StatisticTransport("{\"data\":[]}"))
                {
                    var result = transport.Manager.GetGroupedStatistics(GroupedStatistic.StopsDetected, from, trim,
                        out var error);
                    Assert.Empty(error);
                    Assert.Empty(Assert.IsType<JArray>(result["data"]));
                    AssertRequest(transport, "stop/detected", from.ToString(CultureInfo.InvariantCulture),
                        trim.ToString(CultureInfo.InvariantCulture));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void PreservesEmptyAndNullResponses(string response)
        {
            using (var transport = new StatisticTransport(response))
            {
                Assert.Null(transport.Manager.GetGroupedStatistics(GroupedStatistic.DepotsDetected, 1, 2, out var error));
                Assert.Empty(error);
                AssertRequest(transport, "depot/detected", "1", "2");
            }
        }

        [Theory]
        [InlineData(403, "{}")]
        [InlineData(500, "{}")]
        [InlineData(0, "{}")]
        [InlineData(200, "{\"bad\": ]}")]
        [InlineData(200, "[]")]
        public void ReportsFixedErrorsWithoutRequestOrResponseValues(int status, string response)
        {
            using (var transport = new StatisticTransport(response, status))
            {
                Assert.Null(transport.Manager.GetGroupedStatistics(GroupedStatistic.DepotsDetected, 1, 2, out var error));
                Assert.Contains("statistics", error);
                Assert.DoesNotContain("fixture", error);
                AssertRequest(transport, "depot/detected", "1", "2");
            }
        }

        [Fact]
        public void RejectsUnknownMetricsWithoutMakingARequest()
        {
            using (var transport = new StatisticTransport("{}"))
            {
                Assert.Null(transport.Manager.GetGroupedStatistics((GroupedStatistic)99, 1, 2, out var error));
                Assert.Contains("statistic", error);
                Assert.Equal(0, transport.Count);
            }
        }

        private static NameValueCollection AssertRequest(StatisticTransport transport, string segment, string from, string trim)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("oa.route4me.com", transport.Uri.Host);
            Assert.Equal("/api/v1/statistics/" + segment + "/count-grouped", transport.Uri.AbsolutePath);
            Assert.False(transport.HadContent);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(from, Assert.Single(query.GetValues("from_ts")));
            Assert.Equal(trim, Assert.Single(query.GetValues("trim_ts")));
            return query;
        }

        private sealed class StatisticTransport : HttpMessageHandler
        {
            private readonly string response;
            private readonly int status;
            private readonly HttpClient client;

            internal Route4MeManager Manager { get; }
            internal int Count { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HadContent { get; private set; }

            internal StatisticTransport(string response, int status = 200, string apiKey = "fixture-key")
            {
                this.response = response;
                this.status = status;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://oa.route4me.com") };
                Manager = new Route4MeManager(apiKey,
                    _ => new HttpClientHolder(client, "offline-grouped-statistics.invalid"));
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Method = request.Method;
                Uri = request.RequestUri;
                HadContent = request.Content != null;
                if (status == 0) throw new HttpRequestException("Fixture transport failure.");

                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(response)))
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
