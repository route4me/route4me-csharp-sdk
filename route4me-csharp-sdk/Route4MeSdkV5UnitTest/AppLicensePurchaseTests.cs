using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AppLicensePurchaseTests
    {
        private const string FixtureKey = "synthetic +/?%26&#雪";
        private const string FixtureToken = "synthetic completed purchase token";
        private const string FixtureReceipt = "  {\"opaque\":\"data\"}\r\n";

        [Theory]
        [InlineData("en-US", 0L)]
        [InlineData("fr-FR", 9007199254740993L)]
        [InlineData("ar-SA", long.MinValue)]
        [InlineData("tr-TR", long.MaxValue)]
        public async Task SendsAllEightTypedFieldsAndDisposesMessages(string culture, long memberId)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var purchase = CreatePurchase(memberId);
                var expected = new byte[] { 0x00, 0xFF, 0x01 };
                using (var transport = new PurchaseTransport(expected))
                {
                    var reply = transport.Manager.RecordAppLicensePurchase(purchase, out var error);

                    Assert.True(string.IsNullOrEmpty(error), "Expected HTTP 200.");
                    Assert.Equal(expected, reply);
                    AssertWire(transport);
                    var body = JObject.Parse(transport.RequestBody);
                    Assert.Equal(8, body.Count);
                    Assert.Equal(JTokenType.Integer, body["member_id"].Type);
                    Assert.Equal(memberId, (long)body["member_id"]);
                    AssertField("session_guid", purchase.SessionGuid, body);
                    AssertField("device_id", purchase.DeviceId, body);
                    AssertField("device_type", purchase.DeviceType, body);
                    AssertField("subscription_name", purchase.SubscriptionName, body);
                    AssertField("token", FixtureToken, body);
                    AssertField("payload", FixtureReceipt, body);
                    AssertField("format", purchase.Format, body);
                    Assert.False(transport.ResponseStream.CanRead);
                    await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.RequestContent.ReadAsByteArrayAsync());
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(0, "sessionGuid")]
        [InlineData(1, "deviceId")]
        [InlineData(2, "deviceType")]
        [InlineData(3, "subscriptionName")]
        [InlineData(4, "token")]
        [InlineData(5, "payload")]
        [InlineData(6, "format")]
        public void RequiresAnExplicitStringForEachStringField(int unset, string parameter)
        {
            var values = new[] { "", "", "", "", "", "", "" };
            values[unset] = null;
            var error = Assert.Throws<ArgumentNullException>(() =>
                new AppLicensePurchase(0, values[0], values[1], values[2], values[3], values[4], values[5], values[6]));
            Assert.Equal(parameter, error.ParamName);
        }

        [Fact]
        public void RequiresOneExplicitReceiptBeforeSending()
        {
            using (var transport = new PurchaseTransport(null))
            {
                Assert.Null(transport.Manager.RecordAppLicensePurchase(null, out var error));
                Assert.True(error == "A completed app license purchase receipt is required.", "Expected a fixed input error.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Fact]
        public void PreservesExplicitEmptyStringsWithoutAddingDefaults()
        {
            var purchase = new AppLicensePurchase(0, "", "", "", "", "", "", "");
            using (var transport = new PurchaseTransport(null))
            {
                Assert.Empty(transport.Manager.RecordAppLicensePurchase(purchase, out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP 200.");
                AssertWire(transport);
                var body = JObject.Parse(transport.RequestBody);
                Assert.Equal(8, body.Count);
                Assert.Equal(0L, (long)body["member_id"]);
                foreach (var property in body.Properties())
                    if (property.Name != "member_id") AssertField(property.Name, "", body);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredApiKeyBeforeSending(string key)
        {
            using (var transport = new PurchaseTransport(null, key: key))
            {
                Assert.Null(transport.Manager.RecordAppLicensePurchase(CreatePurchase(7), out var error));
                Assert.True(error == "A Route4Me API key is required.", "Expected a fixed key error.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SendsOneEncodedApiKeyWithNoFormatInTheQuery(bool escaped)
        {
            var key = escaped ? "synthetic%26extra%3Dvalue" : "synthetic &extra=value/?+雪";
            using (var transport = new PurchaseTransport(Array.Empty<byte>(), key: key))
            {
                Assert.Empty(transport.Manager.RecordAppLicensePurchase(CreatePurchase(7), out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP 200.");
                AssertWire(transport, key);
                AssertField("format", "json", JObject.Parse(transport.RequestBody));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("plain reply\r\n ")]
        [InlineData("{\"status\":false}")]
        [InlineData("{malformed reply")]
        public void ReturnsOpaqueHttp200Replies(string raw)
        {
            var expected = raw == null ? null : Encoding.UTF8.GetBytes(raw);
            using (var transport = new PurchaseTransport(expected))
            {
                var reply = transport.Manager.RecordAppLicensePurchase(CreatePurchase(7), out var error);
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP 200.");
                Assert.Equal(expected ?? Array.Empty<byte>(), reply);
                AssertWire(transport);
                if (expected != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(201)]
        [InlineData(204)]
        [InlineData(301)]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(308)]
        [InlineData(403)]
        [InlineData(500)]
        public void ReturnsOpaqueErrorRepliesWithOnlyAFixedStatusErrorAndNoReplay(int status)
        {
            var expected = new byte[] { 0x00, 0xFE, 0x01 };
            using (var transport = new PurchaseTransport(expected, status))
            {
                var reply = transport.Manager.RecordAppLicensePurchase(CreatePurchase(7), out var error);
                Assert.Equal(expected, reply);
                var fixedError = "App license receipt request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").";
                Assert.True(error == fixedError, "Expected only a fixed HTTP status error.");
                AssertWire(transport);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("timeout", 200, "was canceled or timed out.")]
        [InlineData("network", 200, "failed.")]
        [InlineData("read", 200, "failed.")]
        [InlineData("read", 500, "failed.")]
        public void ReturnsFixedErrorsWhenNoCompleteReplyArrives(string failure, int status, string suffix)
        {
            using (var transport = new PurchaseTransport(Array.Empty<byte>(), status, failure: failure))
            {
                var reply = transport.Manager.RecordAppLicensePurchase(CreatePurchase(7), out var error);
                Assert.True(reply == null, "Expected no complete response.");
                Assert.True(error == "App license receipt request " + suffix, "Expected only a fixed request error.");
                AssertWire(transport);
                if (failure == "read") Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void CompletesWithANonPumpingCallerContext()
        {
            using (var transport = new PurchaseTransport(Array.Empty<byte>()))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var reply = transport.Manager.RecordAppLicensePurchase(CreatePurchase(7), out var error);
                        return Tuple.Create(reply, error);
                    }
                    finally
                    {
                        SynchronizationContext.SetSynchronizationContext(previous);
                    }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.Empty(task.Result.Item1);
                Assert.True(string.IsNullOrEmpty(task.Result.Item2), "Expected HTTP 200.");
                AssertWire(transport);
            }
        }

        private static AppLicensePurchase CreatePurchase(long memberId)
        {
            return new AppLicensePurchase(memberId, "synthetic session +&?雪", "synthetic device\n\0",
                "synthetic-platform", " synthetic subscription ", FixtureToken, FixtureReceipt, "json");
        }

        private static void AssertField(string name, string expected, JObject body)
        {
            var value = body[name];
            Assert.True(value?.Type == JTokenType.String && (string)value == expected, "Unexpected string field.");
        }

        private static void AssertWire(PurchaseTransport transport, string key = FixtureKey)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https://api.route4me.com", transport.RequestUri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api/member/user_license.php", transport.RequestUri.AbsolutePath);
            Assert.True(string.IsNullOrEmpty(transport.RequestUri.Fragment), "Expected no URI fragment.");
            Assert.Equal("application/json", transport.ContentType);
            Assert.Empty(transport.Accept);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.True(transport.HasCancellationToken);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query, Encoding.UTF8);
            Assert.Equal(1, query.Count);
            var keys = query.GetValues("api_key");
            Assert.True(keys?.Length == 1 && keys[0] == key, "Expected one encoded API key.");
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class FailingResponseStream : MemoryStream
        {
            public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            {
                return Task.FromException(new IOException(FixtureReceipt));
            }
        }

        private sealed class PurchaseTransport : HttpMessageHandler
        {
            private readonly byte[] fixture;
            private readonly int status;
            private readonly string failure;

            internal PurchaseTransport(byte[] fixture, int status = 200, string key = FixtureKey, string failure = null)
            {
                this.fixture = fixture;
                this.status = status;
                this.failure = failure;
                Client = new HttpClient(this, disposeHandler: false) { Timeout = TimeSpan.FromMinutes(30) };
                Manager = new Route4MeManager(Client, key, _ => throw new InvalidOperationException("Unexpected transport."));
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Calls { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal HttpContent RequestContent { get; private set; }
            internal string RequestBody { get; private set; }
            internal string ContentType { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasCancellationToken { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                RequestContent = request.Content;
                ContentType = request.Content?.Headers.ContentType?.ToString();
                Accept = request.Headers.Accept.ToString();
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasCancellationToken = cancellationToken.CanBeCanceled;
                RequestBody = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                await Task.Yield();
                if (failure == "timeout") throw new OperationCanceledException(FixtureReceipt);
                if (failure == "network") throw new HttpRequestException(FixtureReceipt);

                var response = new HttpResponseMessage((HttpStatusCode)status) { RequestMessage = request };
                if (status >= 300 && status < 400) response.Headers.Location = new Uri("https://example.invalid/");
                if (fixture != null)
                {
                    ResponseStream = failure == "read" ? new FailingResponseStream() : new MemoryStream(fixture);
                    response.Content = new StreamContent(ResponseStream);
                }
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) Client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
