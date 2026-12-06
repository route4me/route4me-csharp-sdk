using System;
using System.Collections.Specialized;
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
    public class MemberUsersListTests
    {
        [Theory]
        [InlineData("fixture-key")]
        [InlineData("fixture&key+literal%20#")]
        public void GetsCompleteResultsObjectWithoutPageOptions(string apiKey)
        {
            const string payload = "{\"results\":[{\"member_id\":\"00042\",\"OWNER_MEMBER_ID\":\"7\"," +
                "\"member_first_name\":\"Café\",\"member_picture\":null,\"READONLY_USER\":\"TRUE\"," +
                "\"date_of_birth\":\"2000-01-02T00:00:00+02:00\"},{\"member_id\":9007199254740993}]," +
                "\"metadata\":{\"enabled\":false,\"amount\":0.1234567890123456789012345678,\"tags\":[\"first\",null]}}";
            using (var transport = new MemberUsersTransport(payload, apiKey: apiKey))
            {
                var response = transport.Manager.GetMemberUsers(out var error);

                Assert.Equal(string.Empty, error);
                var rows = (JArray)response["results"];
                Assert.Equal(2, rows.Count);
                Assert.Equal("00042", (string)rows[0]["member_id"]);
                Assert.Equal("7", (string)rows[0]["OWNER_MEMBER_ID"]);
                Assert.Equal("Café", (string)rows[0]["member_first_name"]);
                Assert.Equal(JTokenType.Null, rows[0]["member_picture"].Type);
                Assert.Equal("TRUE", (string)rows[0]["READONLY_USER"]);
                Assert.Equal(JTokenType.String, rows[0]["date_of_birth"].Type);
                Assert.Equal("2000-01-02T00:00:00+02:00", (string)rows[0]["date_of_birth"]);
                Assert.Equal(9007199254740993L, (long)rows[1]["member_id"]);
                Assert.False((bool)response["metadata"]["enabled"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)response["metadata"]["amount"]);
                Assert.Equal(JTokenType.Null, response["metadata"]["tags"][1].Type);
                AssertUnpaginatedRequest(transport, apiKey);
                Assert.True(transport.Stream.WasDisposed);
            }
        }

        [Theory]
        [InlineData("{\"results\":[]}")]
        [InlineData("{\"results\":null}")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void GetsEmptyAndNullResultsWithTheirOriginalMeaning(string payload)
        {
            using (var transport = new MemberUsersTransport(payload))
            {
                var response = transport.Manager.GetMemberUsers(out var error);

                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(response);
                else Assert.True(JToken.DeepEquals(JObject.Parse(payload), response));
                AssertUnpaginatedRequest(transport);
            }
        }

        [Theory]
        [InlineData("{\"results\":[\"fixture-private\"],\"broken\":@}")]
        [InlineData("[\"fixture-private\"]")]
        [InlineData("\"fixture-private\"")]
        [InlineData("false")]
        public void GetMemberUsersUsesAFixedParsingError(string payload)
        {
            using (var transport = new MemberUsersTransport(payload))
            {
                Assert.Null(transport.Manager.GetMemberUsers(out var error));
                Assert.Equal("Legacy member users response was not a JSON object.", error);
                AssertUnpaginatedRequest(transport);
                Assert.True(transport.Stream.WasDisposed);
            }
        }

        [Theory]
        [InlineData("forbidden")]
        [InlineData("network")]
        [InlineData("canceled")]
        public void GetMemberUsersUsesAFixedRequestError(string failure)
        {
            using (var transport = new MemberUsersTransport("{\"message\":\"fixture-private\"}", failure))
            {
                Assert.Null(transport.Manager.GetMemberUsers(out var error));
                Assert.Equal("Legacy member users request failed.", error);
                AssertUnpaginatedRequest(transport);
            }
        }

        [Fact]
        public void ReturnsCompleteRowsFromTheBareArray()
        {
            const string payload = "[{\"member_id\":9007199254740993,\"name\":\"Fixture\"," +
                "\"created\":\"2026-12-04T10:15:30+02:00\",\"enabled\":false,\"extra\":" +
                "{\"amount\":0.1234567890123456789012345678,\"tags\":[\"Café\",null]}}," +
                "{\"member_id\":\"00042\",\"name\":null}]";
            using (var transport = new MemberUsersTransport(payload))
            {
                var users = transport.Manager.ListMemberUsers(50, 2, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(2, users.Length);
                Assert.Equal(9007199254740993L, users[0]["member_id"].Value<long>());
                Assert.Equal("Fixture", users[0]["name"].Value<string>());
                Assert.Equal(JTokenType.String, users[0]["created"].Type);
                Assert.Equal("2026-12-04T10:15:30+02:00", users[0]["created"].Value<string>());
                Assert.False(users[0]["enabled"].Value<bool>());
                Assert.Equal(0.1234567890123456789012345678m, users[0]["extra"]["amount"].Value<decimal>());
                Assert.Equal("Café", users[0]["extra"]["tags"][0].Value<string>());
                Assert.Equal(JTokenType.Null, users[0]["extra"]["tags"][1].Type);
                Assert.Equal("00042", users[1]["member_id"].Value<string>());
                Assert.Equal(JTokenType.Null, users[1]["name"].Type);
                AssertPageRequest(transport, "50", "2");
                Assert.True(transport.Stream.WasDisposed);
            }
        }

        [Theory]
        [InlineData("en-US", 0, 0, "0", "0")]
        [InlineData("fr-FR", 25, 100, "25", "100")]
        [InlineData("ar-SA", 12, 300, "12", "300")]
        [InlineData("de-DE", int.MaxValue, -1, "2147483647", "-1")]
        public void SendsPageValuesWithoutCultureOrLocalBounds(string cultureName, int limit,
            int offset, string expectedLimit, string expectedOffset)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new MemberUsersTransport("[]"))
                {
                    Assert.Empty(transport.Manager.ListMemberUsers(limit, offset, out var error));
                    Assert.Equal(string.Empty, error);
                    AssertPageRequest(transport, expectedLimit, expectedOffset);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("[]", true)]
        [InlineData("null", false)]
        [InlineData("", false)]
        [InlineData(" \t\r\n", false)]
        public void PreservesEmptyPageAndEmptyBodySemantics(string payload, bool expectArray)
        {
            using (var transport = new MemberUsersTransport(payload))
            {
                var users = transport.Manager.ListMemberUsers(1, 0, out var error);

                Assert.Equal(string.Empty, error);
                if (expectArray) Assert.Empty(users);
                else Assert.Null(users);
                AssertPageRequest(transport, "1", "0");
            }
        }

        [Theory]
        [InlineData("[{\"marker\":\"fixture-private\",\"broken\": ]}]")]
        [InlineData("{\"marker\":\"fixture-private\"}")]
        [InlineData("false")]
        [InlineData("[\"fixture-private\"]")]
        public void InvalidResponsesUseAFixedError(string payload)
        {
            using (var transport = new MemberUsersTransport(payload))
            {
                Assert.Null(transport.Manager.ListMemberUsers(1, 0, out var error));
                Assert.Equal("Legacy member users response was not a JSON array of users.", error);
                AssertPageRequest(transport, "1", "0");
                Assert.True(transport.Stream.WasDisposed);
            }
        }

        [Theory]
        [InlineData("forbidden")]
        [InlineData("network")]
        [InlineData("canceled")]
        public void RequestFailuresUseASeparateFixedError(string failure)
        {
            using (var transport = new MemberUsersTransport("{\"message\":\"fixture-private\"}", failure))
            {
                Assert.Null(transport.Manager.ListMemberUsers(1, 0, out var error));
                Assert.Equal("Legacy member users request failed.", error);
                AssertPageRequest(transport, "1", "0");
            }
        }

        [Fact]
        public void ExistingGetUsersUsesTheV4EndpointAndResultsObject()
        {
            using (var transport = new MemberUsersTransport("{\"results\":[{\"member_id\":\"fixture-user\"}]}"))
            {
                var user = Assert.Single(transport.Manager.GetUsers(new GenericParameters(), out var error).Results);

                Assert.Equal("fixture-user", user.MemberId);
                Assert.Equal(string.Empty, error);
                Assert.Equal("/api.v4/user.php", transport.RequestUri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static void AssertUnpaginatedRequest(MemberUsersTransport transport, string apiKey = "fixture-key")
        {
            var query = ReadMemberUsersQuery(transport);
            Assert.Equal(1, query.Count);
            Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
        }

        private static void AssertPageRequest(MemberUsersTransport transport, string limit, string offset)
        {
            var query = ReadMemberUsersQuery(transport);
            Assert.Equal(3, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(limit, query["limit"]);
            Assert.Equal(offset, query["offset"]);
        }

        private static NameValueCollection ReadMemberUsersQuery(MemberUsersTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/api/member/view_users.php", transport.RequestUri.AbsolutePath);
            Assert.False(transport.HasBody);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            return HttpUtility.ParseQueryString(transport.RequestUri.Query);
        }

        private sealed class MemberUsersTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;

            internal Route4MeManager Manager { get; }
            internal int RequestCount { get; private set; }
            internal string Authority { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal bool HasBody { get; private set; }
            internal TrackingStream Stream { get; private set; }

            internal MemberUsersTransport(string payload, string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManager(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-member-users.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "network") throw new HttpRequestException("fixture-private " + request.RequestUri);
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                Stream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(failure == "forbidden" ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
                {
                    Content = new StreamContent(Stream)
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool WasDisposed { get; private set; }

            internal TrackingStream(byte[] bytes) : base(bytes)
            {
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) WasDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
