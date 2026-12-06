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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaAccountCreationTests
    {
        private const string Key = "fixture-query-only +/?&%26雪";
        private const string ParticipantId = "0007 /?#%雪";
        private const string EncodedParticipantId = "0007%20%2F%3F%23%25%E9%9B%AA";
        private const string ResponseBody = "{\"data\":{\"user_id\":9007199254740993,\"is_active\":false," +
            "\"when\":\"2030-01-02T03:04:05Z\",\"ratio\":0.1234567890123456789012345678," +
            "\"future\":[null,0,{},[],\"北\"]},\"metadata\":{\"revision\":0},\"status\":false}";

        [Theory]
        [InlineData("admin")]
        [InlineData("participant")]
        [InlineData("connection")]
        [InlineData("vendor")]
        public async Task SendsExactJsonPostWithoutChangingCallerOwnershipAndPreservesTheReceipt(string operation)
        {
            var payload = CreatePayload(operation);
            var parent = new JObject { ["owned"] = payload };
            var originalParent = payload.Parent;
            var originalFuture = payload["future"];
            var snapshot = parent.ToString(Formatting.None);
            using (var transport = new CreationTransport(ResponseBody))
            {
                var response = Invoke(transport.Manager, operation, payload, out var error);
                Assert.Empty(error);
                Assert.Equal(9007199254740993L, response["data"]["user_id"].Value<long>());
                Assert.False(response["data"]["is_active"].Value<bool>());
                Assert.False(response["status"].Value<bool>());
                Assert.Equal(JTokenType.String, response["data"]["when"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", response["data"]["when"].Value<string>());
                Assert.Equal(0.1234567890123456789012345678m, response["data"]["ratio"].Value<decimal>());
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,0,{},[],\"北\"]"), response["data"]["future"]));
                Assert.Equal(0, response["metadata"]["revision"].Value<int>());
                Assert.Same(originalParent, payload.Parent);
                Assert.Same(originalFuture, payload["future"]);
                Assert.Equal(snapshot, parent.ToString(Formatting.None));
                Assert.Equal(payload.ToString(Formatting.None), transport.Body);
                AssertRequest(transport, operation, Key);
                Assert.True(transport.ResponseContent.Disposed);
                Assert.True(transport.CanCancel);
                Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
                await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.RequestContent.ReadAsStringAsync());
            }
        }

        [Theory]
        [InlineData("admin")]
        [InlineData("participant")]
        [InlineData("connection")]
        [InlineData("vendor")]
        public void EmptyObjectsRemainExplicitForServerValidation(string operation)
        {
            using (var transport = new CreationTransport("{\"data\":null}"))
            {
                var response = Invoke(transport.Manager, operation, new JObject(), out var error);
                Assert.Empty(error);
                Assert.Equal(JTokenType.Null, response["data"].Type);
                Assert.Equal("{}", transport.Body);
                AssertRequest(transport, operation, Key);
            }
        }

        [Theory]
        [InlineData("admin")]
        [InlineData("participant")]
        [InlineData("connection")]
        [InlineData("vendor")]
        public void NullPayloadsFailBeforeTransport(string operation)
        {
            using (var transport = new CreationTransport("{}"))
            {
                Assert.Null(Invoke(transport.Manager, operation, null, out var error));
                Assert.Equal("An OA creation payload is required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void ConnectionCreationRequiresAnExplicitNonDotTarget(string participantId)
        {
            using (var transport = new CreationTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateOaParticipantTelematicsConnection(participantId,
                    new JObject(), out var error));
                Assert.Equal("An OA participant ID other than a dot segment is required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void MissingManagerKeyFailsBeforeTransport(string key)
        {
            using (var transport = new CreationTransport("{}", key: key))
            {
                foreach (var operation in new[] { "admin", "participant", "connection", "vendor" })
                {
                    Assert.Null(Invoke(transport.Manager, operation, new JObject(), out var error));
                    Assert.Equal("A Route4Me API key is required.", error);
                }
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("fixture%26other%3Dvalue")]
        [InlineData("fixture&other=value+/?#雪")]
        public void ManagerKeyIsOneEncodedQueryValueAndNeverChangesTheBody(string key)
        {
            foreach (var operation in new[] { "admin", "participant", "connection", "vendor" })
            {
                using (var transport = new CreationTransport("{}", key: key))
                {
                    var body = new JObject { ["api_key"] = "fixture-body-only", ["flag"] = false };
                    Assert.NotNull(Invoke(transport.Manager, operation, body, out var error));
                    Assert.Empty(error);
                    Assert.Equal("{\"api_key\":\"fixture-body-only\",\"flag\":false}", transport.Body);
                    AssertRequest(transport, operation, key);
                }
            }
        }

        [Theory]
        [InlineData("admin", "redirect", 302, "request failed (HTTP 302).")]
        [InlineData("connection", "redirect", 307, "request failed (HTTP 307).")]
        [InlineData("vendor", "http", 403, "request failed (HTTP 403).")]
        [InlineData("participant", "http", 500, "request failed (HTTP 500).")]
        [InlineData("admin", "network", 200, "request failed.")]
        [InlineData("connection", "timeout", 200, "request was canceled or timed out.")]
        [InlineData("vendor", "invalid", 200, "response was not a JSON object.")]
        [InlineData("participant", "array", 200, "response was not a JSON object.")]
        public async Task ErrorsAreFixedAndTheRequestIsSentOnlyOnce(
            string operation, string failure, int status, string suffix)
        {
            var responseBody = failure == "invalid" ? "{\"invalid\":]}" :
                failure == "array" ? "[]" : "fixture-private-response-only";
            using (var transport = new CreationTransport(responseBody, status, failure: failure))
            {
                Assert.Null(Invoke(transport.Manager, operation, CreatePayload(operation), out var error));
                Assert.Equal(Label(operation) + " " + suffix, error);
                AssertRequest(transport, operation, Key);
                if (transport.ResponseContent != null) Assert.True(transport.ResponseContent.Disposed);
                await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.RequestContent.ReadAsStringAsync());
            }
        }

        [Theory]
        [InlineData("admin", "", 200)]
        [InlineData("participant", "null", 200)]
        [InlineData("connection", null, 204)]
        [InlineData("vendor", "null", 201)]
        public void EmptySuccessfulBodiesStayNullWithoutSyntheticSuccess(string operation, string body, int status)
        {
            using (var transport = new CreationTransport(body, status))
            {
                Assert.Null(Invoke(transport.Manager, operation, new JObject(), out var error));
                Assert.Empty(error);
                AssertRequest(transport, operation, Key);
            }
        }

        [Fact]
        public void ActualAsyncTransportCompletesWithoutPumpingTheCallingContext()
        {
            using (var transport = new CreationTransport(ResponseBody, asynchronous: true))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var result = Invoke(transport.Manager, "connection", CreatePayload("connection"), out var error);
                        return Tuple.Create(result, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(previous); }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.NotNull(task.Result.Item1);
                Assert.Empty(task.Result.Item2);
                Assert.True(transport.ResponseContent.Disposed);
                AssertRequest(transport, "connection", Key);
            }
        }

        [Theory]
        [InlineData("read")]
        [InlineData("active")]
        [InlineData("register")]
        public void ExistingReadActiveStateAndRegistrationOperationsKeepTheirDistinctWire(string operation)
        {
            using (var transport = new CreationTransport("{\"data\":{}}"))
            {
                JObject result;
                string error;
                if (operation == "read") result = transport.Manager.GetOaAdmin(ParticipantId, out error);
                else if (operation == "active")
                    result = transport.Manager.SetOaParticipantActive(ParticipantId, false, out error);
                else result = transport.Manager.RegisterOaParticipant(new JObject { ["first_name"] = "Fixture" }, out error);
                Assert.Empty(error);
                Assert.NotNull(result);
                Assert.Equal(1, transport.Sends);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Single(query.AllKeys);
                Assert.Equal(Key, query["api_key"]);
                if (operation == "read")
                {
                    Assert.Equal(HttpMethod.Get, transport.Method);
                    Assert.Equal("/api/v1/user/admins/" + EncodedParticipantId, transport.Uri.AbsolutePath);
                    Assert.Null(transport.Body);
                }
                else if (operation == "active")
                {
                    Assert.Equal("PATCH", transport.Method.Method);
                    Assert.Equal("/api/v1/user/participants/" + EncodedParticipantId, transport.Uri.AbsolutePath);
                    Assert.Equal("{\"is_active\":false}", transport.Body);
                }
                else
                {
                    Assert.Equal(HttpMethod.Post, transport.Method);
                    Assert.Equal("/api/v1/user/participants/register", transport.Uri.AbsolutePath);
                    Assert.Equal("{\"first_name\":\"Fixture\"}", transport.Body);
                }
            }
        }

        private static JObject CreatePayload(string operation)
        {
            var body = new JObject
            {
                ["company_name"] = "  Fixture 北  ",
                ["first_name"] = "",
                ["last_name"] = JValue.CreateNull(),
                ["future"] = new JObject
                {
                    ["flag"] = false, ["count"] = 0, ["value"] = JValue.CreateNull(),
                    ["ratio"] = 0.1234567890123456789012345678m,
                    ["when"] = "2030-01-02T03:04:05Z"
                }
            };
            if (operation == "participant")
            {
                body["affiliate_user_id"] = "fixture-affiliate";
                body["origin_r4m_member_id"] = 9007199254740993L;
            }
            if (operation == "vendor") body["vendor_id"] = 0;
            if (operation == "connection")
            {
                body.Remove("company_name");
                body.Remove("first_name");
                body.Remove("last_name");
                body["participant_user_id"] = "caller-body-id";
                body["name"] = "Fixture connection";
                body["vendor_id"] = 9007199254740993L;
                body["validate_remote_credentials"] = false;
                body["vehicle_position_refresh_rate"] = 0;
            }
            return body;
        }

        private static JObject Invoke(Route4MeManager manager, string operation, JObject body, out string error)
        {
            switch (operation)
            {
                case "admin": return manager.CreateOaAdmin(body, out error);
                case "participant": return manager.CreateOaParticipant(body, out error);
                case "connection": return manager.CreateOaParticipantTelematicsConnection(ParticipantId, body, out error);
                case "vendor": return manager.CreateOaVendor(body, out error);
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static string Label(string operation)
        {
            switch (operation)
            {
                case "admin": return "OA administrator creation";
                case "participant": return "OA participant creation";
                case "connection": return "OA participant connection creation";
                case "vendor": return "OA vendor creation";
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static void AssertRequest(CreationTransport transport, string operation, string key)
        {
            var resource = operation == "admin" ? "admins" : operation == "vendor" ? "vendors" : "participants";
            var suffix = operation == "connection" ? "/" + EncodedParticipantId + "/telematics-connection" : "";
            Assert.Equal(1, transport.Sends);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api/v1/user/" + resource + suffix, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal("application/json", transport.ContentType);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.False(transport.HasAuthToken);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Single(query.AllKeys);
            Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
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

        private sealed class CreationTransport : HttpMessageHandler
        {
            private readonly string _responseBody;
            private readonly int _status;
            private readonly string _failure;
            private readonly bool _asynchronous;
            private bool _disposed;

            internal CreationTransport(string body, int status = 200, string key = Key,
                string failure = null, bool asynchronous = false)
            {
                _responseBody = body;
                _status = status;
                _failure = failure;
                _asynchronous = asynchronous;
                Client = HttpClientHolderManager.CreateHttpClient("https://oa.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: Client);
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal string ContentType { get; private set; }
            internal string Body { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasAuthToken { get; private set; }
            internal bool CanCancel { get; private set; }
            internal HttpContent RequestContent { get; private set; }
            internal ObservedContent ResponseContent { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                ContentType = request.Content?.Headers.ContentType?.ToString();
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync();
                RequestContent = request.Content;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasAuthToken = request.Headers.Contains("x-auth-token");
                CanCancel = cancellationToken.CanBeCanceled;
                if (_asynchronous) await Task.Yield();
                if (_failure == "network") throw new HttpRequestException("fixture-private-error-only");
                if (_failure == "timeout") throw new OperationCanceledException("fixture-private-error-only");
                var response = new HttpResponseMessage((HttpStatusCode)_status);
                if (_responseBody != null) response.Content = ResponseContent = new ObservedContent(_responseBody);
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
