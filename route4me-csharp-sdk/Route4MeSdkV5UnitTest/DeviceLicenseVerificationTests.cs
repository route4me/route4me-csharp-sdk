using System;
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
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DeviceLicenseVerificationTests
    {
        private const string FixtureKey = "synthetic device key +/?&#雪";
        private const string FixtureDevice = "synthetic-device";
        private const string FixtureType = "synthetic-type";
        private const string FixtureHost = "https://api.route4me.com";
        private const string FixturePath = "/api/device/verify_device_license.php";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void PostsExactlyTheSuppliedStringsAndBodyFormat(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(cultureName);
                const string device = " device \" /?&#雪\r\n ";
                const string type = " custom +/%25 北 ";
                using (var transport = new LicenseTransport(Encoding.UTF8.GetBytes("fixture")))
                {
                    Assert.NotNull(transport.Manager.VerifyDeviceLicense(device, type, out var error));
                    Assert.Empty(error);
                    AssertWire(transport, device, type);
                    AssertDisposed(transport);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("json")]
        [InlineData("text")]
        [InlineData("binary")]
        [InlineData("invalid-json")]
        public void PreservesOpaqueResponseBytesWithoutInferringEntitlement(string shape)
        {
            var bytes = shape == "binary" ? new byte[] { 0, 255, 128, 10, 0, 32 } :
                Encoding.UTF8.GetBytes(shape == "json" ? "{\"status\":false,\"extra\":[null,0]}" :
                    shape == "text" ? " fixture text 北\r\n" : "{\"unfinished\":]");
            using (var transport = new LicenseTransport(bytes, contentType:
                shape == "text" ? "text/plain" : "application/octet-stream"))
            {
                var response = transport.Manager.VerifyDeviceLicense(FixtureDevice, FixtureType, out var error);
                Assert.Empty(error);
                Assert.Equal(bytes, response);
                AssertWire(transport);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("synthetic%2Bkey%26suffix")]
        [InlineData("synthetic +/?&#雪")]
        [InlineData(" synthetic spaced key ")]
        public void EncodesTheManagerKeyExactlyOnce(string key)
        {
            using (var transport = new LicenseTransport(Array.Empty<byte>(), key: key))
            {
                Assert.NotNull(transport.Manager.VerifyDeviceLicense(FixtureDevice, FixtureType, out var error));
                Assert.Empty(error);
                AssertWire(transport, key: key);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData(null, FixtureType)]
        [InlineData("", FixtureType)]
        [InlineData(" \t\r\n", FixtureType)]
        [InlineData(FixtureDevice, null)]
        [InlineData(FixtureDevice, "")]
        [InlineData(FixtureDevice, " \t\r\n")]
        public void RejectsMissingOrBlankDeviceInputsBeforeSending(string device, string type)
        {
            using (var transport = new LicenseTransport(null))
            {
                Assert.Null(transport.Manager.VerifyDeviceLicense(device, type, out var error));
                Assert.Equal("A device ID and device type are required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RequiresAnExplicitNonblankManagerKey(string key)
        {
            using (var transport = new LicenseTransport(null, key: key))
            {
                Assert.Null(transport.Manager.VerifyDeviceLicense(FixtureDevice, FixtureType, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(201)]
        [InlineData(202)]
        [InlineData(204)]
        [InlineData(301)]
        [InlineData(302)]
        [InlineData(303)]
        [InlineData(307)]
        [InlineData(308)]
        [InlineData(500)]
        public void RejectsOtherStatusesWithoutRedirectingRetryingOrExposingTheBody(int status)
        {
            using (var transport = new LicenseTransport(Encoding.UTF8.GetBytes("synthetic private response"), status))
            {
                Assert.Null(transport.Manager.VerifyDeviceLicense(FixtureDevice, FixtureType, out var error));
                Assert.Equal("Device license request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                AssertWire(transport);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("body", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ReturnsFixedFailuresWithoutRepeatingOrExposingRequestDetails(string failure, string suffix)
        {
            using (var transport = new LicenseTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.VerifyDeviceLicense(FixtureDevice, FixtureType, out var error));
                Assert.Equal("Device license request " + suffix, error);
                AssertWire(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReturnsAnEmptyArrayForAnEmptySuccessfulBody(bool hasContent)
        {
            using (var transport = new LicenseTransport(hasContent ? Array.Empty<byte>() : null))
            {
                Assert.Empty(transport.Manager.VerifyDeviceLicense(FixtureDevice, FixtureType, out var error));
                Assert.Empty(error);
                AssertWire(transport);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HandlesResponsesWithOrWithoutAnAssociatedRequest(bool associatedRequest)
        {
            using (var transport = new LicenseTransport(new byte[] { 7 }, associatedRequest: associatedRequest))
            {
                Assert.Equal(new byte[] { 7 },
                    transport.Manager.VerifyDeviceLicense(FixtureDevice, FixtureType, out var error));
                Assert.Empty(error);
                AssertWire(transport);
                AssertDisposed(transport);
            }
        }

        [Fact]
        public void CompletesOnANonPumpingSynchronizationContext()
        {
            using (var transport = new LicenseTransport(new byte[] { 1 }))
            {
                Exception failure = null;
                byte[] bytes = null;
                string error = null;
                var context = new NonPumpingContext();
                var thread = new Thread(() =>
                {
                    SynchronizationContext.SetSynchronizationContext(context);
                    try
                    {
                        bytes = transport.Manager.VerifyDeviceLicense(FixtureDevice, FixtureType, out error);
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                }) { IsBackground = true };
                thread.Start();
                Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "The synchronous call did not complete.");
                Assert.Null(failure);
                Assert.Equal(new byte[] { 1 }, bytes);
                Assert.Empty(error);
                Assert.Equal(0, context.Posts);
                AssertWire(transport);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void StrictLegacyHandlerDisablesRedirectsAndCookiesWithoutDisablingTlsChecks(bool fallback)
        {
            using (var handler = HttpClientHolderManager.CreateHttpMessageHandler(new Uri(FixtureHost),
                isOSPlatform: fallback ? _ => false : (Func<System.Runtime.InteropServices.OSPlatform, bool>)null,
                allowAutoRedirect: false, useCookies: false))
            {
                if (handler is SocketsHttpHandler sockets)
                {
                    Assert.False(sockets.AllowAutoRedirect);
                    Assert.False(sockets.UseCookies);
                    Assert.Null(sockets.SslOptions.RemoteCertificateValidationCallback);
                }
                else
                {
                    var legacy = Assert.IsType<HttpClientHandler>(handler);
                    Assert.False(legacy.AllowAutoRedirect);
                    Assert.False(legacy.UseCookies);
                    Assert.Null(legacy.ServerCertificateCustomValidationCallback);
                }
            }
        }

        private static void AssertWire(LicenseTransport transport, string device = FixtureDevice,
            string type = FixtureType, string key = FixtureKey)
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
            Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            var body = JObject.Parse(transport.Body);
            Assert.Equal(3, body.Properties().Count());
            Assert.Equal(JTokenType.String, body["device_id"].Type);
            Assert.Equal(device, (string)body["device_id"]);
            Assert.Equal(JTokenType.String, body["device_type"].Type);
            Assert.Equal(type, (string)body["device_type"]);
            Assert.Equal("json", (string)body["format"]);
            Assert.True(transport.HasCancellationToken);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private static void AssertDisposed(LicenseTransport transport)
        {
            Assert.False(transport.RequestStream.CanRead);
            if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            internal int Posts;
            public override void Post(SendOrPostCallback callback, object state) => Interlocked.Increment(ref Posts);
        }

        private sealed class LicenseTransport : HttpMessageHandler
        {
            private readonly byte[] _body;
            private readonly int _status;
            private readonly string _failure;
            private readonly string _contentType;
            private readonly bool _associatedRequest;

            internal LicenseTransport(byte[] body, int status = 200, string key = FixtureKey, string failure = null,
                string contentType = "application/octet-stream", bool associatedRequest = true)
            {
                _body = body;
                _status = status;
                _failure = failure;
                _contentType = contentType;
                _associatedRequest = associatedRequest;
                Client = new HttpClient(this, disposeHandler: false) { Timeout = TimeSpan.FromMinutes(30) };
                Manager = new Route4MeManager(Client, key,
                    _ => throw new InvalidOperationException("Unexpected shared transport."));
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }
            internal string Charset { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasAccept { get; private set; }
            internal bool HasCancellationToken { get; private set; }
            internal Stream RequestStream { get; private set; }
            internal Stream ResponseStream { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasAccept = request.Headers.Accept.Count != 0;
                HasCancellationToken = cancellationToken.CanBeCanceled;
                MediaType = request.Content.Headers.ContentType.MediaType;
                Charset = request.Content.Headers.ContentType.CharSet;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                await Task.Yield();
                if (_failure == "network") throw new HttpRequestException("synthetic private details " + request.RequestUri);
                if (_failure == "timeout") throw new OperationCanceledException("synthetic private details " + request.RequestUri);
                var response = new HttpResponseMessage((HttpStatusCode)_status)
                {
                    RequestMessage = _associatedRequest ? request : null
                };
                response.Headers.Location = new Uri("https://example.invalid/not-followed");
                response.Headers.TryAddWithoutValidation("Set-Cookie", "synthetic-cookie=never-replay");
                if (_failure == "body")
                    response.Content = new BrokenContent();
                else if (_body != null)
                {
                    ResponseStream = new MemoryStream(_body);
                    response.Content = new StreamContent(ResponseStream);
                    response.Content.Headers.ContentType = new MediaTypeHeaderValue(_contentType);
                }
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
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context) =>
                Task.FromException(new IOException("synthetic private response details"));

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
