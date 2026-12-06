using System;
using System.Globalization;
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
    public class LegacySessionValidationTests
    {
        private const string Key = "fixture-key +/?&#% 雪";
        private const string Session = "fixture-session +/?&#% 雪";
        private const long MemberId = 9007199254740993L;

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PreservesTheAuthenticationVerdictAndCompleteObject(bool authenticated)
        {
            var body = "{\"authenticated\":" + (authenticated ? "true" : "false") +
                ",\"session_id\":\"0007-fixture\",\"member_id\":9007199254740993," +
                "\"session_guid\":\"fixture-returned-session\",\"is_active\":false," +
                "\"licensed_modules\":[{\"name\":\"fixture-module\",\"enabled\":false}]," +
                "\"future\":{\"timestamp\":\"2026-01-02T03:04:05Z\"," +
                "\"precision\":0.1234567890123456789012345678,\"empty\":null}}";
            using (var transport = new ValidationTransport(body))
            {
                var result = transport.Manager.ValidateMemberSession(Session, MemberId, out var error);
                Assert.Empty(error);
                Assert.Equal(authenticated, result["authenticated"].Value<bool>());
                Assert.Equal(JTokenType.Boolean, result["authenticated"].Type);
                Assert.Equal("0007-fixture", result["session_id"].Value<string>());
                Assert.Equal(JTokenType.String, result["session_id"].Type);
                Assert.Equal(MemberId, result["member_id"].Value<long>());
                Assert.False(result["is_active"].Value<bool>());
                Assert.False(result["licensed_modules"][0]["enabled"].Value<bool>());
                Assert.Equal(JTokenType.String, result["future"]["timestamp"].Type);
                Assert.Equal("2026-01-02T03:04:05Z", result["future"]["timestamp"].Value<string>());
                Assert.Equal(0.1234567890123456789012345678m, result["future"]["precision"].Value<decimal>());
                Assert.Equal(JTokenType.Null, result["future"]["empty"].Type);
                Assert.Null(result["status"]);
                transport.AssertValidationRequest();
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData("", true)]
        [InlineData("null", true)]
        [InlineData("{}", false)]
        public void DoesNotInventAnAuthenticationVerdict(string body, bool expectNull)
        {
            using (var transport = new ValidationTransport(body))
            {
                var result = transport.Manager.ValidateMemberSession(Session, MemberId, out var error);
                Assert.Empty(error);
                Assert.Equal(expectNull, result == null);
                if (result != null) Assert.Empty(result.Properties());
                transport.AssertValidationRequest();
                if (transport.ResponseContent != null) Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("{\"fixture-private\":]}")]
        [InlineData("[]")]
        [InlineData("\"fixture-private-text\"")]
        [InlineData("false")]
        public void InvalidObjectResponsesHaveFixedErrors(string body)
        {
            using (var transport = new ValidationTransport(body))
            {
                Assert.Null(transport.Manager.ValidateMemberSession(Session, MemberId, out var error));
                Assert.Equal("Session validation response was not a JSON object.", error);
                transport.AssertValidationRequest();
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("fr-FR", long.MaxValue)]
        [InlineData("ar-SA", 9007199254740993L)]
        [InlineData("tr-TR", 1L)]
        public void PreservesFullWidthMemberIdsAcrossCultures(string culture, long memberId)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                using (var transport = new ValidationTransport("{\"authenticated\":false}"))
                {
                    Assert.False(transport.Manager.ValidateMemberSession(Session, memberId, out var error)
                        ["authenticated"].Value<bool>());
                    Assert.Empty(error);
                    transport.AssertValidationRequest(memberId: memberId);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAnExplicitSession(string session)
        {
            using (var transport = new ValidationTransport("{}"))
            {
                Assert.Null(transport.Manager.ValidateMemberSession(session, MemberId, out var error));
                Assert.Equal("A session GUID and positive member ID are required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(-1L)]
        [InlineData(long.MinValue)]
        public void RequiresAPositiveMemberId(long memberId)
        {
            using (var transport = new ValidationTransport("{}"))
            {
                Assert.Null(transport.Manager.ValidateMemberSession(Session, memberId, out var error));
                Assert.Equal("A session GUID and positive member ID are required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredKey(string key)
        {
            using (var transport = new ValidationTransport("{}", key: key))
            {
                Assert.Null(transport.Manager.ValidateMemberSession(Session, MemberId, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("fixture%26other%3Dvalue", "fixture%26session%3Dvalue")]
        [InlineData("fixture&other=value+/?#雪", "  fixture&session=value+/?#雪  ")]
        public void EncodesEachCredentialAsOneQueryValue(string key, string session)
        {
            using (var transport = new ValidationTransport("{}", key: key))
            {
                Assert.NotNull(transport.Manager.ValidateMemberSession(session, MemberId, out var error));
                Assert.Empty(error);
                transport.AssertValidationRequest(key, session);
            }
        }

        [Theory]
        [InlineData(201)]
        [InlineData(204)]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(401)]
        [InlineData(500)]
        public void Non200ResponsesDoNotExposeUntrustedBodiesOrFollowRedirects(int status)
        {
            using (var transport = new ValidationTransport("{\"fixture-private\":true}", status))
            {
                Assert.Null(transport.Manager.ValidateMemberSession(Session, MemberId, out var error));
                Assert.Equal("Session validation request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                transport.AssertValidationRequest();
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("network", "Session validation request failed.")]
        [InlineData("timeout", "Session validation request was canceled or timed out.")]
        public void TransportFailuresReturnFixedErrors(string failure, string expected)
        {
            using (var transport = new ValidationTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.ValidateMemberSession(Session, MemberId, out var error));
                Assert.Equal(expected, error);
                transport.AssertValidationRequest();
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallingContext()
        {
            using (var transport = new ValidationTransport("{\"authenticated\":false}", asynchronous: true))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var result = transport.Manager.ValidateMemberSession(Session, MemberId, out var error);
                        return Tuple.Create(result, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(previous); }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.False(task.Result.Item1["authenticated"].Value<bool>());
                Assert.Empty(task.Result.Item2);
                transport.AssertValidationRequest();
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingTypedValidationRetainsItsResponseAndInputContract(bool status)
        {
            var body = "{\"status\":" + (status ? "true" : "false") + ",\"member_id\":42,\"session_id\":7}";
            using (var transport = new ValidationTransport(body, key: "fixture-key"))
            {
                var parameters = new MemberParameters { SessionGuid = "fixture-session", MemberId = 42, Format = "json" };
                var result = transport.Manager.ValidateSession(parameters, out var error);
                Assert.True(string.IsNullOrEmpty(error));
                Assert.Equal(status, result.Status);
                Assert.Equal(42, result.MemberId);
                Assert.Equal(7, result.SessionId);
                Assert.Equal("fixture-session", parameters.SessionGuid);
                Assert.Equal(42, parameters.MemberId);
                transport.AssertValidationRequest("fixture-key", "fixture-session", 42, "");
            }
        }

        [Fact]
        public void ExistingExpiryRetainsItsSeparateUserQueryAndOpaqueBody()
        {
            using (var transport = new ValidationTransport("fixture opaque receipt"))
            {
                var result = transport.Manager.ExpireMemberSession(Session, MemberId, out var error);
                Assert.Empty(error);
                Assert.Equal(Encoding.UTF8.GetBytes("fixture opaque receipt"), result);
                Assert.Equal(1, transport.Sends);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/datafeed/session/expire_session.php", transport.Uri.AbsolutePath);
                Assert.Null(transport.RequestContent);
                Assert.Empty(transport.Accept);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
                Assert.Equal(4, query.Count);
                Assert.Equal(Key, query["api_key"]);
                Assert.Equal(Session, query["session_guid"]);
                Assert.Equal(MemberId.ToString(CultureInfo.InvariantCulture), query["user_id"]);
                Assert.Equal("json", query["format"]);
                Assert.Null(query["member_id"]);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class ObservedContent : ByteArrayContent
        {
            internal ObservedContent(string body) : base(Encoding.UTF8.GetBytes(body)) { }
            internal bool Disposed { get; private set; }
            protected override void Dispose(bool disposing)
            {
                if (disposing) Disposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class ValidationTransport : HttpMessageHandler
        {
            private readonly string _body;
            private readonly int _status;
            private readonly string _failure;
            private readonly bool _asynchronous;
            private bool _disposed;

            internal ValidationTransport(string body, int status = 200, string key = Key,
                string failure = null, bool asynchronous = false)
            {
                _body = body;
                _status = status;
                _failure = failure;
                _asynchronous = asynchronous;
                Client = HttpClientHolderManager.CreateHttpClient("https://api.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Client.DefaultRequestHeaders.Accept.Clear();
                Manager = new Route4MeManager(Client, key,
                    _ => new HttpClientHolder(Client, "https://api.route4me.com"));
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpContent RequestContent { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal ObservedContent ResponseContent { get; private set; }

            internal void AssertValidationRequest(string key = Key, string session = Session, long memberId = MemberId,
                string accept = "application/json")
            {
                Assert.Equal(1, Sends);
                Assert.Equal(HttpMethod.Get, Method);
                Assert.Equal("https://api.route4me.com", Uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal("/datafeed/session/validate_session.php", Uri.AbsolutePath);
                Assert.Empty(Uri.Fragment);
                Assert.Null(RequestContent);
                Assert.Equal(accept, Accept);
                Assert.False(HasCookie);
                Assert.False(HasAuthorization);
                Assert.Equal(TimeSpan.FromMinutes(30), Client.Timeout);
                var query = HttpUtility.ParseQueryString(Uri.Query, Encoding.UTF8);
                Assert.Equal(4, query.Count);
                Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(session, Assert.Single(query.GetValues("session_guid")));
                Assert.Equal(memberId.ToString(CultureInfo.InvariantCulture), Assert.Single(query.GetValues("member_id")));
                Assert.Equal("json", Assert.Single(query.GetValues("format")));
                Assert.Null(query["user_id"]);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                RequestContent = request.Content;
                Accept = request.Headers.Accept.ToString();
                HasCookie = request.Headers.Contains("Cookie");
                HasAuthorization = request.Headers.Authorization != null;
                if (_asynchronous) await Task.Yield();
                if (_failure == "network") throw new HttpRequestException("fixture-private-exception");
                if (_failure == "timeout") throw new OperationCanceledException("fixture-private-exception");
                var response = new HttpResponseMessage((HttpStatusCode)_status) { RequestMessage = request };
                if (_body != null) response.Content = ResponseContent = new ObservedContent(_body);
                if (_status == 302 || _status == 307)
                    response.Headers.Location = new Uri("https://example.invalid/not-followed");
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !_disposed)
                {
                    _disposed = true;
                    Client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
