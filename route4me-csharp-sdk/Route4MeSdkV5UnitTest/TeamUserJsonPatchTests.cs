using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TeamUserJsonPatchTests
    {
        private const long UserId = 9007199254740993L;
        private const string UsersPath = "/modules/api/v5.0/team/users";
        private const string BulkUsersPath = UsersPath + "/bulk-insert";
        private const string LegacyBulkPath = "/modules/api/v5.0/team/bulk-insert";
        private const string MemberJson = "{\"member_id\":9007199254740993,\"member_first_name\":\"Fixture\"," +
            "\"member_last_name\":\"Member\",\"member_type\":\"SUB_ACCOUNT_DRIVER\",\"READONLY_USER\":false," +
            "\"OWNER_MEMBER_ID\":2147483648,\"DriverHourlyRate\":\"0.00\",\"driving_rate\":0," +
            "\"working_rate\":\"1.25\",\"member_picture\":null,\"can_edit\":true,\"can_delete\":false," +
            "\"allowed_submember_types\":[],\"date_of_birth\":\"2100-01-01T10:15:30+02:00\"," +
            "\"custom_data\":{\"amount\":0.1234567890123456789012345678,\"values\":[false,0,null,{},[]]}}";

        [Fact]
        public void CreatesMemberUsingOnlySuppliedJsonAndKeepsTheCompleteResponse()
        {
            var member = (JObject)Parse("{\"member_first_name\":\"Café 日本語\",\"member_last_name\":\"Example\"," +
                "\"member_email\":\"fixture@example.invalid\",\"member_type\":\"SUB_ACCOUNT_DRIVER\"," +
                "\"OWNER_MEMBER_ID\":2147483648,\"facility_ids\":[\"facility-one\"],\"vehicle_ids\":[]," +
                "\"territories\":null,\"READONLY_USER\":false,\"display_max_routes_future_days\":false," +
                "\"custom_data\":{\"value\":0.1234567890123456789012345678}}");
            var owner = new JObject { ["member"] = member };
            var facilities = member["facility_ids"];
            var before = member.ToString(Formatting.None);
            using (var transport = new PatchTransport(MemberJson))
            {
                var result = transport.Manager.CreateTeamMemberRaw(member, out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(MemberJson), result));
                Assert.Equal(JTokenType.String, result["date_of_birth"].Type);
                Assert.Equal(before, transport.Handler.Body);
                Assert.Equal(before, member.ToString(Formatting.None));
                Assert.Same(member, owner["member"]);
                Assert.Same(owner.Property("member"), member.Parent);
                Assert.Same(facilities, member["facility_ids"]);
                Assert.Null(Parse(transport.Handler.Body)["new_password"]);
                AssertCreateRequest(transport);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("[{\"member_id\":9007199254740993,\"member_picture\":null}]")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void CreateKeepsArrayAndEmptyResponseSemantics(string json)
        {
            using (var transport = new PatchTransport(json))
            {
                var result = transport.Manager.CreateTeamMemberRaw(new JObject(), out var error);

                Assert.Null(error);
                if (string.IsNullOrWhiteSpace(json)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertCreateRequest(transport);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData(null)]
        [InlineData("")]
        public void CreateEncodesTheConfiguredKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new PatchTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.CreateTeamMemberRaw(new JObject(), out var error));
                Assert.Null(error);
                AssertCreateRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
                if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
                else Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            }
        }

        [Fact]
        public void CreateRejectsNullBeforeAcquiringTransport()
        {
            using (var transport = new PatchTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateTeamMemberRaw(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("member", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.Handler.RequestCount);
            }
        }

        [Fact]
        public void CreateKeepsStructuredServerValidationErrors()
        {
            using (var transport = new PatchTransport(
                "{\"status\":false,\"code\":406,\"messages\":{\"member_email\":[\"Fixture rejected\"]}}", 406))
            {
                Assert.Null(transport.Manager.CreateTeamMemberRaw(new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["member_email"]));
                AssertCreateRequest(transport);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Fact]
        public void CreateReportsMalformedJson()
        {
            using (var transport = new PatchTransport("{invalid"))
            {
                Assert.Null(transport.Manager.CreateTeamMemberRaw(new JObject(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertCreateRequest(transport);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Fact]
        public void ExistingTypedCreateKeepsValidationAndRequest()
        {
            using (var transport = new PatchTransport("{\"member_id\":7,\"member_first_name\":\"Legacy\"}"))
            {
                var member = new TeamRequest
                {
                    MemberFirstName = "Legacy",
                    MemberLastName = "Member",
                    MemberEmail = "fixture@example.invalid",
                    MemberType = "SUB_ACCOUNT_DRIVER",
                    OwnerMemberId = 42
                };

                Assert.Null(transport.Manager.CreateTeamMember(member, out var invalid));
                Assert.Contains("Member password is empty", Assert.Single(invalid.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);

                member.NewPassword = "fixture-only";
                var result = transport.Manager.CreateTeamMember(member, out var error);
                Assert.Null(error);
                Assert.Equal(7, result.MemberId);
                Assert.Equal("Legacy", result.MemberFirstName);
                AssertCreateRequest(transport);
                var body = Parse(transport.Handler.Body);
                Assert.Equal("fixture-only", (string)body["new_password"]);
                Assert.Equal(42, (int)body["OWNER_MEMBER_ID"]);
                Assert.True((bool)body["SHOW_SUSR_ORDERS"]);
                Assert.Null(body["READONLY_USER"]);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("fail")]
        [InlineData("overwrite")]
        [InlineData("skip")]
        public void BulkCreateSendsUsersAndConflictStrategyAsSupplied(string strategy)
        {
            const string memberList = "[" + MemberJson + ",{\"member_id\":17,\"custom_data\":null}]";
            var request = (JObject)Parse("{\"users\":[{\"member_first_name\":\"Café 日本語\"," +
                "\"member_email\":\"first@example.invalid\",\"facility_ids\":[\"facility-1\"]," +
                "\"READONLY_USER\":false},{\"member_first_name\":\"Second\",\"owner_email\":\"owner@example.invalid\"," +
                "\"member_email\":\"second@example.invalid\",\"date_of_birth\":null,\"vehicle_ids\":[]}]}");
            if (strategy != null) request["conflicts"] = strategy;
            var owner = new JObject { ["request"] = request };
            var users = request["users"];
            var before = request.ToString(Formatting.None);

            using (var transport = new PatchTransport(memberList, apiKey: "fixture /?&=+# café"))
            {
                var result = transport.Manager.BulkCreateTeamMembersRaw(request, out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(memberList), result));
                Assert.Equal(UserId, (long)result[0]["member_id"]);
                Assert.Equal(JTokenType.String, result[0]["date_of_birth"].Type);
                Assert.Equal(JTokenType.Null, result[1]["custom_data"].Type);
                AssertCreateRequest(transport, BulkUsersPath);
                Assert.Equal(before, transport.Handler.Body);
                Assert.Equal(before, request.ToString(Formatting.None));
                Assert.Same(owner.Property("request"), request.Parent);
                Assert.Same(users, request["users"]);
                var body = Parse(transport.Handler.Body);
                Assert.Equal(strategy, (string)body["conflicts"]);
                Assert.Null(body["users"][0]["new_password"]);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"data\":[],\"metadata\":{\"skipped\":1}}")]
        [InlineData("")]
        public void BulkCreateRetainsResponseRootWithoutInventingAnEnvelope(string json)
        {
            using (var transport = new PatchTransport(json))
            {
                var result = transport.Manager.BulkCreateTeamMembersRaw(
                    new JObject { ["users"] = new JArray(new JObject { ["member_email"] = "fixture@example.invalid" }) },
                    out var error);

                Assert.Null(error);
                if (json.Length == 0) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertCreateRequest(transport, BulkUsersPath);
            }
        }

        [Fact]
        public void BulkCreateRejectsNullBeforeAcquiringTransport()
        {
            using (var transport = new PatchTransport("{}"))
            {
                Assert.Null(transport.Manager.BulkCreateTeamMembersRaw(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("request", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.Handler.RequestCount);
            }
        }

        [Fact]
        public void BulkCreateKeepsStructuredServerErrorsAndDoesNotFallBack()
        {
            using (var transport = new PatchTransport(
                "{\"status\":false,\"code\":406,\"messages\":{\"users\":[\"Fixture rejected\"]}}", 406))
            {
                Assert.Null(transport.Manager.BulkCreateTeamMembersRaw(
                    new JObject { ["users"] = new JArray() }, out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["users"]));
                AssertCreateRequest(transport, BulkUsersPath);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Fact]
        public void ExistingTypedBulkCreateKeepsValidationAndLegacyEndpoint()
        {
            using (var transport = new PatchTransport("{\"status\":true,\"code\":200}"))
            {
                var member = new TeamRequest
                {
                    MemberFirstName = "Legacy",
                    MemberLastName = "Member",
                    MemberEmail = "fixture@example.invalid",
                    MemberType = "SUB_ACCOUNT_DRIVER",
                    OwnerMemberId = 42
                };

                Assert.Null(transport.Manager.BulkCreateTeamMembers(new[] { member }, out var invalid));
                Assert.Contains("Member password is empty", Assert.Single(invalid.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);

                member.NewPassword = "fixture-only";
                var result = transport.Manager.BulkCreateTeamMembers(new[] { member }, out var error);
                Assert.Null(error);
                Assert.True(result.Status);
                Assert.Equal(200, result.Code);
                AssertCreateRequest(transport, LegacyBulkPath);
                var body = Parse(transport.Handler.Body);
                Assert.Null(body["conflicts"]);
                var user = Assert.Single(Assert.IsType<JArray>(body["users"]));
                Assert.Equal("fixture-only", (string)user["new_password"]);
                Assert.Equal(42, (int)user["OWNER_MEMBER_ID"]);
                Assert.True((bool)user["SHOW_SUSR_ORDERS"]);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsJsonWithoutChangingCallerOwnershipAndPreservesTheFullMember(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var changes = (JObject)Parse("{\"member_first_name\":\"Café 日本語\",\"READONLY_USER\":false," +
                    "\"driving_rate\":0,\"member_picture\":null,\"custom_data\":{\"empty\":\"\"," +
                    "\"amount\":0.1234567890123456789012345678,\"values\":[false,0,null,{},[]]}}");
                var owner = new JObject { ["changes"] = changes };
                var parent = changes.Parent;
                var nested = changes["custom_data"];
                var before = changes.ToString(Formatting.None);
                using (var transport = new PatchTransport(MemberJson))
                {
                    var result = transport.Manager.PatchTeamMember(UserId, changes, out var error);
                    Assert.Null(error);
                    Assert.IsType<JObject>(result);
                    Assert.True(JToken.DeepEquals(Parse(MemberJson), result));
                    Assert.Equal(UserId, (long)result["member_id"]);
                    Assert.Equal(2147483648L, (long)result["OWNER_MEMBER_ID"]);
                    Assert.Equal(JTokenType.String, result["date_of_birth"].Type);
                    Assert.Equal("0.00", (string)result["DriverHourlyRate"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["custom_data"]["amount"]);
                    Assert.Equal(before, transport.Handler.Body);
                    Assert.Equal(before, changes.ToString(Formatting.None));
                    Assert.Same(parent, changes.Parent);
                    Assert.Same(changes, owner["changes"]);
                    Assert.Same(nested, changes["custom_data"]);
                    AssertPatchRequest(transport, UserId);
                    Assert.False(transport.Handler.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(-1L)]
        [InlineData(long.MinValue)]
        [InlineData(1L)]
        [InlineData(2147483648L)]
        [InlineData(9007199254740993L)]
        [InlineData(long.MaxValue)]
        public void SendsTheFullIntegerIdAndLeavesRangeValidationToTheApi(long userId)
        {
            using (var transport = new PatchTransport("{}"))
            {
                Assert.NotNull(transport.Manager.PatchTeamMember(userId, new JObject(), out var error));
                Assert.Null(error);
                AssertPatchRequest(transport, userId);
                Assert.Equal("{}", transport.Handler.Body);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesConfiguredKeysOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new PatchTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.PatchTeamMember(UserId, new JObject(), out var error));
                Assert.Null(error);
                AssertPatchRequest(transport, UserId);
                var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
                if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
                else Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            }
        }

        [Fact]
        public void RejectsNullChangesBeforeTransport()
        {
            using (var transport = new PatchTransport("{}"))
            {
                Assert.Null(transport.Manager.PatchTeamMember(UserId, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("changes", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.Handler.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"member_first_name\":\"Only this field\"}")]
        [InlineData("{\"member_picture\":null}")]
        [InlineData("{\"member_first_name\":\"\"}")]
        [InlineData("{\"READONLY_USER\":false,\"driving_rate\":0,\"custom_data\":{\"values\":[false,0,null]}}")]
        public void PreservesPartialEmptyNullAndFalseChangesWithoutAddingFields(string json)
        {
            using (var transport = new PatchTransport("{}"))
            {
                var changes = (JObject)Parse(json);
                Assert.NotNull(transport.Manager.PatchTeamMember(UserId, changes, out var error));
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(changes, Parse(transport.Handler.Body)));
                Assert.Null(Parse(transport.Handler.Body)["member_id"]);
                Assert.Null(Parse(transport.Handler.Body)["SHOW_SUSR_ORDERS"]);
                AssertPatchRequest(transport, UserId);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("[]")]
        [InlineData("[{\"member_id\":9007199254740993,\"member_picture\":null}]")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("false")]
        [InlineData("0")]
        [InlineData("\"2100-01-01T10:15:30+02:00\"")]
        public void RetainsPublishedResponseRootsAndJsonValuesWithoutInventingAWrapper(string json)
        {
            using (var transport = new PatchTransport(json))
            {
                var result = transport.Manager.PatchTeamMember(UserId, new JObject(), out var error);
                Assert.Null(error);
                if (string.IsNullOrWhiteSpace(json)) Assert.Null(result);
                else
                {
                    Assert.NotNull(result);
                    Assert.True(JToken.DeepEquals(Parse(json), result));
                }
                AssertPatchRequest(transport, UserId);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(400)]
        [InlineData(403)]
        [InlineData(404)]
        [InlineData(406)]
        [InlineData(500)]
        public void HttpErrorsRetainTheExistingRawResponseFallback(int status)
        {
            var payload = "{\"status\":false,\"code\":" + status.ToString(CultureInfo.InvariantCulture) + "}";
            using (var transport = new PatchTransport(payload, status))
            {
                Assert.Null(transport.Manager.PatchTeamMember(UserId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                AssertPatchRequest(transport, UserId);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Fact]
        public void StructuredValidationMessagesRemainAvailable()
        {
            using (var transport = new PatchTransport(
                "{\"status\":false,\"code\":406,\"messages\":{\"member_first_name\":[\"Fixture rejected\"]}}", 406))
            {
                Assert.Null(transport.Manager.PatchTeamMember(UserId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["member_first_name"]));
                AssertPatchRequest(transport, UserId);
            }
        }

        [Fact]
        public void StringContentErrorsRetainTheirExistingFallback()
        {
            using (var transport = new PatchTransport("Fixture rejected", 500, stringContent: true))
            {
                Assert.Null(transport.Manager.PatchTeamMember(UserId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["ErrorMessageContent"]));
                AssertPatchRequest(transport, UserId);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresDisposeTheRequestContent(string failure)
        {
            using (var transport = new PatchTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.PatchTeamMember(UserId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertPatchRequest(transport, UserId);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("{\"member_id\":]}")]
        [InlineData("[}")]
        public void MalformedJsonRetainsTheExistingErrorShape(string json)
        {
            using (var transport = new PatchTransport(json))
            {
                Assert.Null(transport.Manager.PatchTeamMember(UserId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertPatchRequest(transport, UserId);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingTeamUpdatesAndSkillsKeepTheirPatchMediaAndBody(bool addSkills)
        {
            using (var transport = new PatchTransport("{\"member_id\":7,\"member_first_name\":\"Legacy\"}"))
            {
                var parameters = new Route4MeManagerV5.MemberQueryParameters { UserId = "7" };
                Route4MeSDK.DataTypes.V5.ResultResponse error;
                var result = addSkills
                    ? transport.Manager.AddSkillsToDriver(parameters, new[] { "fixture-one", "fixture-two" }, out error)
                    : transport.Manager.UpdateTeamMember(parameters,
                        new TeamRequest { MemberFirstName = "Legacy" }, out error);
                Assert.Null(error);
                Assert.Equal(7, result.MemberId);
                Assert.Equal("Legacy", result.MemberFirstName);
                AssertCommonRequest(transport);
                Assert.Equal("PATCH", transport.Handler.Method.Method);
                Assert.Equal(UsersPath + "/7", transport.Handler.RequestUri.AbsolutePath);
                Assert.Equal("application/json-patch+json", transport.Handler.MediaType);
                var body = Parse(transport.Handler.Body);
                Assert.True((bool)body["SHOW_SUSR_ORDERS"]);
                if (addSkills)
                    Assert.Equal("fixture-one,fixture-two", (string)body["custom_data"]["driver_skills"]);
                else Assert.Equal("Legacy", (string)body["member_first_name"]);
                Assert.Null(body["member_id"]);
            }
        }

        [Fact]
        public void ExistingTypedReadKeepsItsBodylessGetAndQuery()
        {
            using (var transport = new PatchTransport("{\"member_id\":7}"))
            {
                var result = transport.Manager.GetTeamMemberById(
                    new Route4MeManagerV5.MemberQueryParameters { UserId = "7" }, out var error);
                Assert.Null(error);
                Assert.Equal(7, result.MemberId);
                Assert.Equal(HttpMethod.Get, transport.Handler.Method);
                Assert.Equal(UsersPath + "/7", transport.Handler.RequestUri.AbsolutePath);
                Assert.Null(transport.Handler.Body);
                var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("7", query["user_id"]);
            }
        }

        private static void AssertCreateRequest(PatchTransport transport, string path = UsersPath)
        {
            AssertCommonRequest(transport);
            Assert.Equal(HttpMethod.Post, transport.Handler.Method);
            Assert.Equal(path, transport.Handler.RequestUri.AbsolutePath);
            Assert.Equal("application/json", transport.Handler.MediaType);
        }

        private static void AssertPatchRequest(PatchTransport transport, long userId)
        {
            AssertCommonRequest(transport);
            Assert.Equal("PATCH", transport.Handler.Method.Method);
            Assert.Equal(UsersPath + "/" + userId.ToString(CultureInfo.InvariantCulture),
                transport.Handler.RequestUri.AbsolutePath);
            Assert.Equal("application/json", transport.Handler.MediaType);
            Assert.Null(transport.Handler.Charset);
        }

        private static void AssertCommonRequest(PatchTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.Handler.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Handler.RequestUri.Fragment);
            Assert.Equal("application/json", transport.Handler.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? 0 : 1, query.Count);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? null : transport.ApiKey, query["api_key"]);
        }

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class PatchTransport : IDisposable
        {
            private readonly HttpClient client;
            internal RecordingHandler Handler { get; }
            internal Route4MeManagerV5 Manager { get; }
            internal string ApiKey { get; }
            internal int AcquireCount { get; private set; }
            internal string Authority { get; private set; }
            internal TimeSpan Timeout => client.Timeout;
            internal PatchTransport(string payload, int status = 200, bool stringContent = false,
                string failure = null, string apiKey = "fixture-key")
            {
                ApiKey = apiKey;
                Handler = new RecordingHandler(payload, status, stringContent, failure);
                client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", Handler);
                Manager = new Route4MeManagerV5(apiKey, authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-team-user-json-patch.invalid");
                });
            }
            public void Dispose() { Handler.Response?.Dispose(); client.Dispose(); }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool stringContent;
            private readonly string failure;
            internal int RequestCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }
            internal string Charset { get; private set; }
            internal string Accept { get; private set; }
            internal Stream RequestStream { get; private set; }
            internal HttpResponseMessage Response { get; private set; }
            internal RecordingHandler(string payload, int status, bool stringContent, string failure)
            {
                this.payload = payload; this.status = status; this.stringContent = stringContent; this.failure = failure;
            }
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                Response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = stringContent ? (HttpContent)new StringContent(payload, Encoding.UTF8, "application/json") :
                        new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Response;
            }
        }
    }
}
