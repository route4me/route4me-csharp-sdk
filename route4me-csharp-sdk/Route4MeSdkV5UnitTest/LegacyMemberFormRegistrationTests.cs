using System;
using System.Collections.Generic;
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
    public class LegacyMemberFormRegistrationTests
    {
        private const string Plan = " synthetic +/?%26&#雪 ";
        private const string ApiKey = "synthetic query key +/?%26&#雪";
        private const string Session = "synthetic session";
        private const string ReturnedKey = "synthetic returned credential";
        private const string Password = "synthetic password +/?&\r\n雪";

        [Theory]
        [InlineData("absent")]
        [InlineData("blank")]
        [InlineData("configured")]
        public async Task SendsPlanInBothPlacesAndPreservesExplicitFormValuesAndReceipt(string keyKind)
        {
            var key = keyKind == "configured" ? ApiKey : keyKind == "blank" ? " \t" : null;
            var fields = new Dictionary<string, string>
            {
                ["format"] = "json",
                ["strEmail"] = " synthetic+m@example.invalid ",
                ["industry"] = " synthetic 雪 +/?& ",
                ["strPhone"] = "",
                ["strCompany"] = null,
                ["strCompanySize"] = "0",
                ["strPassword_1"] = Password,
                ["strPassword_2"] = "",
                ["chkTerms"] = "0",
                ["business_member_type"] = "synthetic type",
                ["organization_api_key"] = "synthetic separately supplied organization key",
                ["activation_key"] = "synthetic activation value"
            };
            var fixture = "{\"status\":false,\"session_id\":\"0007\",\"session_guid\":\"" + Session +
                "\",\"api_key\":\"" + ReturnedKey + "\",\"member_id\":9007199254740993," +
                "\"extra\":{\"date\":\"2030-01-02T03:04:05Z\",\"nullable\":null,\"ratio\":0.1234567890123456789012345678}}";

            using (var transport = new RegistrationTransport(fixture, key: key))
            {
                var receipt = transport.Manager.RegisterLegacyMemberForm(Plan, fields, out var error);
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                Assert.NotNull(receipt);
                Assert.False((bool)receipt["status"]);
                Assert.Equal(JTokenType.String, receipt["session_id"].Type);
                Assert.Equal("0007", (string)receipt["session_id"]);
                Assert.True((string)receipt["session_guid"] == Session, "Expected the confidential session field.");
                Assert.True((string)receipt["api_key"] == ReturnedKey, "Expected the confidential key field.");
                Assert.Equal(9007199254740993L, (long)receipt["member_id"]);
                Assert.Equal(JTokenType.String, receipt["extra"]["date"].Type);
                Assert.Equal(JTokenType.Null, receipt["extra"]["nullable"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)receipt["extra"]["ratio"]);

                var form = AssertRequest(transport, keyKind == "configured" ? ApiKey : null);
                Assert.Equal(fields.Count, form.Count);
                Assert.Null(form.GetValues("strCompany"));
                foreach (var field in fields)
                {
                    if (field.Value == null) continue;
                    var values = form.GetValues(field.Key);
                    Assert.True(values?.Length == 1 && values[0] == field.Value, "A caller form value changed.");
                }
                Assert.Equal(12, fields.Count);
                Assert.False(fields.ContainsKey("plan"));
                Assert.Null(fields["strCompany"]);
                Assert.False(transport.ResponseStream.CanRead);
                await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.RequestContent.ReadAsByteArrayAsync());
            }
        }

        [Fact]
        public void LeavesAllUnspecifiedOrNullFieldsOut()
        {
            var fields = new Dictionary<string, string>
            {
                ["format"] = null,
                ["chkTerms"] = null,
                ["strPassword_2"] = null
            };
            using (var transport = new RegistrationTransport("{}"))
            {
                Assert.NotNull(transport.Manager.RegisterLegacyMemberForm(Plan, fields, out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected HTTP success.");
                var form = AssertRequest(transport);
                Assert.Equal(1, form.Count);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresANonblankPlanBeforeTransport(string plan)
        {
            using (var transport = new RegistrationTransport(null))
            {
                Assert.Null(transport.Manager.RegisterLegacyMemberForm(plan, FormFields(), out var error));
                Assert.True(error == "A legacy member registration plan is required.", "Expected a fixed plan error.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Fact]
        public void RequiresACallerSuppliedFieldCollectionBeforeTransport()
        {
            using (var transport = new RegistrationTransport(null))
            {
                Assert.Null(transport.Manager.RegisterLegacyMemberForm(Plan, null, out var error));
                Assert.True(error == "Legacy member form registration requires caller-supplied fields.",
                    "Expected a fixed field collection error.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("plan")]
        [InlineData("PLAN")]
        [InlineData("api_key")]
        [InlineData("API_KEY")]
        public void RejectsEmptyOrReservedFieldNamesBeforeTransport(string field)
        {
            using (var transport = new RegistrationTransport(null))
            {
                var fields = new Dictionary<string, string> { [field] = "synthetic" };
                Assert.Null(transport.Manager.RegisterLegacyMemberForm(Plan, fields, out var error));
                Assert.True(error == "Legacy member form fields require names other than plan or api_key.",
                    "Expected a fixed field name error.");
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("false")]
        [InlineData("42")]
        [InlineData("{\"unreadable\":]")]
        public void ReportsInvalidResponsesWithoutExposingTheirContents(string fixture)
        {
            using (var transport = new RegistrationTransport(fixture))
            {
                Assert.Null(transport.Manager.RegisterLegacyMemberForm(Plan, FormFields(), out var error));
                Assert.True(error == "Legacy member form registration response was not a JSON object.",
                    "Expected a fixed parsing error.");
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("", 200)]
        [InlineData("null", 201)]
        [InlineData(null, 204)]
        public void EmptySuccessDoesNotInventARegistrationReceipt(string fixture, int status)
        {
            using (var transport = new RegistrationTransport(fixture, status))
            {
                Assert.Null(transport.Manager.RegisterLegacyMemberForm(Plan, FormFields(), out var error));
                Assert.True(string.IsNullOrEmpty(error), "Expected an empty HTTP success.");
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(308)]
        [InlineData(400)]
        [InlineData(403)]
        [InlineData(500)]
        public void ReportsOnlyAFixedStatusErrorWithoutReplay(int status)
        {
            var fixture = "{\"detail\":\"" + ReturnedKey + "\"}";
            using (var transport = new RegistrationTransport(fixture, status))
            {
                var receipt = transport.Manager.RegisterLegacyMemberForm(Plan, FormFields(), out var error);
                Assert.True(receipt == null, "Expected no receipt when the request fails.");
                Assert.True(error == "Legacy member form registration request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", "Expected a fixed HTTP status error.");
                AssertRequest(transport);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("read", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ReportsFixedTransportErrorsWithoutFallback(string failure, string suffix)
        {
            using (var transport = new RegistrationTransport("", failure: failure))
            {
                Assert.Null(transport.Manager.RegisterLegacyMemberForm(Plan, FormFields(), out var error));
                Assert.True(error == "Legacy member form registration request " + suffix, "Expected a fixed transport error.");
                AssertRequest(transport);
                if (failure == "read") Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void CompletesWithANonPumpingCallerContext()
        {
            using (var transport = new RegistrationTransport("{\"status\":false}"))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var receipt = transport.Manager.RegisterLegacyMemberForm(Plan, FormFields(), out var error);
                        return Tuple.Create(receipt, error);
                    }
                    finally
                    {
                        SynchronizationContext.SetSynchronizationContext(previous);
                    }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.False((bool)task.Result.Item1["status"]);
                Assert.True(string.IsNullOrEmpty(task.Result.Item2), "Expected HTTP success.");
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExistingUserRegistrationKeepsItsFormFieldsAndTypedResponse()
        {
            const string key = "synthetic-typed-method-key";
            using (var transport = new RegistrationTransport("{\"status\":false,\"member_id\":42}", key: key))
            {
                var typed = new MemberParameters
                {
                    Plan = Plan,
                    StrIndustry = "synthetic industry",
                    StrFirstName = "synthetic first",
                    StrLastName = "",
                    StrEmail = "member@example.invalid",
                    Format = "json",
                    ChkTerms = 0,
                    DeviceType = "synthetic device",
                    StrPassword_1 = Password,
                    StrPassword_2 = ""
                };
                var receipt = transport.Manager.UserRegistration(typed, out var error);
                Assert.True(string.IsNullOrEmpty(error), "Expected a typed response.");
                Assert.NotNull(receipt);
                Assert.Equal(false, receipt.Status);
                Assert.Equal(42, receipt.MemberId);
                var form = AssertRequest(transport, key, typedRegistration: true);
                Assert.Equal(9, form.Count);
                Assert.Equal(typed.StrIndustry, form["strIndustry"]);
                Assert.Null(form.GetValues("industry"));
                Assert.True(form["strPassword_1"] == Password, "Expected the unchanged password field.");
                Assert.Equal("", form["strPassword_2"]);
                Assert.Equal("0", form["chkTerms"]);
                Assert.Equal("json", form["format"]);
            }
        }

        private static IReadOnlyDictionary<string, string> FormFields()
        {
            return new Dictionary<string, string> { ["format"] = "json", ["chkTerms"] = "0" };
        }

        private static System.Collections.Specialized.NameValueCollection AssertRequest(RegistrationTransport transport,
            string key = ApiKey, bool typedRegistration = false)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https://api.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/actions/register_action.php", transport.Uri.AbsolutePath);
            Assert.True(string.IsNullOrEmpty(transport.Uri.Fragment), "Expected no URI fragment.");
            Assert.Equal("application/x-www-form-urlencoded", transport.ContentType);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.True(transport.HasCancellationToken);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.Equal(typedRegistration ? 1 : 0, transport.OriginalClientAcquisitions);

            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Equal(key == null ? 1 : 2, query.Count);
            Assert.Equal(Plan, Assert.Single(query.GetValues("plan")));
            var keys = query.GetValues("api_key");
            Assert.True(key == null ? keys == null : keys?.Length == 1 && keys[0] == key,
                "Expected the configured API key only when present.");

            var form = HttpUtility.ParseQueryString(transport.RequestBody, Encoding.UTF8);
            Assert.Null(form.GetValues("api_key"));
            if (typedRegistration) Assert.Null(form.GetValues("plan"));
            else Assert.Equal(Plan, Assert.Single(form.GetValues("plan")));
            return form;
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

        private sealed class RegistrationTransport : HttpMessageHandler
        {
            private readonly string fixture;
            private readonly int status;
            private readonly string failure;
            private bool disposed;

            internal RegistrationTransport(string fixture, int status = 200, string key = ApiKey, string failure = null)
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
                    return new HttpClientHolder(Client, "offline-legacy-form-registration.invalid");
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
            internal string RequestBody { get; private set; }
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
                RequestBody = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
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
