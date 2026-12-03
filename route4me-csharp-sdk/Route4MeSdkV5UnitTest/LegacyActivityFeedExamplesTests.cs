using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyActivityFeedExamplesTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExampleRequestsReturnLegacyActivityEntries(bool analytics)
        {
            const string payload = "{\"results\":[{\"activity_id\":\"activity-1\",\"activity_type\":\"route-optimized\"," +
                "\"activity_timestamp\":4102444800,\"activity_message\":\"Route ready\",\"route_id\":\"route-1\"}],\"total\":1}";
            using (var transport = new ActivityTransport(payload))
            {
                var activities = RunExampleRequest(transport, analytics, out var error);

                Assert.Equal(string.Empty, error);
                var activity = Assert.Single(activities);
                Assert.Equal("activity-1", activity.ActivityId);
                Assert.Equal("route-optimized", activity.ActivityType);
                Assert.Equal(4102444800L, activity.ActivityTimestamp);
                Assert.Equal("Route ready", activity.ActivityMessage);
                Assert.Equal("route-1", activity.RouteId);
                AssertRequest(transport, analytics);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExampleRequestsHandleAnEmptyPage(bool analytics)
        {
            using (var transport = new ActivityTransport("{\"results\":[],\"total\":0}"))
            {
                Assert.Empty(RunExampleRequest(transport, analytics, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, analytics);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExampleRequestsExposeHttpErrors(bool analytics)
        {
            using (var transport = new ActivityTransport("{}", HttpStatusCode.BadRequest))
            {
                Assert.Null(RunExampleRequest(transport, analytics, out var error));
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.Contains("400", error);
                AssertRequest(transport, analytics);
            }
        }

        private static Activity[] RunExampleRequest(ActivityTransport transport, bool analytics, out string error)
        {
            var manager = new Route4MeManager("fixture-key", transport.Acquire);
            var parameters = new ActivityParameters { Limit = 10, Offset = 0 };
            if (analytics)
            {
                parameters.Start = 4102444800L;
                parameters.End = 4103049600L;
                return manager.GetAnalytics(parameters, out error);
            }
            return manager.GetActivityFeed(parameters, out error);
        }

        private static void AssertRequest(ActivityTransport transport, bool analytics)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/api.v4/activity_feed.php", transport.Uri.AbsolutePath);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(analytics ? 5 : 3, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("10", query["limit"]);
            Assert.Equal("0", query["offset"]);
            Assert.Equal(analytics ? "4102444800" : null, query["start"]);
            Assert.Equal(analytics ? "4103049600" : null, query["end"]);
        }

        private sealed class ActivityTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private HttpClient client;
            private HttpResponseMessage response;
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public bool HasBody { get; private set; }

            public ActivityTransport(string payload, HttpStatusCode status = HttpStatusCode.OK)
            {
                this.payload = payload;
                this.status = status;
            }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
