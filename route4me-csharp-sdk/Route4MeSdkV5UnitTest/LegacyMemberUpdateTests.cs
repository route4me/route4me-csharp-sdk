using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyMemberUpdateTests
    {
        private const string Host = "https://www.route4me.com";
        private const string FixtureKey = "synthetic +/?%26&雪";
        private const string TargetError =
            "A legacy member update requires member_id as a nonblank string or positive integer.";

        [Theory]
        [InlineData("en-US", "9007199254740993", JTokenType.Integer)]
        [InlineData("fr-FR", "\"0009007199254740993\"", JTokenType.String)]
        [InlineData("ar-SA", "9223372036854775808123", JTokenType.Integer)]
        public async Task SendsTheExactJsonAndPreservesCallerOwnership(string culture, string target, JTokenType type)
        {
            var beforeCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var payload = JObject.Parse("{\"member_id\":" + target + ",\"member_phone\":\"Synthetic 雪 +&?\"," +
                    "\"blank\":\"\",\"zero\":0,\"flag\":false,\"nullable\":null," +
                    "\"nested\":{\"items\":[9007199254740995,false,null]}}");
                var snapshot = (JObject)payload.DeepClone();
                var expected = new byte[] { 0x00, 0xFF, 0x01 };
                using (var transport = new MemberUpdateTransport(expected))
                {
                    var receipt = transport.Edit(payload, out var error);

                    Assert.True(string.IsNullOrEmpty(error), "Expected success.");
                    Assert.Equal(expected, receipt);
                    AssertRequest(transport);
                    Assert.Equal("application/json", transport.ContentType);
                    var sent = JObject.Parse(transport.Body);
                    Assert.Equal(type, sent["member_id"].Type);
                    Assert.Equal(target, sent["member_id"].ToString(Formatting.None));
                    Assert.True(JToken.DeepEquals(snapshot, sent));
                    Assert.True(JToken.DeepEquals(snapshot, payload));
                    Assert.False(transport.ResponseStream.CanRead);
                    await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.RequestContent.ReadAsByteArrayAsync());
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = beforeCulture;
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{\"Member_ID\":1}")]
        [InlineData("{\"member_id\":null}")]
        [InlineData("{\"member_id\":\"\"}")]
        [InlineData("{\"member_id\":\" \\t\"}")]
        [InlineData("{\"member_id\":false}")]
        [InlineData("{\"member_id\":0}")]
        [InlineData("{\"member_id\":-1}")]
        [InlineData("{\"member_id\":1.0}")]
        [InlineData("{\"member_id\":[]}")]
        [InlineData("{\"member_id\":{}}")]
        public void RejectsAnImplicitOrUnsupportedTargetWithoutAcquiringTransport(string json)
        {
            using (var transport = new MemberUpdateTransport(null))
            {
                var fields = json == null ? null : JObject.Parse(json);
                Assert.Null(transport.Edit(fields, out var error));
                Assert.True(error == TargetError, "Expected a fixed member target error.");
                Assert.Equal(0, transport.Acquisitions);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredApiKeyBeforeAcquiringTransport(string key)
        {
            using (var transport = new MemberUpdateTransport(null, key: key))
            {
                Assert.Null(transport.Edit(ExampleFields(), out var error));
                Assert.True(error == "A Route4Me API key is required.", "Expected a fixed key error.");
                Assert.Equal(0, transport.Acquisitions);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EncodesTheApiKeyAsOneOpaqueQueryValue(bool encoded)
        {
            var key = encoded ? "synthetic%26extra%3Dvalue" : "synthetic &extra=value+/?#雪";
            using (var transport = new MemberUpdateTransport(Array.Empty<byte>(), key: key))
            {
                Assert.Empty(transport.Edit(ExampleFields(), out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected success.");
                AssertRequest(transport, key);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("response with leading and trailing whitespace\r\n ")]
        [InlineData("{\"status\":false}")]
        [InlineData("{unparsed")]
        public void ReturnsOpaqueHttp200BytesIncludingEmptyReplies(string raw)
        {
            var fixture = raw == null ? null : Encoding.UTF8.GetBytes(raw);
            using (var transport = new MemberUpdateTransport(fixture))
            {
                var result = transport.Edit(ExampleFields(), out var error);
                Assert.True(string.IsNullOrEmpty(error), "Expected success.");
                Assert.Equal(fixture ?? Array.Empty<byte>(), result);
                AssertRequest(transport);
                if (fixture != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(201)]
        [InlineData(202)]
        [InlineData(204)]
        [InlineData(301)]
        [InlineData(307)]
        [InlineData(308)]
        [InlineData(403)]
        [InlineData(500)]
        public void ReturnsFixedStatusErrorsWithoutReturningOtherResponseBodies(int status)
        {
            using (var transport = new MemberUpdateTransport(Encoding.UTF8.GetBytes("synthetic suppressed reply"), status))
            {
                var receipt = transport.Edit(ExampleFields(), out var error);
                Assert.True(receipt == null, "Expected no receipt for a non-200 response.");
                var expected = "Legacy member update request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").";
                Assert.True(error == expected, "Expected a fixed HTTP status error.");
                AssertRequest(transport);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("timeout", "was canceled or timed out.")]
        [InlineData("network", "failed.")]
        [InlineData("read", "failed.")]
        public void ReturnsFixedErrorsWithoutReplayingAnAttempt(string failure, string expectedSuffix)
        {
            using (var transport = new MemberUpdateTransport(Array.Empty<byte>(), failure: failure))
            {
                var receipt = transport.Edit(ExampleFields(), out var error);
                Assert.True(receipt == null, "Expected no receipt after a failed request.");
                Assert.True(error == "Legacy member update request " + expectedSuffix, "Expected a fixed error.");
                AssertRequest(transport);
                if (failure == "read") Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void CompletesWithANonPumpingCallerContext()
        {
            using (var transport = new MemberUpdateTransport(Array.Empty<byte>()))
            {
                var task = Task.Run(() =>
                {
                    var previousContext = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var receipt = transport.Edit(ExampleFields(), out var error);
                        return Tuple.Create(receipt, error);
                    }
                    finally
                    {
                        SynchronizationContext.SetSynchronizationContext(previousContext);
                    }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.Empty(task.Result.Item1);
                Assert.True(string.IsNullOrEmpty(task.Result.Item2), "Expected success.");
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("en-US", 1L)]
        [InlineData("fr-FR", 9007199254740993L)]
        [InlineData("ar-SA", long.MaxValue)]
        public async Task LegacyDeletionSendsOnlyAnExactIntegerMemberId(string culture, long memberId)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var expected = new byte[] { 0x00, 0xFF, 0x01 };
                using (var transport = new MemberUpdateTransport(expected))
                {
                    var receipt = transport.Delete(memberId, out var error);
                    Assert.Equal(expected, receipt);
                    Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                    AssertDeletionRequest(transport, memberId);
                    Assert.False(transport.ResponseStream.CanRead);
                    await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.RequestContent.ReadAsByteArrayAsync());
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void LegacyDeletionRequiresAConfiguredKey(string key)
        {
            using (var transport = new MemberUpdateTransport(null, key: key))
            {
                Assert.Null(transport.Delete(7, out var error));
                Assert.True(error == "A Route4Me API key is required.", "Expected a fixed key error.");
                Assert.Equal(0, transport.Acquisitions);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(-1L)]
        [InlineData(long.MinValue)]
        public void LegacyDeletionRequiresAPositiveMemberId(long memberId)
        {
            using (var transport = new MemberUpdateTransport(null))
            {
                Assert.Null(transport.Delete(memberId, out var error));
                Assert.True(error == "A positive legacy member ID is required.", "Expected a fixed target error.");
                Assert.Equal(0, transport.Acquisitions);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(201, " text\r\n ")]
        [InlineData(202, "{\"status\":false}")]
        [InlineData(204, null)]
        [InlineData(226, "{unparsed")]
        public void LegacyDeletionReturnsUnparsedSuccessfulHttpReceipts(int status, string raw)
        {
            var fixture = raw == null ? null : Encoding.UTF8.GetBytes(raw);
            using (var transport = new MemberUpdateTransport(fixture, status))
            {
                var receipt = transport.Delete(7, out var error);
                Assert.Equal(fixture ?? Array.Empty<byte>(), receipt);
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                AssertDeletionRequest(transport, 7);
                if (fixture != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(301)]
        [InlineData(307)]
        [InlineData(308)]
        [InlineData(400)]
        [InlineData(403)]
        [InlineData(500)]
        public void LegacyDeletionReturnsFixedStatusErrorsWithoutReplaying(int status)
        {
            using (var transport = new MemberUpdateTransport(Encoding.UTF8.GetBytes("synthetic suppressed reply"), status))
            {
                var receipt = transport.Delete(7, out var error);
                Assert.True(receipt == null, "Expected no receipt on a failed request.");
                Assert.True(error == "Legacy member deletion request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", "Expected a fixed HTTP status error.");
                AssertDeletionRequest(transport, 7);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        [InlineData("read", "failed.")]
        public void LegacyDeletionReturnsFixedErrorsWhenNoCompleteResponseArrives(string failure, string suffix)
        {
            using (var transport = new MemberUpdateTransport(Array.Empty<byte>(), failure: failure))
            {
                Assert.Null(transport.Delete(7, out var error));
                Assert.True(error == "Legacy member deletion request " + suffix, "Expected a fixed request error.");
                AssertDeletionRequest(transport, 7);
                if (failure == "read") Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LegacyDeletionEncodesTheApiKeyAsOneOpaqueQueryValue(bool encoded)
        {
            var key = encoded ? "synthetic%26extra%3Dvalue" : "synthetic &extra=value+/?#雪";
            using (var transport = new MemberUpdateTransport(Array.Empty<byte>(), key: key))
            {
                Assert.Empty(transport.Delete(7, out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                AssertDeletionRequest(transport, 7, key);
            }
        }

        private static void AssertDeletionRequest(MemberUpdateTransport transport, long memberId, string key = FixtureKey)
        {
            AssertRequest(transport, key, HttpMethod.Delete);
            var body = JObject.Parse(transport.Body);
            Assert.Single(body.Properties());
            Assert.Equal(JTokenType.Integer, body["member_id"].Type);
            Assert.Equal(memberId, (long)body["member_id"]);
        }

        private static JObject ExampleFields()
        {
            return new JObject { ["member_id"] = 7 };
        }

        private static void AssertRequest(MemberUpdateTransport transport, string expectedKey = FixtureKey,
            HttpMethod expectedMethod = null)
        {
            Assert.Equal(1, transport.Acquisitions);
            Assert.Equal(1, transport.Calls);
            Assert.Equal(expectedMethod ?? HttpMethod.Put, transport.Method);
            Assert.Equal(Host, transport.RequestUri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api/member/view_users.php", transport.RequestUri.AbsolutePath);
            Assert.True(string.IsNullOrEmpty(transport.RequestUri.Fragment), "Expected no URI fragment.");
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal("application/json", transport.ContentType);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query, Encoding.UTF8);
            Assert.Equal(1, query.Count);
            var keys = query.GetValues("api_key");
            Assert.True(keys?.Length == 1 && keys[0] == expectedKey, "Expected one encoded API key.");
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class FailingResponseStream : MemoryStream
        {
            public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            {
                return Task.FromException(new IOException("synthetic suppressed read error"));
            }
        }

        private sealed class MemberUpdateTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly Route4MeManager manager;
            private readonly byte[] fixture;
            private readonly int status;
            private readonly string failure;

            internal MemberUpdateTransport(byte[] fixture, int status = 200, string key = FixtureKey, string failure = null)
            {
                this.fixture = fixture;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false);
                manager = new Route4MeManager(key);
            }

            internal int Acquisitions { get; private set; }
            internal int Calls { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string Accept { get; private set; }
            internal string ContentType { get; private set; }
            internal string Body { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal HttpContent RequestContent { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal byte[] Edit(JObject fields, out string error)
            {
                return manager.EditLegacyMember(fields, AcquireClient, out error);
            }

            internal byte[] Delete(long memberId, out string error)
            {
                return manager.DeleteLegacyMember(memberId, AcquireClient, out error);
            }

            private HttpClient AcquireClient()
            {
                Acquisitions++;
                return client;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                RequestContent = request.Content;
                ContentType = request.Content?.Headers.ContentType?.ToString();
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                await Task.Yield();
                if (failure == "timeout") throw new OperationCanceledException("synthetic suppressed error");
                if (failure == "network") throw new HttpRequestException("synthetic suppressed error");

                var response = new HttpResponseMessage((HttpStatusCode)status);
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
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
