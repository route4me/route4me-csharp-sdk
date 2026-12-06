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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TeamMemberDeleteRawTests
    {
        private const long UserId = 9007199254740993L;
        private const string UsersPath = "/modules/api/v5.0/team/users/";

        [Fact]
        public void DeletesUsingOnlyTheNumericPathAndKeepsTheCompleteMember()
        {
            const string body = "{\"member_id\":9007199254740993,\"OWNER_MEMBER_ID\":2147483648," +
                "\"member_first_name\":\"Café 日本語\",\"READONLY_USER\":false," +
                "\"display_max_routes_future_days\":true,\"at\":\"2026-12-06T10:15:30+02:00\"," +
                "\"custom_data\":{\"amount\":0.1234567890123456789012345678,\"items\":[null,{},[]]}}";
            using (var transport = new DeleteTransport(body))
            {
                var member = transport.Manager.DeleteTeamMemberRaw(UserId, out var error);

                Assert.Null(error);
                Assert.Equal(UserId, (long)member["member_id"]);
                Assert.Equal(2147483648L, (long)member["OWNER_MEMBER_ID"]);
                Assert.Equal("Café 日本語", (string)member["member_first_name"]);
                Assert.False((bool)member["READONLY_USER"]);
                Assert.True((bool)member["display_max_routes_future_days"]);
                Assert.Equal(JTokenType.String, member["at"].Type);
                Assert.Equal("2026-12-06T10:15:30+02:00", (string)member["at"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)member["custom_data"]["amount"]);
                Assert.Equal(JTokenType.Null, member["custom_data"]["items"][0].Type);
                Assert.Equal(JTokenType.Object, member["custom_data"]["items"][1].Type);
                Assert.Equal(JTokenType.Array, member["custom_data"]["items"][2].Type);
                AssertRawRequest(transport, UserId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(long.MinValue, "fixture /?&=+# café 日本語")]
        [InlineData(long.MaxValue, "%26%3D%23%2F+")]
        [InlineData(0L, "")]
        [InlineData(-1L, null)]
        public void PreservesInvariantIdsAndConfiguredKeys(long userId, string apiKey)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                culture.NumberFormat.NegativeSign = "negative";
                CultureInfo.CurrentCulture = culture;
                using (var transport = new DeleteTransport("{}", apiKey: apiKey))
                {
                    var result = transport.Manager.DeleteTeamMemberRaw(userId, out var error);

                    Assert.NotNull(result);
                    Assert.Null(error);
                    AssertRawRequest(transport, userId, apiKey);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(200, " \t\r\n")]
        [InlineData(200, "null")]
        [InlineData(204, null)]
        public void EmptyAndJsonNullSuccessResponsesRemainEmpty(int status, string payload)
        {
            using (var transport = new DeleteTransport(payload, status))
            {
                Assert.Null(transport.Manager.DeleteTeamMemberRaw(UserId, out var error));
                Assert.Null(error);
                AssertRawRequest(transport, UserId);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void RetainsStructuredValidationErrorsAndTheHttpStatus()
        {
            using (var transport = new DeleteTransport(
                "{\"status\":true,\"messages\":{\"id\":[\"Fixture rejected\"]}}", 406))
            {
                Assert.Null(transport.Manager.DeleteTeamMemberRaw(UserId, out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["id"]));
                AssertRawRequest(transport, UserId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(404, "{\"message\":\"Fixture missing\"}")]
        [InlineData(500, "Fixture failure")]
        public void KeepsRawHttpErrorsWithoutSendingASecondRequest(int status, string payload)
        {
            using (var transport = new DeleteTransport(payload, status))
            {
                Assert.Null(transport.Manager.DeleteTeamMemberRaw(UserId, out var error));
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                AssertRawRequest(transport, UserId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("{\"broken\": ]}")]
        [InlineData("[]")]
        public void ReportsInvalidSuccessPayloads(string payload)
        {
            using (var transport = new DeleteTransport(payload))
            {
                Assert.Null(transport.Manager.DeleteTeamMemberRaw(UserId, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertRawRequest(transport, UserId);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void PreservesTransportFailures()
        {
            using (var transport = new DeleteTransport(null, 0))
            {
                Assert.Null(transport.Manager.DeleteTeamMemberRaw(UserId, out var error));
                Assert.False(error.Status);
                Assert.Contains("Fixture transport failure", Assert.Single(error.Messages["Error"]));
                AssertRawRequest(transport, UserId);
            }
        }

        [Fact]
        public void ExistingTypedDeletionKeepsItsQueryAndBody()
        {
            using (var transport = new DeleteTransport("{\"member_id\":7,\"member_first_name\":\"Legacy\"}"))
            {
                var result = transport.Manager.RemoveTeamMember(
                    new Route4MeManagerV5.MemberQueryParameters { UserId = "7" }, out var error);

                Assert.Null(error);
                Assert.Equal(7, result.MemberId);
                Assert.Equal("Legacy", result.MemberFirstName);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Delete, transport.Method);
                Assert.Equal(UsersPath + "7", transport.Uri.AbsolutePath);
                Assert.Equal("application/json", transport.MediaType);
                Assert.Null(JObject.Parse(transport.RequestBody)["user_id"]);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("7", query["user_id"]);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static void AssertRawRequest(DeleteTransport transport, long userId, string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Delete, transport.Method);
            Assert.Equal(UsersPath + userId.ToString(CultureInfo.InvariantCulture), transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Null(transport.RequestBody);
            Assert.Null(transport.MediaType);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
            else
            {
                Assert.Single(query.AllKeys);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class DeleteTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string payload;
            private readonly int status;
            private HttpResponseMessage response;

            internal Route4MeManagerV5 Manager { get; }
            internal string Authority { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string RequestBody { get; private set; }
            internal string MediaType { get; private set; }
            internal int RequestCount { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal DeleteTransport(string payload, int status = 200, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.status = status;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5(apiKey, authority =>
                {
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-team-delete.invalid");
                });
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    RequestBody = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
                if (status == 0) throw new HttpRequestException("Fixture transport failure.");
                response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
                }
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
