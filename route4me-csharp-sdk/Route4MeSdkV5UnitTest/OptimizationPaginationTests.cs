using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OptimizationPaginationTests
    {
        private const string Page = "{\"optimizations\":[{\"optimization_problem_id\":\"first\"}," +
                                    "{\"optimization_problem_id\":\"second\"}],\"totalRecords\":58}";

        [Fact]
        public void ReturnsTheApiTotalAlongsideTheRequestedPage()
        {
            var handler = new RecordingHandler(Page);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetOptimizations(new OptimizationParameters
                {
                    Offset = 10, Limit = 2
                }, out var totalRecords, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(58, totalRecords);
                Assert.Equal(new[] { "first", "second" }, result.Select(o => o.OptimizationProblemId));
                Assert.Equal(HttpMethod.Get, handler.Method);
                Assert.Equal("/api.v4/optimization_problem.php", handler.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(handler.Uri.Query);
                Assert.Equal("10", query["offset"]);
                Assert.Equal("2", query["limit"]);
                Assert.Equal("fixture", query["api_key"]);
                Assert.False(handler.HasBody);
                Assert.Equal(1, handler.RequestCount);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(58)]
        public void EmptyPagesPreserveTheReportedTotal(int reportedTotal)
        {
            var handler = new RecordingHandler("{\"optimizations\":[],\"totalRecords\":" + reportedTotal + "}");
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetOptimizations(new OptimizationParameters
                {
                    Offset = 100, Limit = 2
                }, out var totalRecords, out var error);
                Assert.Empty(result);
                Assert.Equal(reportedTotal, totalRecords);
                Assert.Equal(string.Empty, error);
            }
        }

        [Fact]
        public void MissingCountUsesTheExistingWireDefault()
        {
            var handler = new RecordingHandler("{\"optimizations\":[{\"optimization_problem_id\":\"first\"}]}");
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetOptimizations(new OptimizationParameters(),
                    out var totalRecords, out var error);
                Assert.Single(result);
                Assert.Equal(0, totalRecords);
                Assert.Equal(string.Empty, error);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("invalid-json")]
        public void FailedRequestsReturnNullAndZeroTotal(string failure)
        {
            var handler = new RecordingHandler(Page, failure);
            using (var client = CreateClient(handler))
            {
                var totalRecords = 58;
                var result = CreateManager(client).GetOptimizations(new OptimizationParameters(),
                    out totalRecords, out var error);
                Assert.Null(result);
                Assert.Equal(0, totalRecords);
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.Equal(1, handler.RequestCount);
            }
        }

        [Theory]
        [InlineData("success")]
        [InlineData("empty")]
        [InlineData("http")]
        public void LegacyOverloadPreservesItsPageAndErrorBehavior(string outcome)
        {
            var handler = new RecordingHandler(outcome == "empty" ? "{\"optimizations\":[],\"totalRecords\":0}" : Page,
                outcome);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetOptimizations(new OptimizationParameters(), out string error);
                if (outcome == "http")
                {
                    Assert.Null(result);
                    Assert.False(string.IsNullOrWhiteSpace(error));
                }
                else
                {
                    Assert.Equal(string.Empty, error);
                    if (outcome == "empty") Assert.Empty(result);
                    else Assert.Equal(new[] { "first", "second" }, result.Select(o => o.OptimizationProblemId));
                }
                Assert.Equal(1, handler.RequestCount);
            }
        }

        private static Route4MeManager CreateManager(HttpClient client)
        {
            return new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
        }

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string responseBody;
            private readonly string outcome;

            internal RecordingHandler(string responseBody, string outcome = "success")
            {
                this.responseBody = responseBody;
                this.outcome = outcome;
            }

            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal int RequestCount;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (outcome == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("fixture transport failure"));
                return Task.FromResult(new HttpResponseMessage(outcome == "http" ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(
                        outcome == "invalid-json" ? "{invalid json" : responseBody)))
                });
            }
        }
    }
}
