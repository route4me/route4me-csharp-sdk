using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class HttpErrorBodyTests
    {
        [Theory]
        [InlineData("string", false)]
        [InlineData("stream", false)]
        [InlineData("custom", false)]
        [InlineData("string", true)]
        [InlineData("stream", true)]
        [InlineData("custom", true)]
        public void ValidationMessagesSurviveEveryContentType(string contentType, bool asyncWrapper)
        {
            using (var handler = new FailureHandler(contentType, "{\"errors\":[\"Invalid route\",\"Address required\"]}"))
            using (var client = new HttpClient(handler, false) { BaseAddress = new Uri("https://offline.invalid/") })
            {
                var manager = new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                var result = InvokeRequest(manager, asyncWrapper, out var error);

                Assert.Null(result);
                Assert.Equal("Invalid route; Address required", error);
                Assert.Equal(1, handler.RequestCount);
                Assert.Equal(HttpMethod.Post, handler.Method);
            }
        }

        [Theory]
        [InlineData("string", false)]
        [InlineData("stream", false)]
        [InlineData("custom", false)]
        [InlineData("string", true)]
        [InlineData("stream", true)]
        [InlineData("custom", true)]
        public void MalformedBodiesKeepTheExistingReasonAndRequestFallback(string contentType, bool asyncWrapper)
        {
            using (var handler = new FailureHandler(contentType, "not a JSON error response"))
            using (var client = new HttpClient(handler, false) { BaseAddress = new Uri("https://offline.invalid/") })
            {
                var manager = new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                var result = InvokeRequest(manager, asyncWrapper, out var error);

                Assert.Null(result);
                Assert.StartsWith("Fixture rejection; Request content:", error);
                Assert.False(string.IsNullOrEmpty(handler.RequestBody));
                Assert.Contains(handler.RequestBody, error);
                Assert.Equal(1, handler.RequestCount);
            }
        }

        private static DataObject InvokeRequest(Route4MeManager manager, bool asyncWrapper, out string error)
        {
            return asyncWrapper
                ? manager.RunAsyncOptimization(new OptimizationParameters(), out error)
                : manager.GetJsonObjectFromAPI<DataObject>(new GenericParameters(),
                    "https://offline.invalid/request", HttpMethodType.Post, out error);
        }

        private sealed class FailureHandler : HttpMessageHandler
        {
            private readonly string contentType;
            private readonly string body;
            private HttpResponseMessage response;
            public int RequestCount { get; private set; }
            public HttpMethod Method { get; private set; }
            public string RequestBody { get; private set; }

            public FailureHandler(string contentType, string body)
            {
                this.contentType = contentType;
                this.body = body;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestBody = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                HttpContent content;
                switch (contentType)
                {
                    case "string":
                        content = new StringContent(body, Encoding.UTF8, "application/json");
                        break;
                    case "stream":
                        content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)));
                        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                        break;
                    default:
                        content = new CustomContent(body);
                        break;
                }

                response = new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    ReasonPhrase = "Fixture rejection", RequestMessage = request, Content = content
                };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) response?.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class CustomContent : HttpContent
        {
            private readonly byte[] bytes;

            public CustomContent(string body)
            {
                bytes = Encoding.UTF8.GetBytes(body);
                Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }

            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                return stream.WriteAsync(bytes, 0, bytes.Length);
            }

            protected override bool TryComputeLength(out long length)
            {
                length = bytes.Length;
                return true;
            }
        }
    }
}
