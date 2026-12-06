using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaAccountResourceReadTests
    {
        private const string FixtureKey = "synthetic OA +/?&#雪";
        private const string ResourceId = "0007 /?#%雪";
        private const string ConnectionId = "0002 /?#%北";
        private const string EscapedResourceId = "0007%20%2F%3F%23%25%E9%9B%AA";
        private const string EscapedConnectionId = "0002%20%2F%3F%23%25%E5%8C%97";
        private const string UserPath = "/api/v1/user/";

        [Theory]
        [InlineData("affiliate", "affiliates/")]
        [InlineData("participant", "participants/")]
        [InlineData("connection", "participants/")]
        [InlineData("vendor", "vendors/")]
        [InlineData("admin", "admins/")]
        public void ReadsExactDetailsAndPreservesTheCompleteObject(string operation, string resourcePath)
        {
            const string body = "{\"data\":{\"user_id\":9007199254740993,\"flag\":false," +
                "\"when\":\"2030-01-02T03:04:05Z\",\"ratio\":0.1234567890123456789012345678," +
                "\"future\":{\"notes\":[null,0,{},[],\"北\"]}},\"metadata\":{\"revision\":1}}";
            using (var transport = new AccountTransport(body))
            {
                var response = Read(transport.Manager, operation, ResourceId, ConnectionId, out var error);

                Assert.Empty(error);
                Assert.Equal(9007199254740993L, response["data"]["user_id"].Value<long>());
                Assert.False(response["data"]["flag"].Value<bool>());
                Assert.Equal(JTokenType.String, response["data"]["when"].Type);
                Assert.Equal(0.1234567890123456789012345678m, response["data"]["ratio"].Value<decimal>());
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,0,{},[],\"北\"]"), response["data"]["future"]["notes"]));
                Assert.Equal(1, response["metadata"]["revision"].Value<int>());
                var expectedPath = UserPath + resourcePath + EscapedResourceId;
                if (operation == "connection") expectedPath += "/telematics-connection/" + EscapedConnectionId;
                AssertRequest(transport, expectedPath);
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
            using (var transport = new AccountTransport("{}"))
            {
                foreach (var operation in new[] { "affiliate", "participant", "connection", "vendor", "admin" })
                {
                    Assert.Null(Read(transport.Manager, operation, badId, ConnectionId, out var error));
                    Assert.Contains("ID other than a dot segment is required.", error);
                }

                Assert.Null(transport.Manager.GetOaParticipantTelematicsConnection(ResourceId, badId,
                    out var connectionError));
                Assert.Equal("An OA participant telematics connection ID other than a dot segment is required.",
                    connectionError);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAnApiKeyBeforeTransport(string key)
        {
            using (var transport = new AccountTransport("{}", key: key))
            {
                foreach (var operation in new[] { "affiliate", "participant", "connection", "vendor", "admin" })
                {
                    Assert.Null(Read(transport.Manager, operation, ResourceId, ConnectionId, out var error));
                    Assert.Equal("A Route4Me API key is required.", error);
                }

                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("affiliate", "OA affiliate", 302)]
        [InlineData("participant", "OA participant", 307)]
        [InlineData("connection", "OA participant telematics connection", 401)]
        [InlineData("vendor", "OA vendor", 403)]
        [InlineData("admin", "OA administrator", 404)]
        [InlineData("connection", "OA participant telematics connection", 500)]
        public void ReturnsFixedHttpErrorsWithoutFollowingRedirects(string operation, string label, int status)
        {
            using (var transport = new AccountTransport("fixture private details", status))
            {
                Assert.Null(Read(transport.Manager, operation, ResourceId, ConnectionId, out var error));

                Assert.Equal(label + " request failed (HTTP " + status.ToString(CultureInfo.InvariantCulture) + ").",
                    error);
                Assert.Equal(1, transport.Sends);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("true")]
        [InlineData("{\"fixture private details\":")]
        public void ReturnsFixedErrorsForMalformedOrNonObjectBodies(string body)
        {
            using (var transport = new AccountTransport(body))
            {
                Assert.Null(transport.Manager.GetOaParticipantTelematicsConnection(ResourceId, ConnectionId, out var error));

                Assert.Equal("OA participant telematics connection response was not a JSON object.", error);
                Assert.Equal(1, transport.Sends);
            }
        }

        [Theory]
        [InlineData("", 200)]
        [InlineData("null", 200)]
        [InlineData(null, 204)]
        public void PreservesEmptyAndJsonNullSuccess(string body, int status)
        {
            using (var transport = new AccountTransport(body, status))
            {
                Assert.Null(transport.Manager.GetOaVendor(ResourceId, out var error));

                Assert.Empty(error);
                AssertRequest(transport, UserPath + "vendors/" + EscapedResourceId);
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ReturnsFixedTransportErrorsWithoutDetailsOrAnotherRequest(string failure, string errorSuffix)
        {
            using (var transport = new AccountTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.GetOaParticipant(ResourceId, out var error));

                Assert.Equal("OA participant request " + errorSuffix, error);
                AssertRequest(transport, UserPath + "participants/" + EscapedResourceId);
            }
        }

        private static JObject Read(Route4MeManager manager, string operation, string resourceId, string connectionId,
            out string error)
        {
            switch (operation)
            {
                case "affiliate": return manager.GetOaAffiliate(resourceId, out error);
                case "participant": return manager.GetOaParticipant(resourceId, out error);
                case "connection": return manager.GetOaParticipantTelematicsConnection(resourceId, connectionId, out error);
                case "vendor": return manager.GetOaVendor(resourceId, out error);
                case "admin": return manager.GetOaAdmin(resourceId, out error);
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static void AssertRequest(AccountTransport transport, string expectedPath)
        {
            Assert.Equal(1, transport.Sends);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(expectedPath, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Single(query.AllKeys);
            Assert.Equal(FixtureKey, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class AccountTransport : HttpMessageHandler
        {
            private readonly HttpClient _client;
            private readonly string _body;
            private readonly int _status;
            private readonly string _failure;

            internal AccountTransport(string body, int status = 200, string key = FixtureKey, string failure = null)
            {
                _body = body;
                _status = status;
                _failure = failure;
                _client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: _client);
            }

            internal Route4MeManager Manager { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasBody { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                if (_failure == "network") throw new HttpRequestException("fixture private details");
                if (_failure == "timeout")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));

                var response = new HttpResponseMessage((HttpStatusCode)_status);
                if (_body != null) response.Content = new StringContent(_body);
                if (_status == 302 || _status == 307) response.Headers.Location = new Uri("https://example.invalid/");
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) _client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
