using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyAccountGeofenceTests
    {
        private const string FixtureKey = "synthetic account +/?&#雪";
        private const string FixtureHost = "https://api.route4me.com";
        private const string FixturePath = "/actions/myAccount_settings_action.php";

        [Theory]
        [InlineData("circle", "0250", "0")]
        [InlineData("", "", "")]
        [InlineData(" custom 北 ", "7.000000000000000000001", "0003")]
        public void SendsOnlyTheThreeSuppliedTextFieldsAndEncodedQueryKey(string type, string size, string time)
        {
            var body = Encoding.UTF8.GetBytes("<html>opaque fixture response 北</html>");
            using (var transport = new GeofenceTransport(body, contentType: "text/html"))
            {
                var response = transport.Manager.UpdateAccountGeofenceSettings(type, size, time, out var error);

                Assert.Empty(error);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal(body, response.RawBody);
                Assert.Equal("text/html", Assert.Single(response.Headers["content-type"]));
                AssertWire(transport, type, size, time);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void PreservesTheBinaryReceiptAndAllResponseAndContentHeaders()
        {
            var body = new byte[] { 0, 255, 128, 10, 0, 32 };
            var location = new Uri("https://example.invalid/unused");
            using (var transport = new GeofenceTransport(body, configure: response =>
            {
                response.Headers.Location = location;
                response.Headers.TryAddWithoutValidation("X-Fixture-Shared", new[] { "response1", "response2" });
                response.Content.Headers.TryAddWithoutValidation("X-Fixture-Shared", "content");
                response.Content.Headers.TryAddWithoutValidation("X-Fixture-Content", "fixture");
            }))
            {
                var response = transport.Manager.UpdateAccountGeofenceSettings("circle", "30", "21", out var error);

                Assert.Empty(error);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal(body, response.RawBody);
                Assert.Equal(location.OriginalString, Assert.Single(response.Headers["location"]));
                Assert.Equal(new[] { "response1", "response2", "content" }, response.Headers["X-FIXTURE-SHARED"]);
                Assert.Equal("fixture", Assert.Single(response.Headers["x-fixture-content"]));
                AssertWire(transport);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReturnsAnEmptyReceiptForHttp200WithoutContent(bool hasContent)
        {
            using (var transport = new GeofenceTransport(hasContent ? Array.Empty<byte>() : null))
            {
                var response = transport.Manager.UpdateAccountGeofenceSettings("circle", "30", "21", out var error);

                Assert.Empty(error);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Empty(response.RawBody);
                AssertWire(transport);
            }
        }

        [Theory]
        [InlineData(201)]
        [InlineData(202)]
        [InlineData(204)]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(422)]
        [InlineData(500)]
        public void ReportsOtherStatusesWithoutInferringSuccessOrFollowingRedirects(int status)
        {
            var body = status == 204 ? null : Encoding.UTF8.GetBytes("synthetic private response");
            using (var transport = new GeofenceTransport(body, status,
                configure: response => response.Headers.Location = new Uri("https://example.invalid/not-followed")))
            {
                Assert.Null(transport.Manager.UpdateAccountGeofenceSettings("circle", "30", "21", out var error));

                Assert.Equal("Account geofence request failed (HTTP " + status.ToString(CultureInfo.InvariantCulture) +
                    ").", error);
                AssertWire(transport);
                if (body != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null, "30", "21")]
        [InlineData("circle", null, "21")]
        [InlineData("circle", "30", null)]
        public void RequiresAnExplicitValueForEachFormField(string type, string size, string time)
        {
            using (var transport = new GeofenceTransport(null))
            {
                Assert.Null(transport.Manager.UpdateAccountGeofenceSettings(type, size, time, out var error));
                Assert.Equal("The geofence type, size and time on site are required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAnApiKeyBeforeSending(string key)
        {
            using (var transport = new GeofenceTransport(null, key: key))
            {
                Assert.Null(transport.Manager.UpdateAccountGeofenceSettings("circle", "30", "21", out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("body", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ReturnsFixedTransportErrorsAndDoesNotRepeatThePost(string failure, string suffix)
        {
            using (var transport = new GeofenceTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.UpdateAccountGeofenceSettings("circle", "30", "21", out var error));

                Assert.Equal("Account geofence request " + suffix, error);
                AssertWire(transport);
            }
        }

        [Fact]
        public void DefaultHandlerRetainsCertificateChecksAndDisallowsRedirectsAndCookies()
        {
            using (var handler = HttpClientHolderManager.CreateHttpMessageHandler(new Uri(FixtureHost),
                allowAutoRedirect: false, useCookies: false))
            {
                if (handler is SocketsHttpHandler sockets)
                {
                    Assert.False(sockets.AllowAutoRedirect);
                    Assert.False(sockets.UseCookies);
                    Assert.Null(sockets.SslOptions.RemoteCertificateValidationCallback);
                    return;
                }

                var fallback = Assert.IsType<HttpClientHandler>(handler);
                Assert.False(fallback.AllowAutoRedirect);
                Assert.False(fallback.UseCookies);
                Assert.Null(fallback.ServerCertificateCustomValidationCallback);
            }
        }

        private static void AssertWire(GeofenceTransport transport, string type = "circle", string size = "30",
            string time = "21")
        {
            Assert.Equal(1, transport.Sends);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(FixtureHost, transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(FixturePath, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.False(transport.HasAccept);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Single(query.AllKeys);
            Assert.Equal(FixtureKey, Assert.Single(query.GetValues("api_key")));
            Assert.Equal("multipart/form-data", transport.MediaType);
            Assert.False(string.IsNullOrEmpty(transport.Boundary));
            Assert.Contains("--" + transport.Boundary + "--", transport.SerializedForm);
            Assert.Equal(3, transport.Form.Count);
            Assert.Equal(type, transport.Form["geofence_type"]);
            Assert.Equal(size, transport.Form["geofence_size"]);
            Assert.Equal(time, transport.Form["geofence_time_on_site"]);
            Assert.True(transport.HasCancellationToken);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private sealed class GeofenceTransport : HttpMessageHandler
        {
            private readonly byte[] _body;
            private readonly int _status;
            private readonly string _failure;
            private readonly string _contentType;
            private readonly Action<HttpResponseMessage> _configure;

            internal GeofenceTransport(byte[] body, int status = 200, string key = FixtureKey, string failure = null,
                string contentType = "application/octet-stream", Action<HttpResponseMessage> configure = null)
            {
                _body = body;
                _status = status;
                _failure = failure;
                _contentType = contentType;
                _configure = configure;
                Client = new HttpClient(this, disposeHandler: false) { Timeout = TimeSpan.FromMinutes(30) };
                Manager = new Route4MeManager(Client, key, _ => throw new InvalidOperationException("Unexpected transport."));
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HasAccept { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasCancellationToken { get; private set; }
            internal string MediaType { get; private set; }
            internal string Boundary { get; private set; }
            internal string SerializedForm { get; private set; }
            internal Stream ResponseStream { get; private set; }
            internal Dictionary<string, string> Form { get; } = new Dictionary<string, string>();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasAccept = request.Headers.Accept.Count != 0;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasCancellationToken = cancellationToken.CanBeCanceled;
                if (request.Content is MultipartFormDataContent multipart)
                {
                    MediaType = multipart.Headers.ContentType.MediaType;
                    Boundary = multipart.Headers.ContentType.Parameters.Single(p => p.Name == "boundary").Value.Trim('"');
                    SerializedForm = await multipart.ReadAsStringAsync().ConfigureAwait(false);
                    foreach (var part in multipart)
                    {
                        var field = part.Headers.ContentDisposition;
                        if (field.DispositionType != "form-data" || field.FileName != null || field.FileNameStar != null)
                            throw new InvalidOperationException("Unexpected multipart field.");

                        Form.Add(field.Name.Trim('"'), await part.ReadAsStringAsync().ConfigureAwait(false));
                    }
                }

                if (_failure == "network") throw new HttpRequestException("synthetic private details");
                if (_failure == "timeout") throw new OperationCanceledException("synthetic private details");
                var response = new HttpResponseMessage((HttpStatusCode)_status) { RequestMessage = request };
                if (_failure == "body")
                    response.Content = new BrokenContent();
                else if (_body != null)
                {
                    ResponseStream = new MemoryStream(_body);
                    response.Content = new StreamContent(ResponseStream);
                    response.Content.Headers.ContentType = new MediaTypeHeaderValue(_contentType);
                }

                _configure?.Invoke(response);
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) Client.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class BrokenContent : HttpContent
        {
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                return Task.FromException(new IOException("synthetic private details"));
            }

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
