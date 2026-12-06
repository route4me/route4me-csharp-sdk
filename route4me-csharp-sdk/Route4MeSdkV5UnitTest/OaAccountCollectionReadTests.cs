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
    public class OaAccountCollectionReadTests
    {
        private const string FixtureKey = "synthetic OA +/?&#雪";
        private const string UserPath = "/api/v1/user/";

        [Theory]
        [InlineData("active-affiliates", "affiliates/active")]
        [InlineData("affiliates", "affiliates")]
        [InlineData("inactive-participants", "participants/non-active")]
        [InlineData("connections", "telematics-connections")]
        [InlineData("active-vendors", "vendors/active")]
        [InlineData("vendors", "vendors")]
        [InlineData("active-admins", "admins/active")]
        [InlineData("admins", "admins")]
        public void ReadsTheExactCollectionAndPreservesAllDataAndMetadata(string operation, string path)
        {
            const string body = "{\"data\":[{\"user_id\":9007199254740993,\"enabled\":false," +
                "\"when\":\"2030-01-02T03:04:05Z\",\"ratio\":0.1234567890123456789012345678," +
                "\"extra\":{\"values\":[null,0,{},[],\"北\"]}},{\"label\":\"second\"}]," +
                "\"metadata\":{\"total\":2},\"links\":{\"next\":\"https://example.invalid/unused\"}}";
            using (var transport = new CollectionTransport(body))
            {
                var response = Read(transport.Manager, operation, out var error);

                Assert.Empty(error);
                var rows = Assert.IsType<JArray>(response["data"]);
                Assert.Equal(2, rows.Count);
                Assert.Equal(9007199254740993L, rows[0]["user_id"].Value<long>());
                Assert.False(rows[0]["enabled"].Value<bool>());
                Assert.Equal(JTokenType.String, rows[0]["when"].Type);
                Assert.Equal(0.1234567890123456789012345678m, rows[0]["ratio"].Value<decimal>());
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,0,{},[],\"北\"]"), rows[0]["extra"]["values"]));
                Assert.Equal("second", rows[1]["label"].Value<string>());
                Assert.Equal(2, response["metadata"]["total"].Value<int>());
                Assert.Equal("https://example.invalid/unused", response["links"]["next"].Value<string>());
                AssertRequest(transport, path, offset: operation == "connections" ? "0" : null,
                    limit: operation == "connections" ? "100" : null);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("0")]
        [InlineData("500")]
        [InlineData("18446744073709551615")]
        public void UsesTheOptionalAffiliateLimitOnlyWhenSupplied(string limit)
        {
            ulong? value = limit == null ? (ulong?)null : ulong.Parse(limit, CultureInfo.InvariantCulture);
            using (var transport = new CollectionTransport("{\"data\":[]}"))
            {
                var response = transport.Manager.ListOaAffiliates(out var error, value);

                Assert.Empty(error);
                Assert.Empty(Assert.IsType<JArray>(response["data"]));
                AssertRequest(transport, "affiliates", limit: limit);
            }
        }

        [Theory]
        [InlineData("0", "100")]
        [InlineData("9007199254740993", "0")]
        [InlineData("18446744073709551615", "18446744073709551615")]
        public void SendsExplicitConnectionPaginationWithoutConversionOrFollowUp(string offset, string limit)
        {
            using (var transport = new CollectionTransport("{\"data\":[],\"metadata\":{\"total\":0}}"))
            {
                var response = transport.Manager.ListOaTelematicsConnections(ulong.Parse(offset, CultureInfo.InvariantCulture),
                    ulong.Parse(limit, CultureInfo.InvariantCulture), out var error);

                Assert.Empty(error);
                Assert.Empty(Assert.IsType<JArray>(response["data"]));
                Assert.Equal(0, response["metadata"]["total"].Value<int>());
                AssertRequest(transport, "telematics-connections", offset, limit);
            }
        }

        [Theory]
        [InlineData("active-affiliates", "OA active affiliates", 302)]
        [InlineData("connections", "OA telematics connections", 307)]
        [InlineData("inactive-participants", "OA non-active participants", 401)]
        [InlineData("vendors", "OA vendor accounts", 403)]
        [InlineData("admins", "OA administrators", 500)]
        public void ReturnsFixedHttpErrorsAndIgnoresRedirects(string operation, string label, int status)
        {
            using (var transport = new CollectionTransport("fixture private details", status))
            {
                Assert.Null(Read(transport.Manager, operation, out var error));

                Assert.Equal(label + " request failed (HTTP " + status.ToString(CultureInfo.InvariantCulture) + ").",
                    error);
                Assert.Equal(1, transport.Sends);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("false")]
        [InlineData("{\"fixture private details\":")]
        public void ReturnsFixedErrorsForMalformedOrNonObjectResponses(string body)
        {
            using (var transport = new CollectionTransport(body))
            {
                Assert.Null(transport.Manager.ListOaNonActiveParticipants(out var error));

                Assert.Equal("OA non-active participants response was not a JSON object.", error);
                AssertRequest(transport, "participants/non-active");
            }
        }

        [Theory]
        [InlineData("", 200)]
        [InlineData("null", 200)]
        [InlineData(null, 204)]
        public void PreservesEmptyAndJsonNullSuccess(string body, int status)
        {
            using (var transport = new CollectionTransport(body, status))
            {
                Assert.Null(transport.Manager.ListOaActiveAdmins(out var error));

                Assert.Empty(error);
                AssertRequest(transport, "admins/active");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAnApiKeyBeforeReadingAnyCollection(string key)
        {
            using (var transport = new CollectionTransport("{}", key: key))
            {
                foreach (var operation in new[] { "active-affiliates", "affiliates", "inactive-participants", "connections",
                    "active-vendors", "vendors", "active-admins", "admins" })
                {
                    Assert.Null(Read(transport.Manager, operation, out var error));
                    Assert.Equal("A Route4Me API key is required.", error);
                }

                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ReturnsFixedTransportErrorsWithoutAnotherRequest(string failure, string errorSuffix)
        {
            using (var transport = new CollectionTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.ListOaActiveVendorAccounts(out var error));

                Assert.Equal("OA active vendor accounts request " + errorSuffix, error);
                AssertRequest(transport, "vendors/active");
            }
        }

        private static JObject Read(Route4MeManager manager, string operation, out string error)
        {
            switch (operation)
            {
                case "active-affiliates": return manager.ListOaActiveAffiliates(out error);
                case "affiliates": return manager.ListOaAffiliates(out error);
                case "inactive-participants": return manager.ListOaNonActiveParticipants(out error);
                case "connections": return manager.ListOaTelematicsConnections(0, 100, out error);
                case "active-vendors": return manager.ListOaActiveVendorAccounts(out error);
                case "vendors": return manager.ListOaVendorAccounts(out error);
                case "active-admins": return manager.ListOaActiveAdmins(out error);
                case "admins": return manager.ListOaAdmins(out error);
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static void AssertRequest(CollectionTransport transport, string collectionPath, string offset = null,
            string limit = null)
        {
            Assert.Equal(1, transport.Sends);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(UserPath + collectionPath, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1 + (offset == null ? 0 : 1) + (limit == null ? 0 : 1), query.AllKeys.Length);
            Assert.Equal(FixtureKey, Assert.Single(query.GetValues("api_key")));
            if (offset != null) Assert.Equal(offset, Assert.Single(query.GetValues("offset")));
            if (limit != null) Assert.Equal(limit, Assert.Single(query.GetValues("limit")));
        }

        private sealed class CollectionTransport : HttpMessageHandler
        {
            private readonly HttpClient _client;
            private readonly string _body;
            private readonly int _status;
            private readonly string _failure;

            internal CollectionTransport(string body, int status = 200, string key = FixtureKey, string failure = null)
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
