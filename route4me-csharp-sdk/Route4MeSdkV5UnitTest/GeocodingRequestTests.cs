using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class GeocodingRequestTests
    {
        [Theory]
        [InlineData("xml", "<results />")]
        [InlineData("json", "{\"results\":[]}")]
        public void SendsQueryOnlyGetAndReturnsResponseText(string format, string responseBody)
        {
            var handler = new RecordingHandler(HttpStatusCode.OK, responseBody);
            using (var client = new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") })
            {
                var manager = new Route4MeManager("fixture");
                var parameters = new GeocodingParameters { Addresses = "Main St", ExportFormat = format };
                var text = manager.Geocoding(parameters, _ => new HttpClientHolder(client, "offline.invalid"),
                    out var error);

                Assert.Equal("", error);
                Assert.Equal(responseBody, text);
                Assert.Equal(HttpMethod.Get, handler.Method);
                Assert.Equal("/api/geocoder.php", handler.Uri.AbsolutePath);
                var query = System.Web.HttpUtility.ParseQueryString(handler.Uri.Query);
                Assert.Equal("Main St", query["addresses"]);
                Assert.Equal(format, query["format"]);
                Assert.False(handler.HasBody);
            }
        }

        [Fact]
        public void ReportsUnsuccessfulResponsesThroughTheExistingErrorResult()
        {
            var handler = new RecordingHandler(HttpStatusCode.BadRequest, "");
            using (var client = new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") })
            {
                var manager = new Route4MeManager("fixture");
                var result = manager.Geocoding(new GeocodingParameters { Addresses = "Main St" },
                    _ => new HttpClientHolder(client, "offline.invalid"), out var error);
                Assert.False(string.IsNullOrEmpty(error));
                Assert.Equal(error, result);
            }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode status;
            private readonly string body;

            public RecordingHandler(HttpStatusCode status, string body)
            {
                this.status = status;
                this.body = body;
            }

            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public bool HasBody { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
            }
        }
    }
}
