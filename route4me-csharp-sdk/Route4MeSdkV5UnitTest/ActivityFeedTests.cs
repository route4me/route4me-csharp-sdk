using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class ActivityFeedTests
    {
        [Fact]
        public void RetainsPagedResultsAndNestedValues()
        {
            const string payload = "{\"results\":[{\"activity_id\":\"activity-one\",\"member_id\":9007199254740993," +
                "\"activity_timestamp\":1573206294.125,\"activity_type\":\"user_message\",\"activity_message\":\"Delivered\"," +
                "\"route_id\":\"route-one\",\"route_destination_id\":null,\"note_id\":null," +
                "\"member\":{\"member_id\":9007199254740993,\"member_first_name\":\"Casey\"," +
                "\"member_last_name\":\"Example\",\"member_email\":\"casey@example.invalid\"}," +
                "\"future_field\":{\"values\":[null,false,0,\"2026-12-03T12:34:56Z\"]}}," +
                "{\"activity_id\":\"activity-two\",\"route_destination_id\":9007199254740993,\"note_id\":\"note-two\",\"member\":null}]," +
                "\"total\":4294967296}";
            using (var transport = new ActivityTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var page = manager.GetActivityFeed(new ActivityFeedParameters { Limit = 2, Offset = 4 }, out var error);

                Assert.Null(error);
                Assert.Equal(4294967296L, page.Total);
                Assert.Equal(2, page.Results.Length);
                var expected = ParseJson(payload);
                Assert.True(JToken.DeepEquals(expected["results"][0], page.Results[0]));
                Assert.True(JToken.DeepEquals(expected["results"][1], page.Results[1]));
                Assert.Equal(9007199254740993L, (long)page.Results[0]["member_id"]);
                Assert.Equal(9007199254740993L, (long)page.Results[0]["member"]["member_id"]);
                Assert.Equal(1573206294.125m, (decimal)page.Results[0]["activity_timestamp"]);
                Assert.Equal(JTokenType.Null, page.Results[0]["route_destination_id"].Type);
                Assert.Equal(JTokenType.Null, page.Results[0]["note_id"].Type);
                Assert.Equal(JTokenType.Null, page.Results[1]["member"].Type);
                Assert.Equal(JTokenType.String, page.Results[0]["future_field"]["values"][3].Type);
                Assert.True(JToken.DeepEquals(expected, ParseJson(R4MeUtils.SerializeObjectToJson(page, true))));
                AssertActivityRequest(Assert.Single(transport.Requests));
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData(false, "false")]
        [InlineData(true, "true")]
        public void PreservesOptionalAndExplicitTeamValues(bool? team, string expected)
        {
            var parameters = new ActivityFeedParameters { Team = team };
            using (var transport = new ActivityTransport("{\"results\":[],\"total\":0}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Empty(manager.GetActivityFeed(parameters, out var error).Results);
                Assert.Null(error);
                var request = Assert.Single(transport.Requests);
                AssertActivityRequest(request);
                var query = HttpUtility.ParseQueryString(request.Uri.Query);
                Assert.Equal(expected, query["team"]);
                Assert.Equal(team.HasValue ? 2 : 1, query.Count);
                Assert.Equal(team, parameters.Team);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AbsentOptionsLeaveTheServerDefaultsUntouched(bool emptyObject)
        {
            using (var transport = new ActivityTransport("{\"results\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var page = manager.GetActivityFeed(emptyObject ? new ActivityFeedParameters() : null, out var error);
                Assert.Empty(page.Results);
                Assert.Null(error);
                var request = Assert.Single(transport.Requests);
                AssertActivityRequest(request);
                Assert.Equal("?api_key=fixture-key", request.Uri.Query);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void EncodesAllFiltersWithInvariantNumbers(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string phrase = "O'Hare + café & delivered=west/#";
                var parameters = new ActivityFeedParameters
                {
                    Query = phrase,
                    RouteId = "route +/?",
                    ActivityType = "",
                    MemberId = 9007199254740993m,
                    Team = false,
                    Start = 1573206294.125m,
                    End = 1573206295.875m,
                    Limit = 0,
                    Offset = 0
                };
                using (var transport = new ActivityTransport("{\"results\":[],\"total\":0}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.NotNull(manager.GetActivityFeed(parameters, out var error));
                    Assert.Null(error);
                    var request = Assert.Single(transport.Requests);
                    AssertActivityRequest(request);
                    var query = HttpUtility.ParseQueryString(request.Uri.Query);
                    Assert.Equal(10, query.Count);
                    Assert.Equal(phrase, query["query"]);
                    Assert.Equal("route +/?", query["route_id"]);
                    Assert.Equal("", query["activity_type"]);
                    Assert.Equal("9007199254740993", query["member_id"]);
                    Assert.Equal("false", query["team"]);
                    Assert.Equal("1573206294.125", query["start"]);
                    Assert.Equal("1573206295.875", query["end"]);
                    Assert.Equal("0", query["limit"]);
                    Assert.Equal("0", query["offset"]);
                    Assert.Equal("", request.Uri.Fragment);
                    Assert.Equal(phrase, parameters.Query);
                    Assert.Equal(1573206294.125m, parameters.Start);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"results\":null,\"total\":null}")]
        [InlineData("{\"results\":[],\"total\":0}")]
        public void PreservesEmptyAndMissingResponseValues(string payload)
        {
            using (var transport = new ActivityTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var page = manager.GetActivityFeed(null, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(page);
                else if (payload.Contains("[]"))
                {
                    Assert.Empty(page.Results);
                    Assert.Equal(0L, page.Total);
                }
                else
                {
                    Assert.Null(page.Results);
                    Assert.Null(page.Total);
                }
                AssertActivityRequest(Assert.Single(transport.Requests));
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("malformed")]
        [InlineData("wrong-shape")]
        [InlineData("invalid-total")]
        public void FailuresReturnTheExistingErrorResponse(string failure)
        {
            var payload = failure == "wrong-shape" ? "{\"results\":[1]}" :
                failure == "invalid-total" ? "{\"results\":[],\"total\":\"not-a-number\"}" : "{";
            using (var transport = new ActivityTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetActivityFeed(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertActivityRequest(Assert.Single(transport.Requests));
            }
        }

        [Theory]
        [InlineData(true, "/api.v4/activity_feed.php")]
        [InlineData(false, "/api/get_activities.php")]
        public void LegacyActivityMethodsKeepTheirEndpoints(bool feed, string expectedPath)
        {
            using (var transport = new ActivityTransport("{\"results\":[],\"total\":0}"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                string error;
                var activities = feed
                    ? manager.GetActivityFeed(new ActivityParameters { RouteId = "route-one" }, out error)
                    : manager.GetActivities(new ActivityParameters { RouteId = "route-one" }, out error);
                Assert.Empty(activities);
                Assert.True(string.IsNullOrEmpty(error));
                var request = Assert.Single(transport.Requests);
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Equal("https://api.route4me.com", request.Uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal(expectedPath, request.Uri.AbsolutePath);
                Assert.Equal("route-one", HttpUtility.ParseQueryString(request.Uri.Query)["route_id"]);
                Assert.False(request.HasBody);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertActivityRequest(CapturedRequest request)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://wh.route4me.com", request.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/modules/api/v5.0/activity/feed", request.Uri.AbsolutePath);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(request.Uri.Query)["api_key"]);
            Assert.False(request.HasBody);
        }

        private sealed class CapturedRequest
        {
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
        }

        private sealed class ActivityTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly List<HttpClient> clients = new List<HttpClient>();
            private readonly List<HttpResponseMessage> responses = new List<HttpResponseMessage>();
            internal readonly List<CapturedRequest> Requests = new List<CapturedRequest>();

            internal ActivityTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                var client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                clients.Add(client);
                return new HttpClientHolder(client, "offline-activity-feed.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add(new CapturedRequest { Method = request.Method, Uri = request.RequestUri, HasBody = request.Content != null });
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                var response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                responses.Add(response);
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    foreach (var response in responses) response.Dispose();
                    foreach (var client in clients) client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
