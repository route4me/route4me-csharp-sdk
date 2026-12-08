using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyDistanceTests
    {
        private const string Key = "fixture+key&value";
        private const string Start = "1 Québec St #4 & Main";
        private const string End = "2 Broad St, A+B / 5%";

        [Theory]
        [InlineData("0.00000000000000000001")]
        [InlineData("Missing or invalid start and end address.")]
        [InlineData("")]
        public void SendsAddressesAndReturnsUnmodifiedServiceText(string body)
        {
            using (var handler = new DistanceHandler(HttpStatusCode.OK, body))
            using (var client = new HttpClient(handler))
            {
                var manager = new Route4MeManager(_ => throw new InvalidOperationException(), client, Key);
                Assert.Equal(body, manager.CalculateDistance(Start, End, out var error));
                Assert.Empty(error);
                Assert.Equal(HttpMethod.Get, handler.Method);
                Assert.False(handler.HasContent);
                Assert.Equal("https://api.route4me.com/api/distance.php", handler.Uri.GetLeftPart(UriPartial.Path));
                Assert.Empty(handler.Uri.Fragment);
                var query = HttpUtility.ParseQueryString(handler.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(Start, Assert.Single(query.GetValues("start")));
                Assert.Equal(End, Assert.Single(query.GetValues("end")));
            }
        }

        [Theory]
        [InlineData(null, End, Key)]
        [InlineData(Start, " ", Key)]
        [InlineData(Start, End, "")]
        public void RejectsMissingInputsBeforeSending(string start, string end, string key)
        {
            using (var handler = new DistanceHandler(HttpStatusCode.OK, ""))
            using (var client = new HttpClient(handler))
            {
                var manager = new Route4MeManager(_ => throw new InvalidOperationException(), client, key);
                Assert.Null(manager.CalculateDistance(start, end, out var error));
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.Null(handler.Uri);
            }
        }

        [Fact]
        public void ReportsHttpFailureWithoutLeakingRequestData()
        {
            using (var handler = new DistanceHandler(HttpStatusCode.BadRequest, Key))
            using (var client = new HttpClient(handler))
            {
                var manager = new Route4MeManager(_ => throw new InvalidOperationException(), client, Key);
                Assert.Null(manager.CalculateDistance(Start, End, out var error));
                Assert.Equal("Distance request failed (HTTP 400).", error);
            }
        }

        private sealed class DistanceHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode status;
            private readonly string body;
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal bool HasContent { get; private set; }

            internal DistanceHandler(HttpStatusCode status, string body)
            {
                this.status = status;
                this.body = body;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Uri = request.RequestUri;
                Method = request.Method;
                HasContent = request.Content != null;
                return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
            }
        }
    }
}
