using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TelematicsAccountVendorsTests
    {
        private const string FixtureToken = "synthetic-account-token";
        private const string FixtureManagerKey = "synthetic-manager-key";

        [Fact]
        public void ReturnsTheCompleteBareArrayInResponseOrder()
        {
            const string json = "[{\"id\":9007199254740993,\"name\":\"Café 日本語\",\"is_enabled\":0," +
                "\"schema\":\"opaque value\",\"updated_at\":\"2026-12-01T14:00:00+02:00\",\"credentials\":[" +
                "{\"name\":\"account_id\",\"is_required\":false,\"default\":\"\"}," +
                "{\"name\":\"user\",\"is_enabled\":true,\"defaut\":\"synthetic-default\"}]," +
                "\"extra\":{\"precision\":0.1234567890123456789012345678,\"values\":[null,false,0,[],{}]}}," +
                "{\"id\":\"9007199254740997\",\"name\":\"Second vendor\",\"credentials\":[],\"schema\":null}]";
            using (var transport = new VendorTransport(json))
            {
                var vendors = transport.Manager.GetTelematicsAccountVendors(FixtureToken, out var error);

                Assert.Equal(string.Empty, error);
                using (var input = new StringReader(json))
                using (var reader = new JsonTextReader(input)
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                })
                    Assert.True(JToken.DeepEquals(JToken.ReadFrom(reader), vendors));

                Assert.Equal(2, vendors.Count);
                Assert.Equal(9007199254740993L, vendors[0]["id"].Value<long>());
                Assert.Equal("9007199254740997", vendors[1]["id"].Value<string>());
                Assert.Equal(JTokenType.String, vendors[0]["updated_at"].Type);
                Assert.Equal(JTokenType.Null, vendors[1]["schema"].Type);
                Assert.Equal("synthetic-default", vendors[0]["credentials"][1]["defaut"].Value<string>());
                Assert.Equal(0.1234567890123456789012345678m,
                    vendors[0]["extra"]["precision"].Value<decimal>());
                AssertRequest(transport);
                Assert.Equal(TimeSpan.FromMinutes(30), transport.ClientTimeout);
            }
        }

        [Theory]
        [InlineData(FixtureToken)]
        [InlineData("synthetic /?&=+# café 日本語")]
        [InlineData("synthetic%26token%2F")]
        public void EncodesExactlyOneTelematicsToken(string token)
        {
            using (var transport = new VendorTransport("[]"))
            {
                Assert.Empty(transport.Manager.GetTelematicsAccountVendors(token, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, token);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RejectsMissingTokenBeforeTransport(string token)
        {
            using (var transport = new VendorTransport("[]"))
            {
                Assert.Null(transport.Manager.GetTelematicsAccountVendors(token, out var error));
                Assert.Equal("A telematics account API token is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("[]", false)]
        [InlineData("null", true)]
        [InlineData("", true)]
        [InlineData(" \t\r\n", true)]
        public void DistinguishesEmptyArraysFromAbsentBodies(string json, bool isAbsent)
        {
            using (var transport = new VendorTransport(json))
            {
                var result = transport.Manager.GetTelematicsAccountVendors(FixtureToken, out var error);
                Assert.Equal(string.Empty, error);
                if (isAbsent) Assert.Null(result);
                else Assert.Empty(result);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("[{")]
        [InlineData("{\"data\":[]}")]
        [InlineData("42")]
        [InlineData("\"" + FixtureToken + "\"")]
        public void ReturnsAFixedErrorForMalformedOrNonArrayJson(string json)
        {
            using (var transport = new VendorTransport(json))
            {
                Assert.Null(transport.Manager.GetTelematicsAccountVendors(FixtureToken, out var error));
                Assert.Equal("Telematics account vendors returned invalid JSON.", error);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Created, 201)]
        [InlineData(HttpStatusCode.NoContent, 204)]
        [InlineData(HttpStatusCode.Redirect, 302)]
        [InlineData(HttpStatusCode.Unauthorized, 401)]
        [InlineData(HttpStatusCode.Forbidden, 403)]
        [InlineData(HttpStatusCode.InternalServerError, 500)]
        public void ErrorsReportStatusWithoutReturningResponseValues(HttpStatusCode status, int number)
        {
            using (var transport = new VendorTransport(FixtureToken + " " + FixtureManagerKey, status))
            {
                Assert.Null(transport.Manager.GetTelematicsAccountVendors(FixtureToken, out var error));
                Assert.Equal($"Telematics account vendors request failed (HTTP {number}).", error);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("send", "Telematics account vendors request failed.")]
        [InlineData("timeout", "Telematics account vendors request was canceled or timed out.")]
        [InlineData("read", "Telematics account vendors request failed.")]
        public void TransportFailuresDoNotReturnRequestOrCredentialValues(string failure, string expectedError)
        {
            using (var transport = new VendorTransport("[]", failure: failure))
            {
                Assert.Null(transport.Manager.GetTelematicsAccountVendors(FixtureToken, out var error));
                Assert.Equal(expectedError, error);
                AssertRequest(transport);
            }
        }

        private static void AssertRequest(VendorTransport transport, string token = FixtureToken)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/api.v4/telematics/vendors.php", transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            Assert.Equal("application/json", Assert.Single(transport.Accept));
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal("api_token", Assert.Single(query.AllKeys));
            Assert.Equal(token, Assert.Single(query.GetValues("api_token")));
        }

        private sealed class VendorTransport : HttpMessageHandler
        {
            private readonly string json;
            private readonly HttpStatusCode status;
            private readonly string failure;
            private readonly HttpClient client;
            internal Route4MeManager Manager { get; }
            internal TimeSpan ClientTimeout => client.Timeout;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri RequestUri;
            internal string[] Accept;
            internal bool HasAuthorization;
            internal bool HasBody;

            internal VendorTransport(string json, HttpStatusCode status = HttpStatusCode.OK, string failure = null)
            {
                this.json = json;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, false)
                {
                    BaseAddress = new Uri("https://offline.invalid"),
                    Timeout = TimeSpan.FromMinutes(30)
                };
                Manager = new Route4MeManager(FixtureManagerKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(client, "offline-telematics-account-vendors.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                Accept = request.Headers.Accept.Select(value => value.MediaType).ToArray();
                HasAuthorization = request.Headers.Authorization != null;
                HasBody = request.Content != null;
                var detail = request.RequestUri + " " + FixtureManagerKey;
                if (failure == "send")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException(detail));
                if (failure == "timeout")
                    return Task.FromException<HttpResponseMessage>(new TaskCanceledException(detail));

                return Task.FromResult(new HttpResponseMessage(status)
                {
                    Content = failure == "read"
                        ? (HttpContent)new UnreadableContent(detail)
                        : new StringContent(json, Encoding.UTF8, "application/json")
                });
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class UnreadableContent : HttpContent
        {
            private readonly string detail;

            internal UnreadableContent(string detail)
            {
                this.detail = detail;
            }

            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                return Task.FromException(new IOException(detail));
            }

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
