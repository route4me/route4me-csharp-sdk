using System;
using System.Net;
using System.Net.Http;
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
    public class LegacyTelematicsConnectionMutationTests
    {
        private const string ApiToken = "fixture-only-api &?+%26雪";
        private const string ConnectionToken = "fixture-only-connection /?#&%23雪";
        private const string ManagerKey = "fixture-unused-manager-key";
        private const string Receipt = "{\"name\":\"Synthetic\",\"vendor_id\":6," +
            "\"optional\":{\"date\":\"2030-01-02T03:04:05Z\",\"count\":9007199254740993,\"flags\":[false,null]}}";

        [Theory]
        [InlineData("POST", 201)]
        [InlineData("PUT", 200)]
        [InlineData("DELETE", 200)]
        public void SendsThePublishedWireAndPreservesTheCompleteObject(string method, int status)
        {
            using (var transport = new MutationTransport(Receipt, status))
            {
                var options = new LegacyTelematicsConnectionJsonOptions(9007199254740993)
                {
                    Name = " Synthetic North ",
                    UserName = "synthetic-user-雪",
                    Password = "synthetic-vendor-value +/%",
                    ValidateRemoteCredentials = "true"
                };

                var result = Send(transport.Manager, method, options, out var error);

                Assert.Empty(error);
                Assert.Equal("Synthetic", result["name"].Value<string>());
                Assert.Equal(6, result["vendor_id"].Value<int>());
                var optional = result["optional"];
                Assert.Equal(JTokenType.String, optional["date"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", optional["date"].Value<string>());
                Assert.Equal(9007199254740993L, optional["count"].Value<long>());
                Assert.True(JToken.DeepEquals(JArray.Parse("[false,null]"), optional["flags"]));
                AssertRequest(transport, method);

                if (method == "DELETE")
                {
                    Assert.Null(transport.ContentType);
                    Assert.Null(transport.Body);
                }
                else
                {
                    Assert.Equal("application/json", transport.ContentType);
                    var body = JObject.Parse(transport.Body);
                    Assert.Equal(5, body.Count);
                    Assert.Equal(9007199254740993L, body["vendor_id"].Value<long>());
                    Assert.Equal(JTokenType.Integer, body["vendor_id"].Type);
                    Assert.Equal(options.Name, body["name"].Value<string>());
                    Assert.Equal(options.UserName, body["username"].Value<string>());
                    Assert.Equal(options.Password, body["password"].Value<string>());
                    Assert.Equal("true", body["validate_remote_credentials"].Value<string>());
                    Assert.Equal(JTokenType.String, body["validate_remote_credentials"].Type);
                }
            }
        }

        [Theory]
        [InlineData("POST")]
        [InlineData("PUT")]
        public void OmitsNullStringsAndPreservesExplicitEmptyAndFalseStrings(string method)
        {
            using (var transport = new MutationTransport("{}"))
            {
                var options = new LegacyTelematicsConnectionJsonOptions(1)
                {
                    Name = "",
                    ValidateRemoteCredentials = "false"
                };
                Assert.NotNull(Send(transport.Manager, method, options, out var error));
                Assert.Empty(error);
                AssertRequest(transport, method);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(3, body.Count);
                Assert.Equal(1, body["vendor_id"].Value<int>());
                Assert.Equal("", body["name"].Value<string>());
                Assert.Equal("false", body["validate_remote_credentials"].Value<string>());
                Assert.Equal(JTokenType.String, body["validate_remote_credentials"].Type);
                Assert.False(body.ContainsKey("username"));
                Assert.False(body.ContainsKey("password"));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAnExplicitApiTokenForAllThreeMethods(string token)
        {
            using (var transport = new MutationTransport(null))
            {
                var options = new LegacyTelematicsConnectionJsonOptions(1);
                var manager = transport.Manager;
                Assert.Null(manager.CreateLegacyTelematicsConnectionJson(token, options, out var creationError));
                Assert.Null(manager.UpdateLegacyTelematicsConnectionJson(token, ConnectionToken, options, out var updateError));
                Assert.Null(manager.DeleteLegacyTelematicsConnection(token, ConnectionToken, out var deleteError));
                Assert.Equal("A telematics API token is required.", creationError);
                Assert.Equal(creationError, updateError);
                Assert.Equal(creationError, deleteError);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAnExplicitConnectionTokenForUpdateAndDelete(string token)
        {
            using (var transport = new MutationTransport(null))
            {
                var manager = transport.Manager;
                Assert.Null(manager.UpdateLegacyTelematicsConnectionJson(ApiToken, token,
                    new LegacyTelematicsConnectionJsonOptions(1), out var updateError));
                Assert.Null(manager.DeleteLegacyTelematicsConnection(ApiToken, token, out var deleteError));
                Assert.Equal("A telematics connection token is required.", updateError);
                Assert.Equal(updateError, deleteError);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("POST")]
        [InlineData("PUT")]
        public void RequiresWriteOptionsBeforeSending(string method)
        {
            using (var transport = new MutationTransport(null))
            {
                Assert.Null(Send(transport.Manager, method, null, out var error));
                Assert.Equal("Legacy telematics connection options are required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("POST", "", 201)]
        [InlineData("PUT", "null", 200)]
        [InlineData("DELETE", null, 204)]
        public void EmptySuccessDoesNotInventAnAcknowledgment(string method, string response, int status)
        {
            using (var transport = new MutationTransport(response, status))
            {
                Assert.Null(Send(transport.Manager, method, new LegacyTelematicsConnectionJsonOptions(1), out var error));
                Assert.Empty(error);
                AssertRequest(transport, method);
            }
        }

        [Theory]
        [InlineData("POST", 302)]
        [InlineData("PUT", 307)]
        [InlineData("DELETE", 308)]
        [InlineData("POST", 401)]
        [InlineData("PUT", 422)]
        [InlineData("DELETE", 500)]
        public void FailsOnceWithOnlyTheHttpStatusOnAnErrorOrRedirect(string method, int status)
        {
            using (var transport = new MutationTransport("synthetic non-public detail", status))
            {
                Assert.Null(Send(transport.Manager, method, new LegacyTelematicsConnectionJsonOptions(1), out var error));
                Assert.Equal("Legacy telematics connection request failed (HTTP " + status + ").", error);
                AssertRequest(transport, method);
            }
        }

        [Theory]
        [InlineData("POST", "[]")]
        [InlineData("PUT", "42")]
        [InlineData("DELETE", "{\"unreadable\":]")]
        public void ReturnsFixedErrorsForMalformedOrNonObjectSuccess(string method, string response)
        {
            using (var transport = new MutationTransport(response))
            {
                Assert.Null(Send(transport.Manager, method, new LegacyTelematicsConnectionJsonOptions(1), out var error));
                Assert.Equal("Legacy telematics connection response was not a JSON object.", error);
                AssertRequest(transport, method);
            }
        }

        [Theory]
        [InlineData("POST", "timeout", "was canceled or timed out.")]
        [InlineData("PUT", "network", "failed.")]
        [InlineData("DELETE", "network", "failed.")]
        public void ReturnsFixedErrorsForTransportFailuresWithoutRetrying(string method, string failure, string suffix)
        {
            using (var transport = new MutationTransport(null, failure: failure))
            {
                Assert.Null(Send(transport.Manager, method, new LegacyTelematicsConnectionJsonOptions(1), out var error));
                Assert.Equal("Legacy telematics connection request " + suffix, error);
                AssertRequest(transport, method);
            }
        }

        [Theory]
        [InlineData("POST", "application/x-www-form-urlencoded")]
        [InlineData("PUT", "application/x-www-form-urlencoded")]
        [InlineData("DELETE", "application/json")]
        public void ExistingMethodsKeepTheirFormOrGeneratedBody(string method, string mediaType)
        {
            using (var transport = new MutationTransport("{\"name\":\"Synthetic\"}"))
            {
                var manager = new Route4MeManager(null, authority =>
                {
                    Assert.Equal("https://api.route4me.com", authority);
                    return new HttpClientHolder(transport.Client, "offline-legacy-telematics.invalid");
                });
                var options = new TelematicsConnectionParameters { VendorID = 6, Name = "Synthetic" };
                string error;
                var result = method == "POST"
                    ? manager.CreateTelematicsConnection(ApiToken, options, out error)
                    : method == "PUT"
                        ? manager.UpdateTelematicsConnection(ApiToken, ConnectionToken, options, out error)
                        : manager.DeleteTelematicsConnection(ApiToken, ConnectionToken, out error);

                Assert.Empty(error);
                Assert.NotNull(result);
                AssertRequest(transport, method);
                Assert.Equal(mediaType, transport.ContentType);
                if (method != "DELETE")
                {
                    var form = HttpUtility.ParseQueryString(transport.Body);
                    Assert.Equal("Synthetic", form["name"]);
                    Assert.Equal("6", form["vendor_id"]);
                }
                else
                {
                    Assert.NotNull(JObject.Parse(transport.Body));
                }
            }
        }

        private static JObject Send(Route4MeManager manager, string method, LegacyTelematicsConnectionJsonOptions options,
            out string error)
        {
            switch (method)
            {
                case "POST":
                    return manager.CreateLegacyTelematicsConnectionJson(ApiToken, options, out error);
                case "PUT":
                    return manager.UpdateLegacyTelematicsConnectionJson(ApiToken, ConnectionToken, options, out error);
                default:
                    return manager.DeleteLegacyTelematicsConnection(ApiToken, ConnectionToken, out error);
            }
        }

        private static void AssertRequest(MutationTransport transport, string method)
        {
            Assert.Equal(1, transport.Sends);
            Assert.Equal(method, transport.Method.Method);
            Assert.Equal("https://api.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api.v4/telematics/connections.php", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(ApiToken, Assert.Single(query.GetValues("api_token")));
            Assert.Equal(method == "POST" ? 1 : 2, query.Count);
            if (method != "POST")
                Assert.Equal(ConnectionToken, Assert.Single(query.GetValues("connection_token")));
            Assert.Null(query["api_key"]);
        }

        private sealed class MutationTransport : HttpMessageHandler
        {
            private readonly string _response;
            private readonly int _status;
            private readonly string _failure;

            internal MutationTransport(string response, int status = 200, string failure = null)
            {
                _response = response;
                _status = status;
                _failure = failure;
                Client = new HttpClient(this, disposeHandler: false)
                {
                    BaseAddress = new Uri("https://api.route4me.com"),
                    Timeout = Timeout.InfiniteTimeSpan
                };
                Manager = new Route4MeManager(Client, ManagerKey);
            }

            internal HttpClient Client { get; }
            internal Route4MeManager Manager { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string ContentType { get; private set; }
            internal string Body { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                ContentType = request.Content?.Headers.ContentType?.ToString();
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (_failure == "timeout") throw new OperationCanceledException("synthetic non-public detail");
                if (_failure == "network") throw new HttpRequestException("synthetic non-public detail");

                var response = new HttpResponseMessage((HttpStatusCode)_status);
                if (_response != null) response.Content = new StringContent(_response);
                if (_status >= 300 && _status < 400) response.Headers.Location = new Uri("https://example.invalid/");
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
