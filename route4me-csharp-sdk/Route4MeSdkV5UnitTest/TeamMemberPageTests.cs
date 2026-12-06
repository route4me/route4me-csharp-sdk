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
    public class TeamMemberPageTests
    {
        private const string UsersPath = "/modules/api/v5.0/team/users";
        private const string PagePath = UsersPath + "/paginate";

        [Fact]
        public void ReturnsCompleteRowsTotalErrorsAndAdditionalFields()
        {
            const string payload = "{\"items\":[{\"member_id\":9007199254740993,\"member_first_name\":\"Café 日本語\"," +
                "\"READONLY_USER\":false,\"display_max_routes_future_days\":true,\"at\":\"2026-12-06T10:15:30+02:00\"," +
                "\"custom_data\":{\"amount\":0.1234567890123456789012345678,\"extra\":[null,{},[]]}},{\"member_id\":7}]," +
                "\"total\":9007199254740993,\"error\":[\"Fixture diagnostic\"],\"metadata\":{\"cursor\":null}}";
            using (var transport = new PageTransport(payload))
            {
                var page = transport.Manager.ListTeamMembersPaginated(null, out var error);

                Assert.Null(error);
                Assert.Equal(9007199254740993L, (long)page["total"]);
                Assert.Equal("Fixture diagnostic", (string)Assert.Single(Assert.IsType<JArray>(page["error"])));
                Assert.Equal(JTokenType.Null, page["metadata"]["cursor"].Type);
                var items = Assert.IsType<JArray>(page["items"]);
                Assert.Equal(2, items.Count);
                Assert.Equal(9007199254740993L, (long)items[0]["member_id"]);
                Assert.Equal("Café 日本語", (string)items[0]["member_first_name"]);
                Assert.False((bool)items[0]["READONLY_USER"]);
                Assert.True((bool)items[0]["display_max_routes_future_days"]);
                Assert.Equal(JTokenType.String, items[0]["at"].Type);
                Assert.Equal("2026-12-06T10:15:30+02:00", (string)items[0]["at"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)items[0]["custom_data"]["amount"]);
                Assert.Equal(JTokenType.Null, items[0]["custom_data"]["extra"][0].Type);
                Assert.Equal(7, (int)items[1]["member_id"]);
                AssertRead(transport, PagePath);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SendsDocumentedScalarFieldsAndInvariantPageNumbers(bool driversOnly)
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                culture.NumberFormat.NegativeSign = "negative";
                CultureInfo.CurrentCulture = culture;
                var options = new TeamMemberPageParameters
                {
                    Query = "fixture search +/?&=例",
                    DriversOnly = driversOnly,
                    OptimizationProblemId = "fixture%2F+# café",
                    Page = -1,
                    PerPage = 9007199254740993L
                };
                const string apiKey = "fixture /?&=+# café";
                using (var transport = new PageTransport("{\"items\":[],\"total\":0,\"error\":[]}", apiKey: apiKey))
                {
                    Assert.NotNull(transport.Manager.ListTeamMembersPaginated(options, out var error));
                    Assert.Null(error);
                    AssertRead(transport, PagePath);
                    var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                    Assert.Equal(6, query.Count);
                    Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
                    Assert.Equal(options.Query, query["query"]);
                    Assert.Equal(driversOnly ? "true" : "false", query["drivers_only"]);
                    Assert.Equal(options.OptimizationProblemId, query["optimization_problem_id"]);
                    Assert.Equal("-1", query["page"]);
                    Assert.Equal("9007199254740993", query["per_page"]);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData("", false)]
        [InlineData("fixture-key", true)]
        [InlineData("fixture-key", false)]
        public void OmitsUnsetOptionsAndMissingApiKeys(string apiKey, bool useNullOptions)
        {
            using (var transport = new PageTransport("{\"items\":[],\"total\":0,\"error\":[]}", apiKey: apiKey))
            {
                var page = transport.Manager.ListTeamMembersPaginated(
                    useNullOptions ? null : new TeamMemberPageParameters(), out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(page["items"]));
                Assert.Equal(0, (int)page["total"]);
                AssertRead(transport, PagePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
                else
                {
                    Assert.Single(query.AllKeys);
                    Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
                }
            }
        }

        [Fact]
        public void SendsOnlyExplicitEmptyFiltersAndZeroPage()
        {
            var options = new TeamMemberPageParameters { Query = "", OptimizationProblemId = "", Page = 0 };
            using (var transport = new PageTransport("{}"))
            {
                Assert.NotNull(transport.Manager.ListTeamMembersPaginated(options, out var error));
                Assert.Null(error);
                AssertRead(transport, PagePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(4, query.Count);
                Assert.Empty(query["query"]);
                Assert.Empty(query["optimization_problem_id"]);
                Assert.Equal("0", query["page"]);
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(200, " \t\r\n")]
        [InlineData(200, "null")]
        [InlineData(204, "")]
        public void ReturnsNullForEmptySuccessfulResponses(int status, string payload)
        {
            using (var transport = new PageTransport(payload, status))
            {
                Assert.Null(transport.Manager.ListTeamMembersPaginated(null, out var error));
                Assert.Null(error);
                AssertRead(transport, PagePath);
            }
        }

        [Theory]
        [InlineData(200, "{\"items\": ]}")]
        [InlineData(200, "[]")]
        [InlineData(406, "{\"message\":\"Fixture validation error\"}")]
        [InlineData(0, "")]
        public void ReturnsErrorsForHttpTransportAndInvalidJson(int status, string payload)
        {
            using (var transport = new PageTransport(payload, status))
            {
                Assert.Null(transport.Manager.ListTeamMembersPaginated(null, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertRead(transport, PagePath);
            }
        }

        [Fact]
        public void ExistingUnpaginatedListStillReturnsRowsFromItsOriginalEndpoint()
        {
            using (var transport = new PageTransport("[{\"member_id\":7,\"member_first_name\":\"Legacy\"}]"))
            {
                var members = transport.Manager.ListTeamMembers(
                    new TeamMemberListParameters { Query = "Legacy", DriversOnly = false }, out var error);

                Assert.Null(error);
                var member = Assert.Single(members);
                Assert.Equal("Legacy", (string)member["member_first_name"]);
                AssertRead(transport, UsersPath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("Legacy", query["query"]);
                Assert.Equal("false", query["drivers_only"]);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static void AssertRead(PageTransport transport, string path)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasContent);
        }

        private sealed class PageTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string payload;
            private readonly int status;
            private HttpResponseMessage response;

            internal Route4MeManagerV5 Manager { get; }
            internal string Authority { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HasContent { get; private set; }
            internal int Count { get; private set; }

            internal PageTransport(string payload, int status = 200, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.status = status;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5(apiKey, authority =>
                {
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-team-page.invalid");
                });
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasContent = request.Content != null;
                if (status == 0) throw new HttpRequestException("Fixture transport failure.");
                response = new HttpResponseMessage((HttpStatusCode)status)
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
                    client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
