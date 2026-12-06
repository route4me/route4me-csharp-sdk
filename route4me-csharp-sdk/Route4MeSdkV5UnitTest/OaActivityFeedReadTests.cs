using System;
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
    public class OaActivityFeedReadTests
    {
        private const string EventPath = "/api/v1/feed/event/";
        private const string FeedPath = "/api/v1/feed/all";

        [Fact]
        public void GetsOneEventUsingAnEncodedPathSegmentAndKeepsTheFullResponse()
        {
            const string eventId = "event /?%2F#例";
            const string json = "{\"data\":{\"event_id\":\"event /?%2F#例\",\"seq\":9007199254740993," +
                "\"at\":\"2026-12-06T10:15:30+02:00\",\"payload\":{\"amount\":1.234567890123456789}}," +
                "\"metadata\":{\"tag\":null,\"extra\":[false,0]}}";
            using (var transport = new FeedTransport(json, apiKey: "fixture +&?例"))
            {
                var result = transport.Manager.GetOaActivityFeedEvent(eventId, out var error);

                Assert.Empty(error);
                Assert.Equal(eventId, (string)result["data"]["event_id"]);
                Assert.Equal(9007199254740993L, (long)result["data"]["seq"]);
                Assert.Equal(JTokenType.String, result["data"]["at"].Type);
                Assert.Equal(1.234567890123456789m, (decimal)result["data"]["payload"]["amount"]);
                Assert.Equal(JTokenType.Null, result["metadata"]["tag"].Type);
                Assert.False((bool)result["metadata"]["extra"][0]);
                Assert.Equal(0, (int)result["metadata"]["extra"][1]);
                AssertGet(transport, EventPath + Uri.EscapeDataString(eventId));
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("fixture +&?例", Assert.Single(query.GetValues("api_key")));
                Assert.Single(query.AllKeys);
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData(false, "false")]
        [InlineData(true, "true")]
        public void GetsTheFeedWithDocumentedFiltersAndInvariantNumbers(bool? hidden, string expectedHidden)
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
                culture.NumberFormat.NegativeSign = "negative";
                CultureInfo.CurrentCulture = culture;
                var parameters = new OaActivityFeedParameters
                {
                    FromTimestamp = -1,
                    TrimTimestamp = 9007199254740993L,
                    Offset = 0,
                    Limit = 25,
                    ActivityType = "route.created+&例",
                    Hidden = hidden
                };
                using (var transport = new FeedTransport(
                    "{\"data\":[{\"event_id\":\"first\",\"hidden\":false},{\"event_id\":\"second\",\"hidden\":true}]," +
                    "\"metadata\":{\"total\":2,\"nested\":{\"available\":true}}}"))
                {
                    var result = transport.Manager.GetOaActivityFeed(parameters, out var error);

                    Assert.Empty(error);
                    Assert.Equal("first", (string)result["data"][0]["event_id"]);
                    Assert.False((bool)result["data"][0]["hidden"]);
                    Assert.Equal("second", (string)result["data"][1]["event_id"]);
                    Assert.True((bool)result["data"][1]["hidden"]);
                    Assert.Equal(2, (int)result["metadata"]["total"]);
                    Assert.True((bool)result["metadata"]["nested"]["available"]);
                    AssertGet(transport, FeedPath);
                    var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                    Assert.Equal(hidden.HasValue ? 7 : 6, query.Count);
                    Assert.Equal("fixture-key", Assert.Single(query.GetValues("api_key")));
                    Assert.Equal("-1", query["from_ts"]);
                    Assert.Equal("9007199254740993", query["trim_ts"]);
                    Assert.Equal("0", query["offset"]);
                    Assert.Equal("25", query["limit"]);
                    Assert.Equal("route.created+&例", query["type"]);
                    if (expectedHidden == null) Assert.Null(query.GetValues("hidden"));
                    else Assert.Equal(expectedHidden, Assert.Single(query.GetValues("hidden")));
                    Assert.Null(query.GetValues("hide"));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("fixture-key", true)]
        public void OmitsAbsentFeedOptionsAndApiKeys(string apiKey, bool useNullOptions)
        {
            using (var transport = new FeedTransport("{\"data\":[],\"metadata\":{}}", apiKey: apiKey))
            {
                var result = transport.Manager.GetOaActivityFeed(
                    useNullOptions ? null : new OaActivityFeedParameters(), out var error);

                Assert.Empty(error);
                Assert.Empty(Assert.IsType<JArray>(result["data"]));
                AssertGet(transport, FeedPath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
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
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentEventIdsBeforeTransport(string eventId)
        {
            using (var transport = new FeedTransport("{}"))
            {
                Assert.Null(transport.Manager.GetOaActivityFeedEvent(eventId, out var error));
                Assert.Contains("event ID", error);
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void AcceptsEmptyAndJsonNullResponses(string json)
        {
            using (var transport = new FeedTransport(json))
            {
                Assert.Null(transport.Manager.GetOaActivityFeed(null, out var error));
                Assert.Empty(error);
                AssertGet(transport, FeedPath);
            }
        }

        [Theory]
        [InlineData(401, "{\"error\":\"fixture-private\"}", "OA activity feed request failed.")]
        [InlineData(404, "{}", "OA activity feed request failed.")]
        [InlineData(0, "{}", "OA activity feed request failed.")]
        [InlineData(200, "[]", "OA activity feed response was not a JSON object.")]
        [InlineData(200, "{\"data\": ]}", "OA activity feed response was not a JSON object.")]
        public void ReportsHttpTransportAndParseFailuresWithFixedMessages(int status, string json, string expected)
        {
            using (var transport = new FeedTransport(json, status, apiKey: "fixture/private"))
            {
                Assert.Null(transport.Manager.GetOaActivityFeedEvent("fixture-id", out var error));
                Assert.Equal(expected, error);
                AssertGet(transport, EventPath + "fixture-id");
            }
        }

        [Fact]
        public void LegacyActivityFeedStillUsesTheOriginalEndpointAndFilters()
        {
            using (var transport = new FeedTransport("{\"results\":[],\"total\":0}",
                authority: "https://api.route4me.com"))
            {
                var result = transport.Manager.GetActivityFeed(
                    new ActivityParameters { RouteId = "fixture-route" }, out var error);

                Assert.Empty(error);
                Assert.Empty(result);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api.v4/activity_feed.php", transport.Uri.AbsolutePath);
                Assert.Equal("fixture-route", HttpUtility.ParseQueryString(transport.Uri.Query)["route_id"]);
            }
        }

        private static void AssertGet(FeedTransport transport, string path)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://oa.route4me.com", transport.Authority);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("oa.route4me.com", transport.Uri.Host);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasContent);
        }

        private sealed class FeedTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string response;
            private readonly int status;

            internal Route4MeManager Manager { get; }
            internal int Count { get; private set; }
            internal string Authority { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HasContent { get; private set; }

            internal FeedTransport(string response, int status = 200, string apiKey = "fixture-key",
                string authority = "https://oa.route4me.com")
            {
                this.response = response;
                this.status = status;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                Manager = new Route4MeManager(apiKey, acquiredAuthority =>
                {
                    Authority = acquiredAuthority;
                    return new HttpClientHolder(client, "offline-oa-feed.invalid");
                });
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasContent = request.Content != null;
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
