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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TeamMemberFilterTests
    {
        [Theory]
        [InlineData("en-US", true)]
        [InlineData("fr-FR", false)]
        public void SendsAllScalarFiltersAndPreservesFullMemberRows(string cultureName, bool driversOnly)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string search = "Dépôt /?#+%&=日本語";
                const string optimizationId = "optimization /?#+%&=日本語";
                var parameters = new TeamMemberListParameters
                {
                    Query = search, DriversOnly = driversOnly, OptimizationProblemId = optimizationId
                };
                const string payload = "[{\"member_id\":9007199254740993,\"OWNER_MEMBER_ID\":2147483648," +
                    "\"member_first_name\":\"Café\",\"member_type\":\"FUTURE_MEMBER_TYPE\",\"date_of_birth\":\"2000-01-02\"," +
                    "\"DriverHourlyRate\":0.1234567890123456789012345678,\"HIDE_ROUTED_ADDRESSES\":false," +
                    "\"user_reg_state_id\":null,\"display_max_routes_future_days\":null,\"timestamp_last_active\":4102444800," +
                    "\"can_edit\":false,\"custom_data\":{\"values\":[null,false,0,[],{}],\"when\":\"2026-12-03T10:15:30Z\"}," +
                    "\"territories\":[{\"id\":\"area-1\",\"permission\":false}]," +
                    "\"permissions\":[{\"id\":\"permission-1\",\"options\":[{\"title\":true},{\"title\":\"Travel-Only\"}]}]," +
                    "\"facility_ids\":[\"B97C3EEE6997A58B70C06E60EA0E5CF9\"],\"facilities\":null," +
                    "\"future_field\":{\"enabled\":false}},null]";
                using (var transport = new MemberTransport(payload))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var result = manager.ListTeamMembers(parameters, out var error);
                    Assert.Null(error);
                    Assert.Equal(2, result.Length);
                    Assert.Null(result[1]);
                    var row = result[0];
                    Assert.Equal(17, row.Count);
                    Assert.Equal(9007199254740993L, row["member_id"].Value<long>());
                    Assert.Equal(2147483648L, row["OWNER_MEMBER_ID"].Value<long>());
                    Assert.Equal("Café", row["member_first_name"].Value<string>());
                    Assert.Equal("FUTURE_MEMBER_TYPE", row["member_type"].Value<string>());
                    Assert.Equal(JTokenType.String, row["date_of_birth"].Type);
                    Assert.Equal("2000-01-02", row["date_of_birth"].Value<string>());
                    Assert.Equal(0.1234567890123456789012345678m, row["DriverHourlyRate"].Value<decimal>());
                    Assert.False(row["HIDE_ROUTED_ADDRESSES"].Value<bool>());
                    Assert.Equal(JTokenType.Null, row["user_reg_state_id"].Type);
                    Assert.Equal(JTokenType.Null, row["display_max_routes_future_days"].Type);
                    Assert.Equal(4102444800L, row["timestamp_last_active"].Value<long>());
                    Assert.False(row["can_edit"].Value<bool>());
                    Assert.Equal(JTokenType.String, row["custom_data"]["when"].Type);
                    Assert.Equal("2026-12-03T10:15:30Z", row["custom_data"]["when"].Value<string>());
                    var values = Assert.IsType<JArray>(row["custom_data"]["values"]);
                    Assert.Equal(JTokenType.Null, values[0].Type);
                    Assert.False(values[1].Value<bool>());
                    Assert.Equal(0, values[2].Value<int>());
                    Assert.Empty(Assert.IsType<JArray>(values[3]));
                    Assert.Empty(Assert.IsType<JObject>(values[4]));
                    Assert.Equal("area-1", row["territories"][0]["id"].Value<string>());
                    Assert.False(row["territories"][0]["permission"].Value<bool>());
                    Assert.True(row["permissions"][0]["options"][0]["title"].Value<bool>());
                    Assert.Equal("Travel-Only", row["permissions"][0]["options"][1]["title"].Value<string>());
                    Assert.Equal("B97C3EEE6997A58B70C06E60EA0E5CF9", row["facility_ids"][0].Value<string>());
                    Assert.Equal(JTokenType.Null, row["facilities"].Type);
                    Assert.False(row["future_field"]["enabled"].Value<bool>());
                    AssertRequest(transport, search, driversOnly, optimizationId);
                    Assert.Equal(search, parameters.Query);
                    Assert.Equal(driversOnly, parameters.DriversOnly);
                    Assert.Equal(optimizationId, parameters.OptimizationProblemId);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnsetFiltersSendOnlyTheApiKey(bool nullParameters)
        {
            using (var transport = new MemberTransport("[]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Empty(manager.ListTeamMembers(nullParameters ? null : new TeamMemberListParameters(), out var error));
                Assert.Null(error);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("query")]
        [InlineData("drivers_only")]
        [InlineData("optimization_problem_id")]
        public void EachFilterCanBeSuppliedIndependently(string filter)
        {
            var parameters = new TeamMemberListParameters();
            if (filter == "query") parameters.Query = "Dispatch & East";
            if (filter == "drivers_only") parameters.DriversOnly = false;
            if (filter == "optimization_problem_id") parameters.OptimizationProblemId = "problem-id";
            using (var transport = new MemberTransport("[]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Empty(manager.ListTeamMembers(parameters, out var error));
                Assert.Null(error);
                AssertRequest(transport, parameters.Query, parameters.DriversOnly, parameters.OptimizationProblemId);
            }
        }

        [Fact]
        public void ExplicitEmptyStringsAndFalseRemainSupplied()
        {
            using (var transport = new MemberTransport("[]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Empty(manager.ListTeamMembers(new TeamMemberListParameters
                {
                    Query = "", DriversOnly = false, OptimizationProblemId = ""
                }, out var error));
                Assert.Null(error);
                AssertRequest(transport, "", false, "");
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        public void PreservesEmptyAndNullResponses(string payload)
        {
            using (var transport = new MemberTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.ListTeamMembers(null, out var error);
                Assert.Null(error);
                if (payload == "[]") Assert.Empty(result);
                else Assert.Null(result);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("http404")]
        [InlineData("http406")]
        [InlineData("http500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("object")]
        [InlineData("scalar-row")]
        public void RequestAndParsingFailuresKeepTheExistingErrorShape(string failure)
        {
            var payload = failure == "malformed" ? "[" : failure == "object" ? "{}" :
                failure == "scalar-row" ? "[42]" : "[]";
            using (var transport = new MemberTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.ListTeamMembers(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure.StartsWith("http", StringComparison.Ordinal)) Assert.Contains(failure.Substring(4), message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExistingTypedListKeepsItsRequestAndResponse()
        {
            using (var transport = new MemberTransport("[{\"member_id\":123,\"member_first_name\":\"Fixture\",\"member_type\":\"SUB_ACCOUNT_DRIVER\"}]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetTeamMembers(out var error);
                Assert.Null(error);
                var member = Assert.Single(result);
                Assert.IsType<Route4MeSDK.DataTypes.V5.TeamResponse>(member);
                Assert.Equal(123, member.MemberId);
                Assert.Equal("Fixture", member.MemberFirstName);
                Assert.Equal("SUB_ACCOUNT_DRIVER", member.MemberType);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SendsEachFacilityIdAsASeparateQueryValue(bool multiple)
        {
            const string first = "B97C3EEE6997A58B70C06E60EA0E5CF9";
            const string second = "0123456789abcdef0123456789abcdef";
            var ids = multiple ? new[] { first, second, first } : new[] { first };
            using (var transport = new MemberTransport("[{\"member_id\":123}]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var parameters = new TeamMemberListParameters { DriversOnly = false, FacilityIds = ids };

                var member = Assert.Single(manager.ListTeamMembers(parameters, out var error));

                Assert.Null(error);
                Assert.Equal(123, member["member_id"].Value<int>());
                AssertRequest(transport, driversOnly: false, facilityIds: ids);
            }
        }

        [Fact]
        public void EmptyFacilityIdListOmitsTheFilter()
        {
            using (var transport = new MemberTransport("[]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var parameters = new TeamMemberListParameters { FacilityIds = Array.Empty<string>() };
                Assert.Empty(manager.ListTeamMembers(parameters, out var error));

                Assert.Null(error);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void FacilityIdsCanBeginAnOtherwiseEmptyQuery()
        {
            const string id = "0123456789ABCDEF0123456789ABCDEF";
            using (var transport = new MemberTransport("[]"))
            {
                var manager = new Route4MeManagerV5(null, transport.Acquire);
                var parameters = new TeamMemberListParameters { FacilityIds = new[] { id } };
                Assert.Empty(manager.ListTeamMembers(parameters, out var error));

                Assert.Null(error);
                Assert.Equal("?facility_ids=" + id, transport.Uri.Query);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("0123456789ABCDEF0123456789ABCDE")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        public void InvalidFacilityIdsFailBeforeTransport(string id)
        {
            using (var transport = new MemberTransport("[]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var parameters = new TeamMemberListParameters
                {
                    FacilityIds = new[] { "0123456789ABCDEF0123456789ABCDEF", id }
                };

                Assert.Null(manager.ListTeamMembers(parameters, out var error));

                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        private static void AssertRequest(MemberTransport transport, string search = null, bool? driversOnly = null,
            string optimizationId = null, string[] facilityIds = null)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/team/users", transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            var expectedKeys = 1 + (search != null ? 1 : 0) + (driversOnly.HasValue ? 1 : 0) +
                (optimizationId != null ? 1 : 0) + (facilityIds != null ? 1 : 0);
            Assert.Equal(expectedKeys, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(search, query["query"]);
            Assert.Equal(driversOnly.HasValue ? (driversOnly.Value ? "true" : "false") : null, query["drivers_only"]);
            Assert.Equal(optimizationId, query["optimization_problem_id"]);
            if (search != null) Assert.Single(query.GetValues("query"));
            if (driversOnly.HasValue) Assert.Single(query.GetValues("drivers_only"));
            if (optimizationId != null) Assert.Single(query.GetValues("optimization_problem_id"));
            Assert.Equal(facilityIds, query.GetValues("facility_ids"));
            Assert.Null(query["order_by"]);
        }

        private sealed class MemberTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;

            internal MemberTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-team-member-filter.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport") return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure != null && failure.StartsWith("http", StringComparison.Ordinal)
                    ? (HttpStatusCode)int.Parse(failure.Substring(4), CultureInfo.InvariantCulture) : HttpStatusCode.OK;
                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
    }
}
