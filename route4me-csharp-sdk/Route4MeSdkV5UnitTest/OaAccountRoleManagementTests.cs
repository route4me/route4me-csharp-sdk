using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaAccountRoleManagementTests
    {
        private const string FixtureKey = "synthetic OA +/?&#雪";
        private const string ResourceId = "0007 /?#%雪";
        private const string ConnectionId = "0002 /?#%北";
        private const string EscapedResourceId = "0007%20%2F%3F%23%25%E9%9B%AA";
        private const string EscapedConnectionId = "0002%20%2F%3F%23%25%E5%8C%97";
        private const string UserPath = "/api/v1/user/";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void VendorPatchSendsOnlyTheExplicitBoolean(bool isActive)
        {
            var payload = "{\"data\":{\"is_active\":" + (isActive ? "true" : "false") + ",\"future\":1}}";
            using (var transport = new RoleTransport(payload))
            {
                var response = transport.Manager.SetOaVendorActive(ResourceId, isActive, out var error);

                Assert.Empty(error);
                Assert.Equal(isActive, response["data"]["is_active"].Value<bool>());
                Assert.Equal(1, response["data"]["future"].Value<int>());
                AssertWire(transport, "vendor", isActive ? "{\"is_active\":true}" : "{\"is_active\":false}");
            }
        }

        [Theory]
        [InlineData("admin")]
        [InlineData("register")]
        public void PassesCallerJsonUnchangedAndPreservesCompleteResponse(string operation)
        {
            const string responseBody = "{\"data\":{\"user_id\":9007199254740993,\"flag\":false," +
                "\"when\":\"2030-01-02T03:04:05Z\",\"ratio\":0.1234567890123456789012345678," +
                "\"future\":[null,0,{},[],\"北\"]},\"metadata\":{\"revision\":1}}";
            var body = new JObject
            {
                ["first_name"] = "  Synthetic 北 ",
                ["company_name"] = "Fixture company",
                ["future"] = new JArray(0, false, JValue.CreateNull())
            };
            if (operation == "register") body["origin_r4m_member_id"] = 9007199254740993L;
            else body["is_active"] = false;
            var copy = body.DeepClone();
            using (var transport = new RoleTransport(responseBody))
            {
                var response = Invoke(transport.Manager, operation, out var error, body);

                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(copy, body));
                Assert.Null(body.Parent);
                Assert.Equal(9007199254740993L, response["data"]["user_id"].Value<long>());
                Assert.False(response["data"]["flag"].Value<bool>());
                Assert.Equal(JTokenType.String, response["data"]["when"].Type);
                Assert.Equal(0.1234567890123456789012345678m, response["data"]["ratio"].Value<decimal>());
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,0,{},[],\"北\"]"), response["data"]["future"]));
                Assert.Equal(1, response["metadata"]["revision"].Value<int>());
                AssertWire(transport, operation, copy.ToString(Formatting.None));
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{\"flag\":false}")]
        public void DeletesOneConnectionWithoutABodyAndKeepsNullableResponseData(string data)
        {
            using (var transport = new RoleTransport("{\"data\":" + data + ",\"metadata\":{\"revision\":2}}"))
            {
                var response = transport.Manager.DeleteOaParticipantTelematicsConnection(ResourceId, ConnectionId,
                    out var error);

                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(JToken.Parse(data), response["data"]));
                Assert.Equal(2, response["metadata"]["revision"].Value<int>());
                AssertWire(transport, "delete");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentIdsBeforeTransport(string badId)
        {
            using (var transport = new RoleTransport("{}"))
            {
                Assert.Null(transport.Manager.SetOaVendorActive(badId, true, out var vendorError));
                Assert.Null(transport.Manager.UpdateOaAdmin(badId, new JObject(), out var adminError));
                Assert.Null(transport.Manager.DeleteOaParticipantTelematicsConnection(badId, ConnectionId,
                    out var participantError));
                Assert.Null(transport.Manager.DeleteOaParticipantTelematicsConnection(ResourceId, badId,
                    out var connectionError));
                foreach (var error in new[] { vendorError, adminError, participantError, connectionError })
                    Assert.Contains("ID other than a dot segment is required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Fact]
        public void RejectsMissingJsonBeforeSendingAnAdminUpdateOrRegistration()
        {
            using (var transport = new RoleTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateOaAdmin(ResourceId, null, out var updateError));
                Assert.Null(transport.Manager.RegisterOaParticipant(null, out var registerError));
                Assert.Equal("An OA administrator update payload is required.", updateError);
                Assert.Equal("An OA participant registration payload is required.", registerError);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAnApiKeyBeforeSendingAnyChange(string key)
        {
            using (var transport = new RoleTransport("{}", key: key))
            {
                foreach (var operation in new[] { "vendor", "admin", "delete", "register" })
                {
                    Assert.Null(Invoke(transport.Manager, operation, out var error));
                    Assert.Equal("A Route4Me API key is required.", error);
                }

                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("vendor", "OA vendor activation", 302)]
        [InlineData("register", "OA participant registration", 307)]
        [InlineData("admin", "OA administrator update", 401)]
        [InlineData("delete", "OA telematics connection deletion", 403)]
        [InlineData("register", "OA participant registration", 422)]
        [InlineData("delete", "OA telematics connection deletion", 500)]
        public void ReportsFixedHttpErrorsWithoutRedirectOrRepeat(string operation, string label, int status)
        {
            using (var transport = new RoleTransport("synthetic private response", status))
            {
                Assert.Null(Invoke(transport.Manager, operation, out var error));

                Assert.Equal(label + " request failed (HTTP " + status.ToString(CultureInfo.InvariantCulture) + ").",
                    error);
                AssertWire(transport, operation, DefaultBody(operation));
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"synthetic private response\":")]
        public void ReportsFixedParsingErrorsForAnUnexpectedReceipt(string body)
        {
            using (var transport = new RoleTransport(body))
            {
                Assert.Null(transport.Manager.RegisterOaParticipant(new JObject(), out var error));

                Assert.Equal("OA participant registration response was not a JSON object.", error);
                AssertWire(transport, "register", "{}");
            }
        }

        [Theory]
        [InlineData("register", "", 200)]
        [InlineData("admin", "null", 200)]
        [InlineData("delete", null, 204)]
        public void PreservesEmptyAndJsonNullSuccess(string operation, string body, int status)
        {
            using (var transport = new RoleTransport(body, status))
            {
                Assert.Null(Invoke(transport.Manager, operation, out var error));

                Assert.Empty(error);
                AssertWire(transport, operation, DefaultBody(operation));
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ReportsFixedTransportErrorsForRegistrationWithoutRepeating(string failure, string suffix)
        {
            using (var transport = new RoleTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.RegisterOaParticipant(new JObject(), out var error));

                Assert.Equal("OA participant registration request " + suffix, error);
                AssertWire(transport, "register", "{}");
            }
        }

        [Theory]
        [InlineData("admins", false)]
        [InlineData("admins", true)]
        [InlineData("affiliates", false)]
        [InlineData("affiliates", true)]
        [InlineData("participants", false)]
        [InlineData("participants", true)]
        public void SetsOnlyTheExplicitActiveStateAndKeepsTheEntireResponse(string resource, bool isActive)
        {
            var value = isActive ? "true" : "false";
            var body = "{\"data\":{\"is_active\":" + value + ",\"user_id\":9007199254740993," +
                "\"when\":\"2030-01-02T03:04:05Z\",\"ratio\":0.1234567890123456789012345678," +
                "\"extra\":[null,0,{},[],\"北\"]},\"metadata\":{\"revision\":2}}";
            using (var transport = new RoleTransport(body))
            {
                var response = ChangeActiveState(transport.Manager, resource, ResourceId, isActive, out var error);

                Assert.Empty(error);
                Assert.Equal(isActive, response["data"]["is_active"].Value<bool>());
                Assert.Equal(9007199254740993L, response["data"]["user_id"].Value<long>());
                Assert.Equal(JTokenType.String, response["data"]["when"].Type);
                Assert.Equal(0.1234567890123456789012345678m, response["data"]["ratio"].Value<decimal>());
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,0,{},[],\"北\"]"), response["data"]["extra"]));
                Assert.Equal(2, response["metadata"]["revision"].Value<int>());
                AssertWire(transport, resource, "{\"is_active\":" + value + "}");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void ActiveStateChangesRequireOneExplicitValidId(string id)
        {
            using (var transport = new RoleTransport("{}"))
            {
                Assert.Null(transport.Manager.SetOaAdminActive(id, true, out var adminError));
                Assert.Null(transport.Manager.SetOaAffiliateActive(id, true, out var affiliateError));
                Assert.Null(transport.Manager.SetOaParticipantActive(id, true, out var participantError));
                Assert.Equal("An OA administrator ID other than a dot segment is required.", adminError);
                Assert.Equal("An OA affiliate ID other than a dot segment is required.", affiliateError);
                Assert.Equal("An OA participant ID other than a dot segment is required.", participantError);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void ActiveStateChangesRequireAnApiKeyBeforeTransport(string key)
        {
            using (var transport = new RoleTransport("{}", key: key))
            {
                foreach (var resource in new[] { "admins", "affiliates", "participants" })
                {
                    Assert.Null(ChangeActiveState(transport.Manager, resource, ResourceId, false, out var error));
                    Assert.Equal("A Route4Me API key is required.", error);
                }

                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("admins", "OA administrator", 302)]
        [InlineData("affiliates", "OA affiliate", 307)]
        [InlineData("participants", "OA participant", 401)]
        [InlineData("admins", "OA administrator", 403)]
        [InlineData("affiliates", "OA affiliate", 422)]
        [InlineData("participants", "OA participant", 500)]
        public void ActiveStateHttpFailuresReturnFixedErrorsWithOneSend(string resource, string label, int status)
        {
            using (var transport = new RoleTransport("synthetic private response", status))
            {
                Assert.Null(ChangeActiveState(transport.Manager, resource, ResourceId, false, out var error));

                Assert.Equal(label + " activation request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                AssertWire(transport, resource, "{\"is_active\":false}");
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"synthetic private response\":")]
        public void ActiveStateParsingFailuresReturnFixedErrors(string body)
        {
            using (var transport = new RoleTransport(body))
            {
                Assert.Null(transport.Manager.SetOaParticipantActive(ResourceId, false, out var error));

                Assert.Equal("OA participant activation response was not a JSON object.", error);
                AssertWire(transport, "participants", "{\"is_active\":false}");
            }
        }

        [Theory]
        [InlineData("admins", "", 200)]
        [InlineData("affiliates", "null", 200)]
        [InlineData("participants", null, 204)]
        public void ActiveStateChangesPreserveEmptyAndJsonNullSuccess(string resource, string body, int status)
        {
            using (var transport = new RoleTransport(body, status))
            {
                Assert.Null(ChangeActiveState(transport.Manager, resource, ResourceId, false, out var error));

                Assert.Empty(error);
                AssertWire(transport, resource, "{\"is_active\":false}");
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ActiveStateTransportFailuresDoNotRevealDetailsOrRepeatThePatch(string failure, string suffix)
        {
            using (var transport = new RoleTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.SetOaAffiliateActive(ResourceId, true, out var error));

                Assert.Equal("OA affiliate activation request " + suffix, error);
                AssertWire(transport, "affiliates", "{\"is_active\":true}");
            }
        }

        private static JObject ChangeActiveState(Route4MeManager manager, string resource, string id, bool isActive,
            out string error)
        {
            switch (resource)
            {
                case "admins": return manager.SetOaAdminActive(id, isActive, out error);
                case "affiliates": return manager.SetOaAffiliateActive(id, isActive, out error);
                case "participants": return manager.SetOaParticipantActive(id, isActive, out error);
                default: throw new ArgumentOutOfRangeException(nameof(resource));
            }
        }

        private static JObject Invoke(Route4MeManager manager, string operation, out string error, JObject body = null)
        {
            switch (operation)
            {
                case "vendor": return manager.SetOaVendorActive(ResourceId, false, out error);
                case "admin": return manager.UpdateOaAdmin(ResourceId, body ?? new JObject(), out error);
                case "delete": return manager.DeleteOaParticipantTelematicsConnection(ResourceId, ConnectionId, out error);
                case "register": return manager.RegisterOaParticipant(body ?? new JObject(), out error);
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static string DefaultBody(string operation)
        {
            if (operation == "vendor") return "{\"is_active\":false}";
            if (operation == "delete") return null;
            return "{}";
        }

        private static void AssertWire(RoleTransport transport, string operation, string body = null)
        {
            Assert.Equal(1, transport.Sends);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Single(query.AllKeys);
            Assert.Equal(FixtureKey, Assert.Single(query.GetValues("api_key")));

            switch (operation)
            {
                case "vendor":
                    Assert.Equal("PATCH", transport.Method.Method);
                    Assert.Equal(UserPath + "vendors/" + EscapedResourceId, transport.Uri.AbsolutePath);
                    break;
                case "admins":
                case "affiliates":
                case "participants":
                    Assert.Equal("PATCH", transport.Method.Method);
                    Assert.Equal(UserPath + operation + "/" + EscapedResourceId, transport.Uri.AbsolutePath);
                    break;
                case "admin":
                    Assert.Equal(HttpMethod.Put, transport.Method);
                    Assert.Equal(UserPath + "admins/" + EscapedResourceId, transport.Uri.AbsolutePath);
                    break;
                case "delete":
                    Assert.Equal(HttpMethod.Delete, transport.Method);
                    Assert.Equal(UserPath + "participants/" + EscapedResourceId + "/telematics-connection/" +
                        EscapedConnectionId, transport.Uri.AbsolutePath);
                    break;
                case "register":
                    Assert.Equal(HttpMethod.Post, transport.Method);
                    Assert.Equal(UserPath + "participants/register", transport.Uri.AbsolutePath);
                    Assert.True(transport.HasCancellationToken);
                    Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }

            Assert.Equal(body, transport.Body);
            Assert.Equal(body == null ? null : "application/json", transport.MediaType);
            Assert.Equal(body != null, transport.HasContent);
        }

        private sealed class RoleTransport : HttpMessageHandler
        {
            private readonly string _body;
            private readonly int _status;
            private readonly string _failure;

            internal RoleTransport(string body, int status = 200, string key = FixtureKey, string failure = null)
            {
                _body = body;
                _status = status;
                _failure = failure;
                Client = new HttpClient(this, disposeHandler: false) { Timeout = TimeSpan.FromMinutes(30) };
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: Client);
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }
            internal bool HasContent { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasCancellationToken { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                HasContent = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasCancellationToken = cancellationToken.CanBeCanceled;
                MediaType = request.Content?.Headers.ContentType?.MediaType;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (_failure == "network") throw new HttpRequestException("synthetic private response");
                if (_failure == "timeout") throw new OperationCanceledException("synthetic private response");

                var response = new HttpResponseMessage((HttpStatusCode)_status);
                if (_body != null) response.Content = new StringContent(_body);
                if (_status == 302 || _status == 307) response.Headers.Location = new Uri("https://example.invalid/");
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
