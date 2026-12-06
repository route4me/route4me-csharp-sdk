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
    public class LegacyMemberJsonAuthenticationTests
    {
        private const string ApiKey = "synthetic +/?%26&#雪";
        private const string Email = " synthetic+member@example.invalid ";
        private const string Password = "synthetic \t \"\r\n雪 and +&";
        private const string SessionFixture = "synthetic session";
        private const string ReturnedKey = "synthetic returned key";

        [Theory]
        [InlineData("integer", true)]
        [InlineData("string", false)]
        [InlineData("absent", false)]
        public async Task SendsOnlyThePublishedJsonAndPreservesMixedResponseTypes(string memberKind, bool status)
        {
            var fixture = "{\"status\":" + (status ? "true" : "false") +
                ",\"session_guid\":\"" + SessionFixture + "\",\"api_key\":\"" + ReturnedKey + "\"," +
                "\"session_id\":9007199254740993,\"date\":\"2030-01-02T03:04:05Z\"," +
                "\"unknown\":{\"flags\":[null,false,0],\"ratio\":0.1234567890123456789012345678}";
            if (memberKind == "integer")
                fixture += ",\"member_id\":9007199254740995";
            if (memberKind == "string")
                fixture += ",\"member_id\":\"0009007199254740995\"";

            using (var transport = new AuthenticationTransport(fixture + "}"))
            {
                var result = transport.Manager.AuthenticateLegacyMemberJson(Email, Password, out var error);

                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                Assert.NotNull(result);
                Assert.Equal(status, (bool)result["status"]);
                Assert.True((string)result["session_guid"] == SessionFixture, "Expected the confidential session field.");
                Assert.True((string)result["api_key"] == ReturnedKey, "Expected the confidential key field.");
                Assert.Equal(9007199254740993L, (long)result["session_id"]);
                Assert.Equal(JTokenType.String, result["date"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["unknown"]["ratio"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,false,0]"), result["unknown"]["flags"]));
                if (memberKind == "integer")
                {
                    Assert.Equal(JTokenType.Integer, result["member_id"].Type);
                    Assert.Equal(9007199254740995L, (long)result["member_id"]);
                }
                else if (memberKind == "string")
                {
                    Assert.Equal(JTokenType.String, result["member_id"].Type);
                    Assert.Equal("0009007199254740995", (string)result["member_id"]);
                }
                else
                {
                    Assert.Null(result["member_id"]);
                }

                AssertJsonRequest(transport, Email, Password);
                Assert.False(transport.ResponseStream.CanRead);
                await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.RequestContent.ReadAsByteArrayAsync());
            }
        }

        [Theory]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void RequiresBothInputStringsBeforeTransport(bool nullEmail, bool nullPassword)
        {
            using (var transport = new AuthenticationTransport(null))
            {
                var result = transport.Manager.AuthenticateLegacyMemberJson(nullEmail ? null : Email,
                    nullPassword ? null : Password, out var error);

                Assert.Null(result);
                Assert.True(error == "Legacy member authentication requires non-null email and password strings.",
                    "Expected a fixed input error.");
                Assert.Equal(0, transport.Calls);
                Assert.Equal(0, transport.OriginalClientAcquisitions);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SendsExplicitEmptyOrWhitespaceStringsAsSupplied(bool whitespace)
        {
            var email = whitespace ? "  \t" : "";
            var password = whitespace ? "\r\n " : "";
            using (var transport = new AuthenticationTransport("{}"))
            {
                Assert.NotNull(transport.Manager.AuthenticateLegacyMemberJson(email, password, out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                AssertJsonRequest(transport, email, password);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredManagerKeyBeforeTransport(string key)
        {
            using (var transport = new AuthenticationTransport(null, key: key))
            {
                Assert.Null(transport.Manager.AuthenticateLegacyMemberJson(Email, Password, out var error));
                Assert.True(error == "A Route4Me API key is required.", "Expected a fixed key error.");
                Assert.Equal(0, transport.Calls);
                Assert.Equal(0, transport.OriginalClientAcquisitions);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EncodesTheApiKeyAsOneOpaqueQueryValue(bool literalEscapes)
        {
            var key = literalEscapes ? "synthetic%26other%3Dvalue" : "synthetic &other=value/?+雪";
            using (var transport = new AuthenticationTransport("{}", key: key))
            {
                Assert.NotNull(transport.Manager.AuthenticateLegacyMemberJson(Email, Password, out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                AssertJsonRequest(transport, Email, Password, key);
            }
        }

        [Theory]
        [InlineData(301)]
        [InlineData(302)]
        [InlineData(303)]
        [InlineData(307)]
        [InlineData(308)]
        [InlineData(400)]
        [InlineData(401)]
        [InlineData(500)]
        public void ReturnsFixedStatusErrorsWithoutReplayingRequests(int status)
        {
            var fixture = "{\"detail\":\"" + ReturnedKey + "\"}";
            using (var transport = new AuthenticationTransport(fixture, status))
            {
                var result = transport.Manager.AuthenticateLegacyMemberJson(Email, Password, out var error);
                Assert.True(result == null, "Expected no response on a failed request.");
                Assert.True(error == "Legacy member authentication request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", "Expected a fixed HTTP status error.");
                AssertJsonRequest(transport, Email, Password);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("false")]
        [InlineData("42")]
        [InlineData("{\"unreadable\":]")]
        public void ReportsInvalidResponsesWithAFixedError(string fixture)
        {
            using (var transport = new AuthenticationTransport(fixture))
            {
                Assert.Null(transport.Manager.AuthenticateLegacyMemberJson(Email, Password, out var error));
                Assert.True(error == "Legacy member authentication response was not a JSON object.",
                    "Expected a fixed parsing error.");
                AssertJsonRequest(transport, Email, Password);
            }
        }

        [Theory]
        [InlineData("", 200)]
        [InlineData("null", 201)]
        [InlineData(null, 204)]
        public void EmptySuccessDoesNotInventAnAuthenticationResult(string fixture, int status)
        {
            using (var transport = new AuthenticationTransport(fixture, status))
            {
                Assert.Null(transport.Manager.AuthenticateLegacyMemberJson(Email, Password, out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected empty HTTP success.");
                AssertJsonRequest(transport, Email, Password);
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("read", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ReportsFixedTransportErrorsWithoutFallingBack(string failure, string suffix)
        {
            using (var transport = new AuthenticationTransport("", failure: failure))
            {
                Assert.Null(transport.Manager.AuthenticateLegacyMemberJson(Email, Password, out var error));
                Assert.True(error == "Legacy member authentication request " + suffix, "Expected a fixed transport error.");
                AssertJsonRequest(transport, Email, Password);
                if (failure == "read") Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingUserAuthenticationRemainsAFormRequestWithTypedResponse(bool status)
        {
            var fixture = "{\"status\":" + (status ? "true" : "false") +
                ",\"member_id\":42,\"session_guid\":\"" + SessionFixture + "\"}";
            using (var transport = new AuthenticationTransport(fixture, key: "synthetic-form-key"))
            {
                var result = transport.Manager.UserAuthentication(new MemberParameters
                {
                    StrEmail = Email,
                    StrPassword = Password,
                    Format = "json"
                }, out var error);

                Assert.True(string.IsNullOrEmpty(error), "Expected form response.");
                Assert.NotNull(result);
                Assert.Equal(status, result.Status);
                Assert.Equal(42, result.MemberId);
                Assert.True(result.SessionGuid == SessionFixture, "Expected the confidential session field.");
                AssertWire(transport, "synthetic-form-key", "application/x-www-form-urlencoded");
                Assert.Equal(1, transport.OriginalClientAcquisitions);
                var form = HttpUtility.ParseQueryString(transport.Body, Encoding.UTF8);
                Assert.Equal(3, form.Count);
                Assert.True(form["strEmail"] == Email && form["strPassword"] == Password,
                    "Expected both form credentials.");
                Assert.Equal("json", form["format"]);
            }
        }

        [Fact]
        public void CompletesWithANonPumpingCallerContext()
        {
            using (var transport = new AuthenticationTransport("{\"status\":false}"))
            {
                var task = Task.Run(() =>
                {
                    var previousContext = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var result = transport.Manager.AuthenticateLegacyMemberJson(Email, Password, out var error);
                        return Tuple.Create(result, error);
                    }
                    finally
                    {
                        SynchronizationContext.SetSynchronizationContext(previousContext);
                    }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.False((bool)task.Result.Item1["status"]);
                Assert.True(string.IsNullOrEmpty(task.Result.Item2), "Expected HTTP success.");
                AssertJsonRequest(transport, Email, Password);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task RegistrationSendsTheProvidedPlanAndJsonAndPreservesTheCompleteResult(bool status)
        {
            const string plan = " synthetic +/?%26&#雪 ";
            var account = RegistrationFields();
            account["strIndustry"] = " synthetic industry ";
            account["strFirstName"] = "";
            account["strLastName"] = JValue.CreateNull();
            account["strEmail"] = Email;
            account["device_type"] = "synthetic platform";
            account["strPassword_1"] = Password;
            account["extras"] = new JArray(JValue.CreateNull(), false, 9007199254740993L);
            var snapshot = (JObject)account.DeepClone();
            var fixture = "{\"status\":" + (status ? "true" : "false") + ",\"session_id\":\"000781\"," +
                "\"session_guid\":\"" + SessionFixture + "\",\"api_key\":\"" + ReturnedKey +
                "\",\"member_id\":9007199254740993,\"extra\":{\"date\":\"2030-01-01T12:00:00Z\"," +
                "\"nullable\":null,\"ratio\":0.1234567890123456789012345678}}";

            using (var transport = new AuthenticationTransport(fixture))
            {
                var result = transport.Manager.RegisterLegacyMemberJson(plan, account, out var error);
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                Assert.NotNull(result);
                Assert.Equal(status, (bool)result["status"]);
                Assert.Equal(JTokenType.String, result["session_id"].Type);
                Assert.Equal("000781", (string)result["session_id"]);
                Assert.True((string)result["session_guid"] == SessionFixture, "Expected the confidential session field.");
                Assert.True((string)result["api_key"] == ReturnedKey, "Expected the confidential key field.");
                Assert.Equal(9007199254740993L, (long)result["member_id"]);
                Assert.Equal(JTokenType.String, result["extra"]["date"].Type);
                Assert.Equal(JTokenType.Null, result["extra"]["nullable"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["extra"]["ratio"]);
                AssertRegistrationRequest(transport, plan);
                Assert.True(JToken.DeepEquals(snapshot, JObject.Parse(transport.Body)), "JSON body changed.");
                Assert.True(JToken.DeepEquals(snapshot, account), "Caller-owned JSON changed.");
                Assert.False(transport.ResponseStream.CanRead);
                await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.RequestContent.ReadAsByteArrayAsync());
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RegistrationRequiresAnExplicitPlan(string plan)
        {
            using (var transport = new AuthenticationTransport(null))
            {
                Assert.Null(transport.Manager.RegisterLegacyMemberJson(plan, RegistrationFields(), out var error));
                Assert.True(error == "A legacy member registration plan is required.", "Expected a fixed plan error.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{\"chkTerms\":false,\"format\":\"json\"}")]
        [InlineData("{\"strPassword_2\":\"\",\"format\":\"json\"}")]
        public void RegistrationRequiresExplicitTermsAndConfirmationFields(string json)
        {
            using (var transport = new AuthenticationTransport(null))
            {
                var account = json == null ? null : JObject.Parse(json);
                Assert.Null(transport.Manager.RegisterLegacyMemberJson("synthetic-plan", account, out var error));
                Assert.True(error == "Legacy member registration requires explicit chkTerms and strPassword_2 fields.",
                    "Expected a fixed account shape error.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData("absent")]
        [InlineData("null")]
        [InlineData("123")]
        [InlineData("\"xml\"")]
        [InlineData("\"JSON\"")]
        public void RegistrationRequiresJsonFormatWithoutAddingIt(string format)
        {
            using (var transport = new AuthenticationTransport(null))
            {
                var account = RegistrationFields();
                if (format == "absent") account.Remove("format");
                else account["format"] = JToken.Parse(format);
                Assert.Null(transport.Manager.RegisterLegacyMemberJson("synthetic-plan", account, out var error));
                Assert.True(error == "Legacy member registration requires the JSON format string.",
                    "Expected a fixed format error.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RegistrationRequiresAConfiguredApiKey(string key)
        {
            using (var transport = new AuthenticationTransport(null, key: key))
            {
                Assert.Null(transport.Manager.RegisterLegacyMemberJson("synthetic-plan", RegistrationFields(), out var error));
                Assert.True(error == "A Route4Me API key is required.", "Expected a fixed key error.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RegistrationDoesNotRewriteTermsOrConfirmationOrAddFields(bool nullValues)
        {
            const string plan = "synthetic-plan";
            var account = RegistrationFields();
            account["chkTerms"] = nullValues ? JValue.CreateNull() : new JValue("0");
            account["strPassword_2"] = nullValues ? JValue.CreateNull() : new JValue("");
            using (var transport = new AuthenticationTransport("{}"))
            {
                Assert.NotNull(transport.Manager.RegisterLegacyMemberJson(plan, account, out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                AssertRegistrationRequest(transport, plan);
                var sent = JObject.Parse(transport.Body);
                Assert.Equal(3, sent.Count);
                Assert.True(JToken.DeepEquals(account, sent), "Explicit terms or confirmation changed.");
            }
        }

        [Theory]
        [InlineData("", 200)]
        [InlineData("null", 201)]
        [InlineData(null, 204)]
        public void RegistrationDoesNotInferSuccessFromAnEmptyResponse(string fixture, int status)
        {
            const string plan = "synthetic-plan";
            using (var transport = new AuthenticationTransport(fixture, status))
            {
                Assert.Null(transport.Manager.RegisterLegacyMemberJson(plan, RegistrationFields(), out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected an empty HTTP success.");
                AssertRegistrationRequest(transport, plan);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("false")]
        [InlineData("{\"unreadable\":]")]
        public void RegistrationReturnsFixedParsingErrors(string fixture)
        {
            const string plan = "synthetic-plan";
            using (var transport = new AuthenticationTransport(fixture))
            {
                Assert.Null(transport.Manager.RegisterLegacyMemberJson(plan, RegistrationFields(), out var error));
                Assert.True(error == "Legacy member registration response was not a JSON object.",
                    "Expected a fixed parsing error.");
                AssertRegistrationRequest(transport, plan);
            }
        }

        [Theory]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(308)]
        [InlineData(400)]
        [InlineData(500)]
        public void RegistrationReturnsFixedHttpErrorsWithoutReplaying(int status)
        {
            const string plan = "synthetic-plan";
            var fixture = "{\"detail\":\"" + ReturnedKey + "\"}";
            using (var transport = new AuthenticationTransport(fixture, status))
            {
                var result = transport.Manager.RegisterLegacyMemberJson(plan, RegistrationFields(), out var error);
                Assert.True(result == null, "Expected no response on an HTTP failure.");
                Assert.True(error == "Legacy member registration request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", "Expected a fixed HTTP error.");
                AssertRegistrationRequest(transport, plan);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("read", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void RegistrationReturnsFixedTransportErrorsWithoutFallingBack(string failure, string suffix)
        {
            const string plan = "synthetic-plan";
            using (var transport = new AuthenticationTransport("", failure: failure))
            {
                Assert.Null(transport.Manager.RegisterLegacyMemberJson(plan, RegistrationFields(), out var error));
                Assert.True(error == "Legacy member registration request " + suffix, "Expected a fixed request error.");
                AssertRegistrationRequest(transport, plan);
                if (failure == "read") Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void RegistrationExistingFormStillUsesFormEncodingAndTypedResults()
        {
            const string plan = "synthetic-plan";
            const string key = "synthetic-form-key";
            using (var transport = new AuthenticationTransport("{\"status\":false,\"member_id\":42}", key: key))
            {
                var result = transport.Manager.UserRegistration(new MemberParameters
                {
                    Plan = plan,
                    StrIndustry = "synthetic industry",
                    StrFirstName = "synthetic first",
                    StrLastName = "",
                    StrEmail = Email,
                    Format = "json",
                    ChkTerms = 0,
                    DeviceType = "synthetic device",
                    StrPassword_1 = Password,
                    StrPassword_2 = ""
                }, out var error);

                Assert.True(string.IsNullOrEmpty(error), "Expected a legacy form response.");
                Assert.NotNull(result);
                Assert.Equal(false, result.Status);
                Assert.Equal(42, result.MemberId);
                AssertWire(transport, key, "application/x-www-form-urlencoded", "/actions/register_action.php", plan);
                Assert.Equal(1, transport.OriginalClientAcquisitions);
                var form = HttpUtility.ParseQueryString(transport.Body, Encoding.UTF8);
                Assert.Equal(9, form.Count);
                Assert.True(form["strEmail"] == Email && form["strPassword_1"] == Password,
                    "Expected both form credentials.");
                Assert.Equal("", form["strPassword_2"]);
                Assert.Equal("0", form["chkTerms"]);
                Assert.Equal("json", form["format"]);
            }
        }

        private static JObject RegistrationFields()
        {
            return new JObject { ["chkTerms"] = false, ["strPassword_2"] = "synthetic confirmation", ["format"] = "json" };
        }

        private static void AssertRegistrationRequest(AuthenticationTransport transport, string plan)
        {
            AssertWire(transport, ApiKey, "application/json", "/actions/register_action.php", plan);
            Assert.Equal(0, transport.OriginalClientAcquisitions);
        }

        private static void AssertJsonRequest(AuthenticationTransport transport, string email, string password, string key = ApiKey)
        {
            AssertWire(transport, key, "application/json");
            Assert.Equal(0, transport.OriginalClientAcquisitions);
            var body = JObject.Parse(transport.Body);
            Assert.Equal(3, body.Count);
            Assert.True(body["strEmail"]?.Type == JTokenType.String && (string)body["strEmail"] == email,
                "Expected the exact email string.");
            Assert.True(body["strPassword"]?.Type == JTokenType.String && (string)body["strPassword"] == password,
                "Expected the exact password string.");
            Assert.Equal("json", (string)body["format"]);
        }

        private static void AssertWire(AuthenticationTransport transport, string key, string contentType,
            string path = "/actions/authenticate.php", string plan = null)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https://api.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.True(string.IsNullOrEmpty(transport.Uri.Fragment), "Expected no URI fragment.");
            Assert.Equal(contentType, transport.ContentType);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.True(transport.HasCancellationToken);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Equal(plan == null ? 1 : 2, query.Count);
            var keys = query.GetValues("api_key");
            Assert.True(keys?.Length == 1 && keys[0] == key, "Expected one encoded manager API key.");
            if (plan != null) Assert.Equal(plan, Assert.Single(query.GetValues("plan")));
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class FailingResponseStream : MemoryStream
        {
            public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            {
                return Task.FromException(new IOException(ReturnedKey));
            }
        }

        private sealed class AuthenticationTransport : HttpMessageHandler
        {
            private readonly string fixture;
            private readonly int status;
            private readonly string failure;
            private bool disposed;

            internal AuthenticationTransport(string fixture, int status = 200, string key = ApiKey, string failure = null)
            {
                this.fixture = fixture;
                this.status = status;
                this.failure = failure;
                Client = HttpClientHolderManager.CreateHttpClient("https://api.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Manager = new Route4MeManager(authority =>
                {
                    OriginalClientAcquisitions++;
                    Assert.Equal("https://api.route4me.com", authority);
                    return new HttpClientHolder(Client, "offline-legacy-authentication.invalid");
                }, Client, key);
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Calls { get; private set; }
            internal int OriginalClientAcquisitions { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string ContentType { get; private set; }
            internal string Accept { get; private set; }
            internal string Body { get; private set; }
            internal HttpContent RequestContent { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasCancellationToken { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                RequestContent = request.Content;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Accept = request.Headers.Accept.ToString();
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasCancellationToken = cancellationToken.CanBeCanceled;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                await Task.Yield();

                if (failure == "network") throw new HttpRequestException(ReturnedKey);
                if (failure == "timeout") throw new OperationCanceledException(ReturnedKey);
                var response = new HttpResponseMessage((HttpStatusCode)status) { RequestMessage = request };
                if (status >= 300 && status < 400) response.Headers.Location = new Uri("https://example.invalid/");
                if (fixture != null)
                {
                    ResponseStream = failure == "read" ? new FailingResponseStream() :
                        new MemoryStream(Encoding.UTF8.GetBytes(fixture));
                    response.Content = new StreamContent(ResponseStream);
                }
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !disposed)
                {
                    disposed = true;
                    Client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
