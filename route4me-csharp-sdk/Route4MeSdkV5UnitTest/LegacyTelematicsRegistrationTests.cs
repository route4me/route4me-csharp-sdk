using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyTelematicsRegistrationTests
    {
        private const string FixtureKey = "fixture-only &?+%26雪";
        private const string SuccessBody = "{\"api_token\":\"fixture-response-only\"," +
            "\"updated_at\":\"2030-01-02 03:04:05\",\"created_at\":\"2030-01-01 00:00:00\",\"id\":17}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void UsesThePublishedGetAndTheExistingTypedResponse(string culture)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new RegistrationTransport(SuccessBody))
                {
                    var manager = new Route4MeManager(null, transport.Acquire);
                    var parameters = new TelematicsVendorParameters { ApiKey = FixtureKey, MemberID = uint.MaxValue };
                    var response = manager.RegisterTelematicsMember(parameters, out var error);
                    Assert.Empty(error);
                    Assert.Equal("fixture-response-only", response.ApiToken);
                    Assert.Equal("2030-01-02 03:04:05", response.UpdatedAt);
                    Assert.Equal("2030-01-01 00:00:00", response.CreatedAt);
                    Assert.Equal(17, response.Id);
                    AssertRequest(transport, FixtureKey, "4294967295");
                    Assert.Equal(FixtureKey, parameters.ApiKey);
                    Assert.Equal(uint.MaxValue, parameters.MemberID);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("fixture%26another%3Dvalue")]
        [InlineData("fixture+&another=value/?#雪")]
        public void ExistingRequestPropertyKeepsTheKeyAsOneEncodedValue(string key)
        {
            using (var transport = new RegistrationTransport(SuccessBody))
            {
                var manager = new Route4MeManager(null, transport.Acquire);
                Assert.NotNull(manager.RegisterTelematicsMember(
                    new TelematicsVendorParameters { ApiKey = key, MemberID = 1 }, out var error));
                Assert.Empty(error);
                AssertRequest(transport, key, "1");
            }
        }

        [Theory]
        [InlineData("null", 200, false)]
        [InlineData("", 200, true)]
        [InlineData("{\"invalid\":]}", 200, true)]
        [InlineData("fixture-private-response-only", 403, true)]
        public void ExistingFailuresAndNullResponsesRemainAvailableToTheExampleGuard(
            string body, int status, bool hasError)
        {
            using (var transport = new RegistrationTransport(body, status))
            {
                var manager = new Route4MeManager(null, transport.Acquire);
                Assert.Null(manager.RegisterTelematicsMember(
                    new TelematicsVendorParameters { ApiKey = FixtureKey, MemberID = 1 }, out var error));
                Assert.Equal(hasError, !string.IsNullOrEmpty(error));
                AssertRequest(transport, FixtureKey, "1");
            }
        }

        [Fact]
        public void TransportFailureReturnsNoRegistrationResponse()
        {
            using (var transport = new RegistrationTransport(null, failure: true))
            {
                var manager = new Route4MeManager(null, transport.Acquire);
                Assert.Null(manager.RegisterTelematicsMember(
                    new TelematicsVendorParameters { ApiKey = FixtureKey, MemberID = 1 }, out var error));
                Assert.False(string.IsNullOrEmpty(error));
                AssertRequest(transport, FixtureKey, "1");
            }
        }

        private static void AssertRequest(RegistrationTransport transport, string key, string memberId)
        {
            Assert.Equal(1, transport.Sends);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://api.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api.v4/telematics/register.php", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.Equal("application/json", transport.Accept);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(2, query.Count);
            Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
            Assert.Equal(memberId, query["member_id"]);
            Assert.Null(query["api_token"]);
        }

        private sealed class RegistrationTransport : HttpMessageHandler
        {
            private readonly HttpClient _client;
            private readonly string _body;
            private readonly int _status;
            private readonly bool _failure;
            private bool _disposed;

            internal RegistrationTransport(string body, int status = 200, bool failure = false)
            {
                _body = body;
                _status = status;
                _failure = failure;
                _client = HttpClientHolderManager.CreateHttpClient("https://api.route4me.com", this);
            }

            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HasBody { get; private set; }
            internal string Accept { get; private set; }

            internal HttpClientHolder Acquire(string authority)
            {
                Assert.Equal("https://api.route4me.com", authority);
                return new HttpClientHolder(_client, "offline-registration.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                if (_failure) throw new HttpRequestException("fixture-private-error-only");
                var response = new HttpResponseMessage((HttpStatusCode)_status);
                if (_body != null) response.Content = new StringContent(_body);
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !_disposed)
                {
                    _disposed = true;
                    _client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
