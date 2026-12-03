using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class NullManagerHandlingTests
    {
        [Theory]
        [InlineData(HttpMethodType.Put, true)]
        [InlineData(HttpMethodType.Patch, true)]
        [InlineData(HttpMethodType.Put, false)]
        [InlineData(HttpMethodType.Patch, false)]
        public void NullOrUnidentifiedDriverReviewsUseTheExistingValidationError(HttpMethodType method, bool nullReview)
        {
            var manager = NoRequestsManager();
            Assert.Null(manager.UpdateDriverReview(nullReview ? null : new DriverReview(), method, out var error));
            AssertError(error, "The parameters doesn't contain parameter RatingId.");
        }

        [Fact]
        public void DriverReviewMethodValidationKeepsItsPrecedence()
        {
            Assert.Null(NoRequestsManager().UpdateDriverReview(null, HttpMethodType.Get, out var error));
            AssertError(error, "The parameter method has an incorect value.");
        }

        [Fact]
        public void NullRouteIdsReturnAnErrorWithoutRequests()
        {
            Assert.Null(NoRequestsManager().DeleteRoutes(null, out var error));
            AssertError(error, "The route IDs are not specified.");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NonNullRouteListsKeepTheirRequestAndResponse(bool empty)
        {
            using (var transport = new QueuedTransport())
            {
                transport.Enqueue(HttpStatusCode.OK, "{\"deleted\":true,\"route_ids\":[\"first\",\"second\"]}");
                var manager = new Route4MeManagerV5("fixture", transport.Acquire);
                var response = manager.DeleteRoutes(empty ? Array.Empty<string>() : new[] { "first", "second" }, out var error);
                Assert.Null(error);
                Assert.True(response.Deleted);
                Assert.Equal(new[] { "first", "second" }, response.RouteIDs);
                var request = Assert.Single(transport.Requests);
                Assert.Equal(HttpMethod.Delete, request.Method);
                Assert.Equal(empty ? "" : "first,second", HttpUtility.ParseQueryString(request.Uri.Query)["route_id"]);
            }
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        public void PreferredUnitsPreserveSuccessAndBothFailureStages(int failureStage, bool emptyResponse)
        {
            using (var transport = new QueuedTransport())
            {
                transport.Enqueue(failureStage == 1 && !emptyResponse ? HttpStatusCode.BadRequest : HttpStatusCode.OK,
                    failureStage == 1 ? emptyResponse ? "null" :
                        "{\"status\":false,\"code\":401,\"messages\":{\"profile\":[\"Profile unavailable\"]}}"
                        : "{\"root_member_id\":42}");
                if (failureStage != 1)
                    transport.Enqueue(failureStage == 2 && !emptyResponse ? HttpStatusCode.BadRequest : HttpStatusCode.OK,
                        failureStage == 2 ? emptyResponse ? "null" : "{\"errors\":[\"Owner unavailable\"]}"
                            : "{\"preferred_units\":\"mi\"}");

                var manager = new Route4MeManagerV5("fixture", transport.Acquire);
                var result = manager.GetAccountPreferedUnit(out var error);

                Assert.Equal(failureStage == 1 ? 1 : 2, transport.Requests.Count);
                Assert.All(transport.Requests, request => Assert.Equal(HttpMethod.Get, request.Method));
                Assert.EndsWith("/profile-api", transport.Requests[0].Uri.AbsolutePath);
                if (failureStage != 1)
                {
                    Assert.Equal("/api.v4/user.php", transport.Requests[1].Uri.AbsolutePath);
                    Assert.Equal("42", HttpUtility.ParseQueryString(transport.Requests[1].Uri.Query)["member_id"]);
                }

                if (failureStage == 0)
                {
                    Assert.Equal("mi", result);
                    Assert.Null(error);
                }
                else
                {
                    Assert.Null(result);
                    if (failureStage == 1 && emptyResponse) Assert.Null(error);
                    else if (failureStage == 1)
                    {
                        Assert.False(error.Status);
                        Assert.Contains("400", Assert.Single(error.Messages["Error"]));
                    }
                    else if (emptyResponse) AssertError(error, "The account owner response is empty.");
                    else
                    {
                        Assert.False(error.Status);
                        Assert.Single(error.Messages);
                        Assert.Contains("400", Assert.Single(error.Messages["Error"]));
                    }
                }
            }
        }

        private static Route4MeManagerV5 NoRequestsManager()
        {
            return new Route4MeManagerV5("fixture", _ => throw new InvalidOperationException("Unexpected request."));
        }

        private static void AssertError(ResultResponse error, string expected)
        {
            Assert.NotNull(error);
            Assert.False(error.Status);
            Assert.Single(error.Messages);
            Assert.Equal(expected, Assert.Single(error.Messages["Error"]));
        }

        private sealed class CapturedRequest
        {
            public HttpMethod Method { get; set; }
            public Uri Uri { get; set; }
        }

        private sealed class QueuedTransport : HttpMessageHandler
        {
            private readonly Queue<HttpResponseMessage> pending = new Queue<HttpResponseMessage>();
            private readonly List<HttpResponseMessage> responses = new List<HttpResponseMessage>();
            private readonly List<HttpClient> clients = new List<HttpClient>();
            public List<CapturedRequest> Requests { get; } = new List<CapturedRequest>();

            public void Enqueue(HttpStatusCode status, string payload)
            {
                var response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                pending.Enqueue(response);
                responses.Add(response);
            }

            public HttpClientHolder Acquire(string authority)
            {
                var client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                clients.Add(client);
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add(new CapturedRequest { Method = request.Method, Uri = request.RequestUri });
                return Task.FromResult(pending.Dequeue());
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
