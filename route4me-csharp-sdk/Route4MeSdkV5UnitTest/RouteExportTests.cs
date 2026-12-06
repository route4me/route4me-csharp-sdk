using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteExportTests
    {
        private const string RouteId = "1234567890ABCDEF1234567890ABCDEF";
        private const string ApiKey = "fixture-export-key";
        private const string ExportPath = "/modules/api/v5.0/route-export/";

        [Fact]
        public void PreservesTheRawFileAndSendsDocumentedDefaults()
        {
            var payload = new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0x0D, 0x0A, 0x00, 0xFF };
            using (var transport = new ExportTransport(payload))
            {
                var export = transport.Manager.ExportRoute(RouteId, out var error);

                Assert.Null(error);
                Assert.Equal(payload, export);
                AssertRequest(transport, RouteId);
                Assert.True(JToken.DeepEquals(JObject.Parse("{\"format\":\"csv\",\"all_custom_fields\":true}"),
                    transport.Body));
                Assert.False(transport.Download.CanRead);
            }
        }

        [Fact]
        public void EncodesTheRouteIdAndPreservesFormatAndColumns()
        {
            const string routeId = "../route ?#&%2F café 日本語";
            var columns = new[] { "route_id", "customer café", "source%20name" };
            using (var transport = new ExportTransport(new byte[] { 0xFF }))
            {
                var export = transport.Manager.ExportRoute(routeId, out var error, "xml", false, columns);

                Assert.Null(error);
                Assert.Single(export);
                AssertRequest(transport, Uri.EscapeDataString(routeId));
                Assert.Equal("xml", (string)transport.Body["format"]);
                Assert.Equal(JTokenType.Boolean, transport.Body["all_custom_fields"].Type);
                Assert.False((bool)transport.Body["all_custom_fields"]);
                Assert.Equal(columns, transport.Body["columns"].ToObject<string[]>());
            }
        }

        [Fact]
        public void KeepsExplicitEmptyColumnsAndReturnsAnEmptyFile()
        {
            using (var transport = new ExportTransport(Array.Empty<byte>()))
            {
                var export = transport.Manager.ExportRoute(RouteId, out var error, columns: Array.Empty<string>());

                Assert.Null(error);
                Assert.Empty(export);
                AssertRequest(transport, RouteId);
                Assert.Empty(Assert.IsType<JArray>(transport.Body["columns"]));
                Assert.False(transport.Download.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsInvalidRouteIdsBeforeSending(string routeId)
        {
            using (var transport = new ExportTransport(Array.Empty<byte>()))
            {
                Assert.Null(transport.Manager.ExportRoute(routeId, out var error));
                Assert.Contains("A route ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void RejectsMissingApiKeysBeforeSending(string key)
        {
            using (var transport = new ExportTransport(Array.Empty<byte>(), apiKey: key))
            {
                Assert.Null(transport.Manager.ExportRoute(RouteId, out var error));
                Assert.Equal("A Route4Me API key is required.", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void RejectsMissingFormatsBeforeSending(string format)
        {
            using (var transport = new ExportTransport(Array.Empty<byte>()))
            {
                Assert.Null(transport.Manager.ExportRoute(RouteId, out var error, format));
                Assert.Contains("An export format is required.", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(307)]
        [InlineData(401)]
        [InlineData(406)]
        [InlineData(503)]
        public void ReportsOnlyTheStatusAndDisposesFailedDownloads(int status)
        {
            var payload = System.Text.Encoding.UTF8.GetBytes("fixture-response-secret " + ApiKey);
            using (var transport = new ExportTransport(payload, status: (HttpStatusCode)status))
            {
                Assert.Null(transport.Manager.ExportRoute(RouteId, out var error));
                Assert.Equal($"Route export request failed (HTTP {status}).", Assert.Single(error.Messages["Error"]));
                Assert.Single(error.Messages);
                Assert.False(transport.Download.CanRead);
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData(false, "Route export request failed.")]
        [InlineData(true, "Route export request was canceled or timed out.")]
        public void ConvertsTransportFailuresToSanitizedErrors(bool canceled, string expected)
        {
            Exception failure = canceled
                ? (Exception)new OperationCanceledException(ApiKey)
                : new HttpRequestException(ApiKey);
            using (var transport = new ExportTransport(Array.Empty<byte>(), failure: failure))
            {
                Assert.Null(transport.Manager.ExportRoute(RouteId, out var error));
                Assert.Equal(expected, Assert.Single(error.Messages["Error"]));
                Assert.Single(error.Messages);
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExportTransportDisablesRedirectsAndCookies(bool supportsSockets)
        {
            using (var handler = HttpClientHolderManager.CreateHttpMessageHandler(
                new Uri("https://wh.route4me.com"), _ => supportsSockets, allowAutoRedirect: false, useCookies: false))
            {
                if (handler is SocketsHttpHandler socketsHandler)
                {
                    Assert.False(socketsHandler.AllowAutoRedirect);
                    Assert.False(socketsHandler.UseCookies);
                    return;
                }

                var clientHandler = Assert.IsType<HttpClientHandler>(handler);
                Assert.False(clientHandler.AllowAutoRedirect);
                Assert.False(clientHandler.UseCookies);
            }
        }

        private static void AssertRequest(ExportTransport transport, string escapedRouteId)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https://wh.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(ExportPath + escapedRouteId + "/export", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Query);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("Bearer", transport.AuthorizationScheme);
            Assert.Equal(ApiKey, transport.AuthorizationParameter);
            Assert.Equal("application/json,*/*;q=0.8", transport.Accept.Replace(" ", string.Empty));
            Assert.Equal("application/json", transport.ContentType);
        }

        private sealed class ExportTransport : HttpMessageHandler
        {
            private readonly byte[] payload;
            private readonly HttpStatusCode status;
            private readonly Exception failure;
            private readonly HttpClient client;

            internal ExportTransport(byte[] payload, string apiKey = ApiKey, HttpStatusCode status = HttpStatusCode.OK,
                Exception failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManagerV5(apiKey,
                    _ => throw new InvalidOperationException("The shared client is not used for export."),
                    addressBookJobStatusClient: null, routeExportClient: client);
            }

            internal Route4MeManagerV5 Manager { get; }
            internal int Calls { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string AuthorizationScheme { get; private set; }
            internal string AuthorizationParameter { get; private set; }
            internal string Accept { get; private set; }
            internal string ContentType { get; private set; }
            internal JObject Body { get; private set; }
            internal Stream Download { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                AuthorizationScheme = request.Headers.Authorization?.Scheme;
                AuthorizationParameter = request.Headers.Authorization?.Parameter;
                Accept = request.Headers.Accept.ToString();
                ContentType = request.Content.Headers.ContentType.MediaType;
                Body = JObject.Parse(await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                if (failure != null) throw failure;

                Download = new MemoryStream(payload);
                return new HttpResponseMessage(status) { Content = new StreamContent(Download) };
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
