using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacySessionExpiryTests
    {
        private const string Key = "fixture-key +/?&#% 雪";
        private const string Session = "fixture-session +/?&#% 雪";
        private const long UserId = 9007199254740993L;

        [Theory]
        [InlineData("json")]
        [InlineData("null")]
        [InlineData("text")]
        [InlineData("malformed")]
        [InlineData("binary")]
        [InlineData("empty")]
        [InlineData("absent")]
        public void PreservesEveryHttp200BodyWithoutInterpretingIt(string kind)
        {
            var body = FixtureBody(kind);
            using (var transport = new ExpiryTransport(body))
            {
                var result = transport.Manager.ExpireMemberSession(Session, UserId, out var error);
                Assert.Empty(error);
                Assert.NotNull(result);
                Assert.Equal(body ?? Array.Empty<byte>(), result);
                transport.AssertExpiryRequest();
                if (transport.ResponseContent != null) Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("fr-FR", long.MaxValue)]
        [InlineData("ar-SA", 9007199254740993L)]
        [InlineData("tr-TR", 1L)]
        public void PreservesTheFullWidthUserIdAcrossCultures(string culture, long userId)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                using (var transport = new ExpiryTransport(Array.Empty<byte>()))
                {
                    Assert.Empty(transport.Manager.ExpireMemberSession(Session, userId, out var error));
                    Assert.Empty(error);
                    transport.AssertExpiryRequest(userId: userId);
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
            using (var transport = new ExpiryTransport(Array.Empty<byte>()))
            {
                Assert.Null(transport.Manager.ExpireMemberSession(session, UserId, out var error));
                Assert.Equal("A session GUID and positive user ID are required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(-1L)]
        [InlineData(long.MinValue)]
        public void RequiresAPositiveUserId(long userId)
        {
            using (var transport = new ExpiryTransport(Array.Empty<byte>()))
            {
                Assert.Null(transport.Manager.ExpireMemberSession(Session, userId, out var error));
                Assert.Equal("A session GUID and positive user ID are required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredKey(string key)
        {
            using (var transport = new ExpiryTransport(Array.Empty<byte>(), key: key))
            {
                Assert.Null(transport.Manager.ExpireMemberSession(Session, UserId, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("fixture%26other%3Dvalue", "fixture%26session%3Dvalue")]
        [InlineData("fixture&other=value+/?#雪", "  fixture&session=value+/?#雪  ")]
        public void EncodesTheKeyAndSessionAsSeparateSingleValues(string key, string session)
        {
            using (var transport = new ExpiryTransport(Array.Empty<byte>(), key: key))
            {
                Assert.Empty(transport.Manager.ExpireMemberSession(session, UserId, out var error));
                Assert.Empty(error);
                transport.AssertExpiryRequest(key, session);
            }
        }

        [Theory]
        [InlineData(201)]
        [InlineData(204)]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(401)]
        [InlineData(500)]
        public void OnlyHttp200ReturnsBytesAndOtherStatusesHaveFixedErrors(int status)
        {
            using (var transport = new ExpiryTransport(Encoding.UTF8.GetBytes("fixture-private-response"), status))
            {
                Assert.Null(transport.Manager.ExpireMemberSession(Session, UserId, out var error));
                Assert.Equal("Session expiry request failed (HTTP " + status.ToString(CultureInfo.InvariantCulture) + ").",
                    error);
                transport.AssertExpiryRequest();
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("network", "Session expiry request failed.")]
        [InlineData("timeout", "Session expiry request was canceled or timed out.")]
        public void TransportFailuresReturnFixedErrors(string failure, string expected)
        {
            using (var transport = new ExpiryTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.ExpireMemberSession(Session, UserId, out var error));
                Assert.Equal(expected, error);
                transport.AssertExpiryRequest();
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallingContext()
        {
            var body = FixtureBody("binary");
            using (var transport = new ExpiryTransport(body, asynchronous: true))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var result = transport.Manager.ExpireMemberSession(Session, UserId, out var error);
                        return Tuple.Create(result, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(previous); }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.Equal(body, task.Result.Item1);
                Assert.Empty(task.Result.Item2);
                transport.AssertExpiryRequest();
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingSessionValidationRetainsItsMemberQueryAndTypedResponse(bool status)
        {
            var body = Encoding.UTF8.GetBytes("{\"status\":" + (status ? "true" : "false") + ",\"member_id\":42}");
            using (var transport = new ExpiryTransport(body, key: "fixture-key"))
            {
                var parameters = new MemberParameters { SessionGuid = "fixture-session", MemberId = 42, Format = "json" };
                var result = transport.Manager.ValidateSession(parameters, out var error);

                Assert.True(string.IsNullOrEmpty(error));
                Assert.Equal(status, result.Status);
                Assert.Equal(42, result.MemberId);
                Assert.Equal(1, transport.Sends);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/datafeed/session/validate_session.php", transport.Uri.AbsolutePath);
                Assert.Null(transport.RequestContent);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
                Assert.Equal(4, query.Count);
                Assert.Equal("fixture-key", Assert.Single(query.GetValues("api_key")));
                Assert.Equal("fixture-session", Assert.Single(query.GetValues("session_guid")));
                Assert.Equal("42", Assert.Single(query.GetValues("member_id")));
                Assert.Equal("json", Assert.Single(query.GetValues("format")));
                Assert.Null(query["user_id"]);
                Assert.Equal("fixture-session", parameters.SessionGuid);
                Assert.Equal(42, parameters.MemberId);
            }
        }

        [Fact]
        public void ExistingGeofenceMutationRetainsItsFormAndOpaqueResponse()
        {
            var body = FixtureBody("binary");
            using (var transport = new ExpiryTransport(body, key: "fixture-key"))
            {
                var result = transport.Manager.UpdateAccountGeofenceSettings("fixture-type", "0", "0", out var error);
                Assert.Empty(error);
                Assert.Equal(body, result.RawBody);
                Assert.Equal(HttpStatusCode.OK, result.StatusCode);
                Assert.Equal(1, transport.Sends);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal("/actions/myAccount_settings_action.php", transport.Uri.AbsolutePath);
                Assert.StartsWith("multipart/form-data", transport.ContentType);
                Assert.Contains("geofence_type", transport.RequestBody);
                Assert.Contains("geofence_size", transport.RequestBody);
                Assert.Contains("geofence_time_on_site", transport.RequestBody);
                Assert.Contains("fixture-type", transport.RequestBody);
                Assert.Empty(transport.Accept);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
                Assert.Single(query.AllKeys);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        private static byte[] FixtureBody(string kind)
        {
            switch (kind)
            {
                case "json": return Encoding.UTF8.GetBytes("{\"status\":false,\"future\":[null,0]}");
                case "null": return Encoding.UTF8.GetBytes("null");
                case "text": return Encoding.UTF8.GetBytes("fixture receipt\r\n北");
                case "malformed": return Encoding.UTF8.GetBytes("{\"fixture\":]}");
                case "binary": return new byte[] { 0, 255, 128, 13, 10, 42 };
                case "empty": return Array.Empty<byte>();
                case "absent": return null;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class ObservedContent : ByteArrayContent
        {
            internal ObservedContent(byte[] body) : base(body) { }
            internal bool Disposed { get; private set; }
            protected override void Dispose(bool disposing)
            {
                if (disposing) Disposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class ExpiryTransport : HttpMessageHandler
        {
            private readonly byte[] _body;
            private readonly int _status;
            private readonly string _failure;
            private readonly bool _asynchronous;
            private bool _disposed;

            internal ExpiryTransport(byte[] body, int status = 200, string key = Key,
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
            internal string RequestBody { get; private set; }
            internal string ContentType { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal ObservedContent ResponseContent { get; private set; }

            internal void AssertExpiryRequest(string key = Key, string session = Session, long userId = UserId)
            {
                Assert.Equal(1, Sends);
                Assert.Equal(HttpMethod.Get, Method);
                Assert.Equal("https://api.route4me.com", Uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal("/datafeed/session/expire_session.php", Uri.AbsolutePath);
                Assert.Empty(Uri.Fragment);
                Assert.Null(RequestContent);
                Assert.Null(RequestBody);
                Assert.Null(ContentType);
                Assert.Empty(Accept);
                Assert.False(HasCookie);
                Assert.False(HasAuthorization);
                Assert.Equal(TimeSpan.FromMinutes(30), Client.Timeout);
                var query = HttpUtility.ParseQueryString(Uri.Query, Encoding.UTF8);
                Assert.Equal(4, query.Count);
                Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(session, Assert.Single(query.GetValues("session_guid")));
                Assert.Equal(userId.ToString(CultureInfo.InvariantCulture), Assert.Single(query.GetValues("user_id")));
                Assert.Equal("json", Assert.Single(query.GetValues("format")));
                Assert.Null(query["member_id"]);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                RequestContent = request.Content;
                RequestBody = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                ContentType = request.Content?.Headers.ContentType?.ToString();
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
