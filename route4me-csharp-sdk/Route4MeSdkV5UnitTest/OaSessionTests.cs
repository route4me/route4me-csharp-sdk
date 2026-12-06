using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Numerics;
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
    public class OaSessionTests
    {
        private const string FixtureEmail = "fixture+test@example.invalid";
        private const string FixturePassword = "fixture-only \"quoted\" \\ + & 雪\r\n";
        private const string FixtureToken = "fixture-session-only+/=%";
        private const string ManagerKey = "fixture-manager-only &ignored=true";
        private const string LargeInteger = "1234567890123456789012345678901234567890";
        private const string FixtureCookie = "oa_session=fixture-logout-only";
        private static readonly Uri OaLogoutUri = new Uri("https://oa.route4me.com/api/v1/user/logout");

        [Theory]
        [InlineData(null)]
        [InlineData(ManagerKey)]
        public void LogoutSendsOnlyCookiesScopedToThePublishedRequest(string managerKey)
        {
            const string payload = "{\"status\":\"logout\",\"details\":{\"flag\":false,\"id\":9007199254740993}}";
            using (var transport = new SessionTransport(payload, managerKey: managerKey))
            {
                var cookies = CreateLogoutCookies();
                cookies.Add(new Uri("https://different.invalid"), new Cookie("unrelated", "fixture-other-host", "/"));
                cookies.Add(new Uri("https://oa.route4me.com/unrelated"),
                    new Cookie("other_path", "fixture-other-path", "/unrelated"));
                var result = transport.Manager.LogoutOa(cookies, out var error);

                Assert.Empty(error);
                Assert.Equal("logout", (string) result["status"]);
                Assert.False((bool) result["details"]["flag"]);
                Assert.Equal(9007199254740993L, (long) result["details"]["id"]);
                AssertLogoutRequest(Assert.Single(transport.Requests));
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("other host")]
        [InlineData("other path")]
        [InlineData("expired")]
        public void LogoutRequiresACookieForTheExactService(string condition)
        {
            CookieContainer cookies = null;
            if (condition != "null")
            {
                cookies = new CookieContainer();
                var uri = condition == "other host" ? new Uri("https://different.invalid") :
                    condition == "other path" ? new Uri("https://oa.route4me.com/separate") : OaLogoutUri;
                var cookie = new Cookie("session", "fixture-unavailable", condition == "other path" ? "/separate" : "/");
                if (condition == "expired") cookie.Expires = DateTime.UtcNow.AddDays(-1);
                cookies.Add(uri, cookie);
            }
            using (var transport = new SessionTransport("{}"))
            {
                Assert.Null(transport.Manager.LogoutOa(cookies, out var error));
                Assert.Equal("Operational Assessment session cookies are required.", error);
                Assert.Empty(transport.Requests);
            }
        }

        [Theory]
        [InlineData(204, null, null, "")]
        [InlineData(200, "null", null, "")]
        [InlineData(200, "{\"error\":\"synthetic service message\"}", null, "")]
        [InlineData(200, "[\"fixture-private-response\"]", null, "response was not a JSON object.")]
        [InlineData(307, "fixture-private-response", null, "request failed (HTTP 307).")]
        [InlineData(401, "fixture-private-response", null, "request failed (HTTP 401).")]
        [InlineData(200, null, "network", "request failed.")]
        [InlineData(200, null, "timeout", "request was canceled or timed out.")]
        public void LogoutPreservesServiceResultsAndSanitizesFailures(int status, string payload, string failure,
            string expectedError)
        {
            using (var transport = new SessionTransport(payload, status, failure: failure))
            {
                var result = transport.Manager.LogoutOa(CreateLogoutCookies(), out var error);

                Assert.Equal(expectedError == "" ? "" : "OA logout " + expectedError, error);
                if (payload == "{\"error\":\"synthetic service message\"}")
                    Assert.Equal("synthetic service message", (string) result["error"]);
                else
                    Assert.Null(result);
                AssertLogoutRequest(Assert.Single(transport.Requests));
            }
        }

        [Fact]
        public void LogoutCookiesAreConfinedToTheExplicitRequest()
        {
            using (var transport = new SessionTransport("{}"))
            {
                Assert.NotNull(transport.Manager.LogoutOa(CreateLogoutCookies(), out var logoutError));
                Assert.NotNull(transport.Manager.GetOaApiKeys(FixtureToken, out var listError));
                Assert.NotNull(transport.Manager.LoginOa(FixtureEmail, FixturePassword, out var loginError));
                Assert.Empty(logoutError);
                Assert.Empty(listError);
                Assert.Empty(loginError);
                Assert.Equal(3, transport.Requests.Count);
                AssertLogoutRequest(transport.Requests[0]);
                AssertRequest(transport.Requests[1], false);
                AssertRequest(transport.Requests[2], true);
            }
        }

        private static CookieContainer CreateLogoutCookies()
        {
            var cookies = new CookieContainer();
            cookies.Add(OaLogoutUri, new Cookie("oa_session", "fixture-logout-only", "/api/v1/user") { Secure = true });
            return cookies;
        }

        private static void AssertLogoutRequest(CapturedRequest request)
        {
            AssertRequest(request, HttpMethod.Get, "/api/v1/user/logout", hasCookie: true);
            Assert.Equal(FixtureCookie, request.Cookie);
            Assert.Empty(request.Uri.Query);
            Assert.Null(request.AuthToken);
            Assert.False(request.HasBody);
            Assert.Null(request.ContentType);
        }

        [Fact]
        public async Task LoginSendsOnlyTheExactJsonFieldsAndOwnsItsContent()
        {
            using (var transport = new SessionTransport("{\"user\":{},\"token\":\"fixture-result-only\"}"))
            {
                var result = transport.Manager.LoginOa(FixtureEmail, FixturePassword, out var error);
                Assert.Empty(error);
                Assert.Equal("fixture-result-only", result["token"].Value<string>());
                var request = Assert.Single(transport.Requests);
                AssertRequest(request, true);
                Assert.Empty(request.Uri.Query);
                Assert.Null(request.AuthToken);
                Assert.Equal("application/json", request.ContentType);
                var body = JObject.Parse(request.Body);
                Assert.Equal(2, body.Count);
                Assert.Equal(FixtureEmail, body["email"].Value<string>());
                Assert.Equal(FixturePassword, body["password"].Value<string>());
                Assert.True(transport.ResponseContent.Disposed);
                await Assert.ThrowsAsync<ObjectDisposedException>(() => request.Content.ReadAsStringAsync());
                Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            }
        }

        [Theory]
        [InlineData("fixture-session-only+/=%")]
        [InlineData("fixture%26other%3Dvalue&?+#")]
        public void KeyListSendsTheSuppliedTokenOnlyInItsHeader(string token)
        {
            using (var transport = new SessionTransport("{\"data\":[],\"metadata\":{\"total\":0}}"))
            {
                var result = transport.Manager.GetOaApiKeys(token, out var error, 0, 10);
                Assert.Empty(error);
                Assert.Empty((JArray)result["data"]);
                var request = Assert.Single(transport.Requests);
                AssertRequest(request, false);
                Assert.Equal(token, request.AuthToken);
                Assert.Equal(1, request.AuthTokenValueCount);
                Assert.False(request.HasBody);
                Assert.Null(request.ContentType);
                var query = HttpUtility.ParseQueryString(request.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("0", query["offset"]);
                Assert.Equal("10", query["limit"]);
                Assert.Null(query["api_key"]);
                Assert.Null(query["auth_token"]);
                Assert.Null(query["x-auth-token"]);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData(ManagerKey)]
        public void KeyCreationSendsOneAuthorizedPostAndPreservesTheReceipt(string managerKey)
        {
            const string userId = " 00042/雪 ";
            const string receipt = "{\"data\":{\"owner_id\":\"00042\",\"public\":\"fixture-public-value\"," +
                "\"private\":\"fixture-private-value\",\"ttl\":9007199254740993,\"is_active\":false," +
                "\"extra\":{\"when\":\"2030-01-02T03:04:05Z\",\"value\":null}}}";
            using (var transport = new SessionTransport(receipt, status: 201, managerKey: managerKey))
            {
                var result = transport.Manager.CreateOaApiKey(FixtureToken, userId, out var error);
                Assert.Empty(error);
                var data = result["data"];
                Assert.Equal("00042", data["owner_id"].Value<string>());
                Assert.Equal("fixture-public-value", data["public"].Value<string>());
                Assert.Equal("fixture-private-value", data["private"].Value<string>());
                Assert.Equal(9007199254740993L, data["ttl"].Value<long>());
                Assert.False(data["is_active"].Value<bool>());
                Assert.Equal(JTokenType.String, data["extra"]["when"].Type);
                Assert.Equal(JTokenType.Null, data["extra"]["value"].Type);
                var request = Assert.Single(transport.Requests);
                AssertRequest(request, HttpMethod.Post, "/api/v1/api_keys");
                Assert.Empty(request.Uri.Query);
                Assert.Equal(FixtureToken, request.AuthToken);
                Assert.Equal(1, request.AuthTokenValueCount);
                Assert.Equal("application/json", request.ContentType);
                var body = JObject.Parse(request.Body);
                Assert.Single(body.Properties());
                Assert.Equal(userId, body["user_id"].Value<string>());
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void KeyCreationRequiresAnExplicitOwner(string userId)
        {
            using (var transport = new SessionTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateOaApiKey(FixtureToken, userId, out var error));
                Assert.Equal("An explicit OA user ID is required.", error);
                Assert.Empty(transport.Requests);
            }
        }

        [Theory]
        [InlineData(204, null, null, "")]
        [InlineData(200, "null", null, "")]
        [InlineData(302, "fixture-private-response", null, "request failed (HTTP 302).")]
        [InlineData(403, "fixture-private-response", null, "request failed (HTTP 403).")]
        [InlineData(500, "fixture-private-response", null, "request failed (HTTP 500).")]
        [InlineData(200, "[\"fixture-private-response\"]", null, "response was not a JSON object.")]
        [InlineData(200, null, "network", "request failed.")]
        [InlineData(200, null, "timeout", "request was canceled or timed out.")]
        public void KeyCreationDoesNotRetryOrExposeResponseDetails(int status, string response, string failure,
            string expectedError)
        {
            using (var transport = new SessionTransport(response, status, failure: failure))
            {
                Assert.Null(transport.Manager.CreateOaApiKey(FixtureToken, "fixture-user", out var error));
                Assert.Equal(expectedError.Length == 0 ? "" : "OA API key creation " + expectedError, error);
                var request = Assert.Single(transport.Requests);
                AssertRequest(request, HttpMethod.Post, "/api/v1/api_keys");
                Assert.Empty(request.Uri.Query);
                Assert.Equal(FixtureToken, request.AuthToken);
            }
        }

        [Theory]
        [InlineData(null, null, "")]
        [InlineData("0", null, "?offset=0")]
        [InlineData(null, "0", "?limit=0")]
        [InlineData("-1", "0", "?offset=-1&limit=0")]
        public void PagingOmitsNullAndPreservesSuppliedValues(string offset, string limit, string expectedQuery)
        {
            using (var transport = new SessionTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetOaApiKeys(FixtureToken, out var error,
                    ParseInteger(offset), ParseInteger(limit)));
                Assert.Empty(error);
                Assert.Equal(expectedQuery, Assert.Single(transport.Requests).Uri.Query);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void PagingPreservesUnrestrictedIntegersAcrossCultures(string culture)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new SessionTransport("{}"))
                {
                    Assert.NotNull(transport.Manager.GetOaApiKeys(FixtureToken, out var error,
                        BigInteger.Parse(LargeInteger), -BigInteger.Parse(LargeInteger)));
                    Assert.Empty(error);
                    var query = HttpUtility.ParseQueryString(Assert.Single(transport.Requests).Uri.Query);
                    Assert.Equal(LargeInteger, query["offset"]);
                    Assert.Equal("-" + LargeInteger, query["limit"]);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(true, null)]
        [InlineData(true, "")]
        [InlineData(false, null)]
        [InlineData(false, "")]
        public void NeitherOperationRequiresAManagerApiKey(bool login, string managerKey)
        {
            using (var transport = new SessionTransport("{}", managerKey: managerKey))
            {
                Assert.NotNull(Call(transport.Manager, login, out var error));
                Assert.Empty(error);
                var request = Assert.Single(transport.Requests);
                AssertRequest(request, login);
                Assert.Empty(request.Uri.Query);
            }
        }

        [Theory]
        [InlineData(null, "fixture-only")]
        [InlineData("fixture@example.invalid", null)]
        [InlineData(null, null)]
        public void NullLoginArgumentsFailBeforeTransport(string email, string password)
        {
            using (var transport = new SessionTransport("{}"))
            {
                Assert.Null(transport.Manager.LoginOa(email, password, out var error));
                Assert.Equal("OA login requires non-null email and password strings.", error);
                Assert.Empty(transport.Requests);
            }
        }

        [Theory]
        [InlineData("", "fixture-only")]
        [InlineData("fixture@example.invalid", "")]
        [InlineData("", "")]
        public void EmptyLoginStringsRemainAvailableForServerValidation(string email, string password)
        {
            using (var transport = new SessionTransport("{}"))
            {
                Assert.NotNull(transport.Manager.LoginOa(email, password, out var error));
                Assert.Empty(error);
                var body = JObject.Parse(Assert.Single(transport.Requests).Body);
                Assert.Equal(email, body["email"].Value<string>());
                Assert.Equal(password, body["password"].Value<string>());
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData("fixture\rInjected: value")]
        [InlineData("fixture\nInjected: value")]
        public void MissingOrMultilineTokensFailBeforeTransport(string token)
        {
            using (var transport = new SessionTransport("{}"))
            {
                Assert.Null(transport.Manager.GetOaApiKeys(token, out var error));
                Assert.Equal("A nonempty, single-line OA authentication token is required.", error);
                Assert.Null(transport.Manager.CreateOaApiKey(token, "fixture-user", out var createError));
                Assert.Equal(error, createError);
                Assert.Empty(transport.Requests);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PreservesTheFullAuthorizedObjectWithoutInferringSuccess(bool login)
        {
            const string row = "{\"member_id\":9007199254740993,\"api_key\":\"fixture-response-only\"," +
                "\"active\":false,\"missing\":null,\"ratio\":0.1234567890123456789012345678," +
                "\"when\":\"2030-01-02T03:04:05Z\",\"future\":{\"values\":[0,{},[],null]}}";
            var body = login ? "{\"user\":" + row + ",\"token\":\"fixture-result-only\",\"status\":false}" :
                "{\"data\":[" + row + "],\"metadata\":{\"total\":9007199254740993},\"status\":false}";
            using (var transport = new SessionTransport(body))
            {
                var result = Call(transport.Manager, login, out var error);
                Assert.Empty(error);
                Assert.False(result["status"].Value<bool>());
                var data = login ? result["user"] : result["data"][0];
                Assert.Equal(9007199254740993L, data["member_id"].Value<long>());
                Assert.Equal("fixture-response-only", data["api_key"].Value<string>());
                Assert.False(data["active"].Value<bool>());
                Assert.Equal(JTokenType.Null, data["missing"].Type);
                Assert.Equal(0.1234567890123456789012345678m, data["ratio"].Value<decimal>());
                Assert.Equal(JTokenType.String, data["when"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", data["when"].Value<string>());
                Assert.True(JToken.DeepEquals(JArray.Parse("[0,{},[],null]"), data["future"]["values"]));
                if (!login) Assert.Equal(9007199254740993L, result["metadata"]["total"].Value<long>());
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData(true, "", 200)]
        [InlineData(true, "null", 200)]
        [InlineData(true, null, 204)]
        [InlineData(false, "", 200)]
        [InlineData(false, "null", 200)]
        [InlineData(false, null, 204)]
        public void EmptySuccessReturnsNullWithoutInventingAResult(bool login, string body, int status)
        {
            using (var transport = new SessionTransport(body, status))
            {
                Assert.Null(Call(transport.Manager, login, out var error));
                Assert.Empty(error);
                Assert.Single(transport.Requests);
                if (transport.ResponseContent != null) Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData(true, "[]")]
        [InlineData(true, "true")]
        [InlineData(true, "{\"invalid\":]}")]
        [InlineData(false, "[]")]
        [InlineData(false, "true")]
        [InlineData(false, "{\"invalid\":]}")]
        public void ParsingErrorsNeverExposeResponseDetails(bool login, string body)
        {
            using (var transport = new SessionTransport(body))
            {
                Assert.Null(Call(transport.Manager, login, out var error));
                Assert.Equal(Label(login) + " response was not a JSON object.", error);
                Assert.Single(transport.Requests);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData(true, 302)]
        [InlineData(true, 307)]
        [InlineData(true, 401)]
        [InlineData(true, 500)]
        [InlineData(false, 302)]
        [InlineData(false, 307)]
        [InlineData(false, 403)]
        [InlineData(false, 500)]
        public async Task HttpErrorsAreFixedAndDoNotRetryOrForwardCredentials(bool login, int status)
        {
            using (var transport = new SessionTransport("fixture-private-response-only", status))
            {
                Assert.Null(Call(transport.Manager, login, out var error));
                Assert.Equal(Label(login) + " request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                var request = Assert.Single(transport.Requests);
                AssertRequest(request, login);
                Assert.True(transport.ResponseContent.Disposed);
                if (login)
                    await Assert.ThrowsAsync<ObjectDisposedException>(() => request.Content.ReadAsStringAsync());
            }
        }

        [Theory]
        [InlineData(true, "network", "failed.")]
        [InlineData(false, "network", "failed.")]
        [InlineData(true, "timeout", "was canceled or timed out.")]
        [InlineData(false, "timeout", "was canceled or timed out.")]
        public async Task TransportErrorsAreFixedAndDoNotRetry(bool login, string failure, string suffix)
        {
            using (var transport = new SessionTransport(null, failure: failure))
            {
                Assert.Null(Call(transport.Manager, login, out var error));
                Assert.Equal(Label(login) + " request " + suffix, error);
                var request = Assert.Single(transport.Requests);
                AssertRequest(request, login);
                if (login)
                    await Assert.ThrowsAsync<ObjectDisposedException>(() => request.Content.ReadAsStringAsync());
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ActualAsyncTransportCompletesWithoutPumpingTheCallingContext(bool login)
        {
            using (var transport = new SessionTransport("{}", asynchronous: true))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var result = Call(transport.Manager, login, out var error);
                        return Tuple.Create(result, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(previous); }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.NotNull(task.Result.Item1);
                Assert.Empty(task.Result.Item2);
                Assert.Single(transport.Requests);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Fact]
        public void DoesNotPersistATokenOrAttachItToAnotherRequest()
        {
            using (var transport = new SessionTransport("{\"user\":{},\"token\":\"fixture-result-only\"}"))
            {
                Assert.NotNull(transport.Manager.GetOaApiKeys(FixtureToken, out var listError));
                Assert.NotNull(transport.Manager.LoginOa(FixtureEmail, FixturePassword, out var loginError));
                Assert.NotNull(transport.Manager.GetOaParticipant("fixture-account", out var accountError));
                Assert.Empty(listError);
                Assert.Empty(loginError);
                Assert.Empty(accountError);
                Assert.Equal(3, transport.Requests.Count);
                Assert.Equal(FixtureToken, transport.Requests[0].AuthToken);
                Assert.Null(transport.Requests[1].AuthToken);
                Assert.Null(transport.Requests[2].AuthToken);
                Assert.False(transport.Client.DefaultRequestHeaders.Contains("x-auth-token"));
                Assert.All(transport.Requests, request => Assert.False(request.HasCookie));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingOaAccountOperationsKeepTheirOwnAuthenticationAndBody(bool update)
        {
            using (var transport = new SessionTransport("{\"data\":{},\"metadata\":{}}"))
            {
                JObject result;
                string error;
                if (update)
                    result = transport.Manager.UpdateOaParticipant("fixture-account",
                        new JObject { ["name"] = "Fixture account" }, out error);
                else result = transport.Manager.GetOaParticipant("fixture-account", out error);
                Assert.NotNull(result);
                Assert.Empty(error);
                var request = Assert.Single(transport.Requests);
                Assert.Equal(update ? HttpMethod.Put : HttpMethod.Get, request.Method);
                Assert.Equal("/api/v1/user/participants/fixture-account", request.Uri.AbsolutePath);
                Assert.Null(request.AuthToken);
                var query = HttpUtility.ParseQueryString(request.Uri.Query);
                Assert.Single(query.AllKeys);
                Assert.Equal(ManagerKey, query["api_key"]);
                Assert.Equal(update, request.HasBody);
                if (update) Assert.Equal("Fixture account", JObject.Parse(request.Body)["name"].Value<string>());
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Fact]
        public void OaClientFactoryRetainsCertificateValidationAndDisablesCookiesAndRedirects()
        {
            using (var handler = HttpClientHolderManager.CreateHttpMessageHandler(new Uri("https://oa.route4me.com"),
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
                    var standard = Assert.IsType<HttpClientHandler>(handler);
                    Assert.False(standard.AllowAutoRedirect);
                    Assert.False(standard.UseCookies);
                    Assert.Null(standard.ServerCertificateCustomValidationCallback);
                }
            }
        }

        private static BigInteger? ParseInteger(string value)
        {
            return value == null ? (BigInteger?)null : BigInteger.Parse(value, CultureInfo.InvariantCulture);
        }

        private static string Label(bool login) => login ? "OA login" : "OA API key list";

        private static JObject Call(Route4MeManager manager, bool login, out string error)
        {
            return login ? manager.LoginOa(FixtureEmail, FixturePassword, out error) :
                manager.GetOaApiKeys(FixtureToken, out error);
        }

        private static void AssertRequest(CapturedRequest request, bool login)
        {
            AssertRequest(request, login ? HttpMethod.Post : HttpMethod.Get,
                login ? "/api/v1/user/login" : "/api/v1/api_keys");
        }

        private static void AssertRequest(CapturedRequest request, HttpMethod method, string path, bool hasCookie = false)
        {
            Assert.Equal(method, request.Method);
            Assert.Equal("https://oa.route4me.com", request.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(path, request.Uri.AbsolutePath);
            Assert.Empty(request.Uri.Fragment);
            Assert.Equal("application/json", request.Accept);
            Assert.Equal(hasCookie, request.HasCookie);
            Assert.False(request.HasAuthorization);
            Assert.False(request.HasApiKeyHeader);
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class CapturedRequest
        {
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Accept;
            internal string AuthToken;
            internal int AuthTokenValueCount;
            internal bool HasCookie;
            internal string Cookie;
            internal bool HasAuthorization;
            internal bool HasApiKeyHeader;
            internal bool HasBody;
            internal string Body;
            internal string ContentType;
            internal HttpContent Content;
        }

        private sealed class ObservedContent : StringContent
        {
            internal ObservedContent(string body) : base(body) { }
            internal bool Disposed { get; private set; }
            protected override void Dispose(bool disposing)
            {
                if (disposing) Disposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class SessionTransport : HttpMessageHandler
        {
            private readonly string _body;
            private readonly int _status;
            private readonly string _failure;
            private readonly bool _asynchronous;
            private bool _disposed;

            internal SessionTransport(string body, int status = 200, string managerKey = ManagerKey,
                string failure = null, bool asynchronous = false)
            {
                _body = body;
                _status = status;
                _failure = failure;
                _asynchronous = asynchronous;
                Client = HttpClientHolderManager.CreateHttpClient("https://oa.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Manager = new Route4MeManager(managerKey, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: Client);
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal List<CapturedRequest> Requests { get; } = new List<CapturedRequest>();
            internal ObservedContent ResponseContent { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var tokenValues = request.Headers.TryGetValues("x-auth-token", out var values) ?
                    values.ToArray() : new string[0];
                Requests.Add(new CapturedRequest
                {
                    Method = request.Method,
                    Uri = request.RequestUri,
                    Accept = request.Headers.Accept.ToString(),
                    AuthToken = tokenValues.FirstOrDefault(),
                    AuthTokenValueCount = tokenValues.Length,
                    HasCookie = request.Headers.Contains("Cookie"),
                    Cookie = request.Headers.TryGetValues("Cookie", out var cookieValues) ? string.Join("; ", cookieValues) : null,
                    HasAuthorization = request.Headers.Authorization != null,
                    HasApiKeyHeader = request.Headers.Contains("x-api-key") || request.Headers.Contains("api_key"),
                    HasBody = request.Content != null,
                    Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(),
                    ContentType = request.Content?.Headers.ContentType?.ToString(),
                    Content = request.Content
                });
                if (_asynchronous) await Task.Yield();
                if (_failure == "network") throw new HttpRequestException("fixture-private-error-only");
                if (_failure == "timeout") throw new OperationCanceledException("fixture-private-error-only");
                var response = new HttpResponseMessage((HttpStatusCode)_status);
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
