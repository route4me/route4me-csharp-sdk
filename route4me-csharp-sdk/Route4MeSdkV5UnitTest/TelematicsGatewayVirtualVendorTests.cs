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
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TelematicsGatewayVirtualVendorTests
    {
        private const string Host = "https://production-api-telematics.route4me.com";
        private const string FixtureKey = "synthetic-key +/?%26&#雪";
        private const string FixtureToken = "synthetic-virtual-vendor-token";
        private const string Receipt = "{\"api_token\":\"" + FixtureToken +
            "\",\"created_at\":\"2030-01-02 03:04:05\",\"updated_at\":\"2030-01-02T03:04:06Z\"," +
            "\"id\":9007199254740993,\"extra\":{\"flags\":[0,false,null],\"ratio\":0.1234567890123456789012345678}}";

        [Theory]
        [InlineData("en-US", 1L)]
        [InlineData("fr-FR", 9007199254740993L)]
        [InlineData("ar-SA", long.MaxValue)]
        public void SendsTheExactRegistrationAndPreservesTheCompleteReceipt(string culture, long memberId)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new RegistrationTransport(Receipt))
                {
                    var receipt = transport.Manager.RegisterVirtualTelematicsVendorAccount(memberId, out var error);

                    Assert.True(string.IsNullOrEmpty(error), "Expected the registration to succeed.");
                    Assert.NotNull(receipt);
                    Assert.True(string.Equals(FixtureToken, (string)receipt["api_token"], StringComparison.Ordinal),
                        "Expected the confidential response field to be preserved.");
                    Assert.Equal("2030-01-02 03:04:05", (string)receipt["created_at"]);
                    Assert.Equal("2030-01-02T03:04:06Z", (string)receipt["updated_at"]);
                    Assert.Equal(JTokenType.String, receipt["updated_at"].Type);
                    Assert.Equal(JTokenType.Integer, receipt["id"].Type);
                    Assert.Equal(9007199254740993L, (long)receipt["id"]);
                    Assert.True(JToken.DeepEquals(JArray.Parse("[0,false,null]"), receipt["extra"]["flags"]));
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)receipt["extra"]["ratio"]);
                    AssertRequest(transport, memberId);
                    Assert.False(transport.ResponseStream.CanRead);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(-1L)]
        [InlineData(long.MinValue)]
        public void RejectsAnInvalidMemberWithoutSending(long memberId)
        {
            using (var transport = new RegistrationTransport(null))
            {
                Assert.Null(transport.Manager.RegisterVirtualTelematicsVendorAccount(memberId, out var error));
                Assert.True(error == "A positive member ID is required.", "Expected a fixed member error.");
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredApiKeyWithoutSending(string key)
        {
            using (var transport = new RegistrationTransport(null, key: key))
            {
                Assert.Null(transport.Manager.RegisterVirtualTelematicsVendorAccount(1, out var error));
                Assert.True(error == "A Route4Me API key is required.", "Expected a fixed key error.");
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TreatsTheApiKeyAsOneOpaqueQueryValue(bool containsEscapes)
        {
            var key = containsEscapes ? "synthetic%26other%3Dvalue" : "synthetic &other=value/?+雪";
            using (var transport = new RegistrationTransport("{}", key: key))
            {
                Assert.NotNull(transport.Manager.RegisterVirtualTelematicsVendorAccount(1, out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected the registration to succeed.");
                AssertRequest(transport, 1, key);
            }
        }

        [Theory]
        [InlineData("", 200)]
        [InlineData("null", 201)]
        [InlineData(null, 204)]
        public void EmptySuccessDoesNotInventAReceipt(string fixture, int status)
        {
            using (var transport = new RegistrationTransport(fixture, status))
            {
                Assert.Null(transport.Manager.RegisterVirtualTelematicsVendorAccount(1, out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected empty success.");
                AssertRequest(transport, 1);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("false")]
        [InlineData("42")]
        [InlineData("{\"unreadable\":]")]
        public void ReportsOnlyAFixedErrorForInvalidOrNonObjectReceipts(string fixture)
        {
            using (var transport = new RegistrationTransport(fixture))
            {
                Assert.Null(transport.Manager.RegisterVirtualTelematicsVendorAccount(1, out var error));
                Assert.True(error == "Virtual telematics vendor registration returned invalid JSON.",
                    "Expected a fixed parsing error.");
                AssertRequest(transport, 1);
            }
        }

        [Theory]
        [InlineData(301)]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(308)]
        [InlineData(403)]
        [InlineData(500)]
        public void ReportsOnlyTheHttpStatusAndDoesNotRepeatTheRequest(int status)
        {
            using (var transport = new RegistrationTransport(Receipt, status))
            {
                var receipt = transport.Manager.RegisterVirtualTelematicsVendorAccount(1, out var error);
                Assert.True(receipt == null, "Expected no receipt on a failed request.");
                var expected = "Virtual telematics vendor registration request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").";
                Assert.True(error == expected, "Expected a fixed HTTP status error.");
                AssertRequest(transport, 1);
            }
        }

        [Theory]
        [InlineData("timeout", "was canceled or timed out.")]
        [InlineData("network", "failed.")]
        public void ReportsFixedTransportErrorsAndDoesNotRepeatTheRequest(string failure, string suffix)
        {
            using (var transport = new RegistrationTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.RegisterVirtualTelematicsVendorAccount(1, out var error));
                Assert.True(error == "Virtual telematics vendor registration request " + suffix,
                    "Expected a fixed transport error.");
                AssertRequest(transport, 1);
            }
        }

        private static void AssertRequest(RegistrationTransport transport, long memberId, string key = FixtureKey)
        {
            Assert.Equal(1, transport.Sends);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(Host, transport.RequestUri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api", transport.RequestUri.AbsolutePath);
            Assert.True(string.IsNullOrEmpty(transport.RequestUri.Fragment), "Expected no URI fragment.");
            Assert.Null(transport.Content);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.Equal("text/html", transport.Accept);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query, Encoding.UTF8);
            Assert.Equal(3, query.Count);
            var keyValues = query.GetValues("api_key");
            Assert.True(keyValues?.Length == 1 && keyValues[0] == key, "Expected one encoded API key.");
            Assert.Equal(memberId.ToString(CultureInfo.InvariantCulture), Assert.Single(query.GetValues("member_id")));
            Assert.Equal("true", Assert.Single(query.GetValues("is_virtual")));
        }

        private sealed class RegistrationTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string fixture;
            private readonly int status;
            private readonly string failure;

            internal RegistrationTransport(string fixture, int status = 200, string key = FixtureKey,
                string failure = null)
            {
                this.fixture = fixture;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: null, depotJobClientOverride: null, telematicsGatewayReadClient: client);
            }

            internal Route4MeManager Manager { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal HttpContent Content { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal string Accept { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                Content = request.Content;
                Accept = request.Headers.Accept.ToString();
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                await Task.Yield();

                if (failure == "timeout") throw new OperationCanceledException(FixtureToken);
                if (failure == "network") throw new HttpRequestException(FixtureToken);

                var response = new HttpResponseMessage((HttpStatusCode)status);
                if (status >= 300 && status < 400) response.Headers.Location = new Uri("https://example.invalid/");
                if (fixture != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(fixture));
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
