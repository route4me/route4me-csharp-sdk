using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class PostCancellationLifetimeTests
    {
        [Fact]
        public async Task CancelsAPostThatIsStillPendingAfterTheCallReturns()
        {
            using (var handler = new PendingHandler())
            using (var client = CreateClient(handler))
            using (var content = new StringContent("{}"))
            {
                var pending = client.PostWithTimeoutAsync("request", content, TimeSpan.FromMilliseconds(100));
                await handler.Started.Task;
                Assert.True(handler.Token.CanBeCanceled);
                Assert.Same(pending, await Task.WhenAny(pending, Task.Delay(TimeSpan.FromSeconds(5))));
                await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending);
                Assert.True(handler.Token.IsCancellationRequested);
            }
        }

        [Fact]
        public async Task ReturnsADelayedSuccessfulResponseWithoutCancellingIt()
        {
            using (var handler = new PendingHandler())
            using (var client = CreateClient(handler))
            using (var content = new StringContent("{}"))
            {
                var pending = client.PostWithTimeoutAsync("request", content);
                await handler.Started.Task;
                Assert.False(pending.IsCompleted);
                Assert.Equal(HttpMethod.Post, handler.Method);
                Assert.Equal("/request", handler.Uri.AbsolutePath);
                Assert.Equal("{}", handler.Body);
                handler.Completion.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("accepted")
                });
                using (var response = await pending)
                {
                    Assert.Equal("accepted", await response.Content.ReadAsStringAsync());
                    Assert.False(handler.Token.IsCancellationRequested);
                }
            }
        }

        [Fact]
        public async Task PreservesADelayedTransportFailure()
        {
            using (var handler = new PendingHandler())
            using (var client = CreateClient(handler))
            using (var content = new StringContent("{}"))
            {
                var pending = client.PostWithTimeoutAsync("request", content);
                await handler.Started.Task;
                var failure = new HttpRequestException("offline transport failure");
                handler.Completion.SetException(failure);
                Assert.Same(failure, await Assert.ThrowsAsync<HttpRequestException>(async () => await pending));
            }
        }

        [Fact]
        public async Task ReportsASynchronousSendFailure()
        {
            using (var handler = new PendingHandler())
            using (var client = CreateClient(handler))
            using (var content = new StringContent("{}"))
            {
                client.Dispose();
                await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
                    await client.PostWithTimeoutAsync("request", content));
                Assert.False(handler.Started.Task.IsCompleted);
            }
        }

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler)
            {
                BaseAddress = new Uri("https://offline.invalid/"),
                Timeout = Timeout.InfiniteTimeSpan
            };
        }

        private sealed class PendingHandler : HttpMessageHandler
        {
            internal readonly TaskCompletionSource<bool> Started =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal readonly TaskCompletionSource<HttpResponseMessage> Completion =
                new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal CancellationToken Token;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Token = cancellationToken;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                using (cancellationToken.Register(() => Completion.TrySetCanceled()))
                {
                    Started.TrySetResult(true);
                    return await Completion.Task.ConfigureAwait(false);
                }
            }
        }
    }
}
