using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaReportSettingsTests
    {
        private const string Key = "fixture key/? +&#% 雪";
        private const string UserId = "009007199254740993 /? +&#% 雪";
        private const string ResponseJson = " { \"settings_id\": \"example\", \"settings\": {\"stop_cost\": 0}," +
            " \"extra\": [9007199254740993, 0.1234567890123456789012345678, 4e250, \"2030-01-02T03:04:05Z\"] } \n";

        [Theory]
        [InlineData("GET", 200, ResponseJson)]
        [InlineData("DELETE", 200, " { \"message\": \"deleted\", \"extra\": null } ")]
        [InlineData("GET", 204, null)]
        [InlineData("DELETE", 204, null)]
        public void ReadsOrDeletesOneUsersSettingsWithABodylessRequest(string method, int status, string body)
        {
            using (var transport = new ReportTransport((HttpStatusCode)status, body))
            {
                var result = Call(transport.Manager, method, out var error);

                Assert.Empty(error);
                Assert.Equal((HttpStatusCode)status, result.StatusCode);
                Assert.Equal(body ?? string.Empty, result.RawBody);
                AssertRequest(transport, method, UserId);
                Assert.Null(transport.Body);
                Assert.Null(transport.ContentType);
                if (body != null) Assert.True(transport.ResponseContentDisposed);
            }
        }

        [Fact]
        public void CreatesReportSettingsWithThePublishedJsonFieldsAndReturnsTheCompleteBody()
        {
            const string description = "Fixture report + 雪";
            var settings = new JObject
            {
                ["stop_cost"] = 0,
                ["fuel_cost"] = 0.1234567890123456789012345678m,
                ["future"] = new JArray(false, 9007199254740993L, "2030-01-02T03:04:05Z")
            };
            using (var transport = new ReportTransport(HttpStatusCode.Created, ResponseJson))
            {
                var result = transport.Manager.CreateOaReportSettings(UserId, description, settings, out var error);

                Assert.Empty(error);
                Assert.Equal(HttpStatusCode.Created, result.StatusCode);
                Assert.Equal(ResponseJson, result.RawBody);
                AssertRequest(transport, "POST", null);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(3, body.Count);
                Assert.Equal(UserId, (string)body["user_id"]);
                Assert.Equal(description, (string)body["description"]);
                Assert.Contains("0.1234567890123456789012345678", transport.Body);
                Assert.Contains("9007199254740993", transport.Body);
                Assert.Contains("2030-01-02T03:04:05Z", transport.Body);
                Assert.Equal(0, (int)body["settings"]["stop_cost"]);
                Assert.Null(settings.Parent);
                Assert.Equal("application/json", transport.ContentType);
                Assert.True(transport.ResponseContentDisposed);
            }
        }

        [Theory]
        [InlineData(null, null, false, "{}")]
        [InlineData(null, "", true, "{\"description\":\"\",\"settings\":{}}")]
        [InlineData("", null, false, "{\"user_id\":\"\"}")]
        public void PreservesOmittedFieldsEmptyStringsAndAnEmptySettingsObject(string userId, string description,
            bool supplySettings, string expected)
        {
            using (var transport = new ReportTransport(HttpStatusCode.Created, ResponseJson))
            {
                Assert.NotNull(transport.Manager.CreateOaReportSettings(userId, description,
                    supplySettings ? new JObject() : null, out var error));

                Assert.Empty(error);
                AssertRequest(transport, "POST", null);
                Assert.Equal(expected, transport.Body);
                Assert.Equal("application/json", transport.ContentType);
            }
        }

        [Theory]
        [InlineData("POST", 307)]
        [InlineData("GET", 404)]
        [InlineData("DELETE", 403)]
        public void ReturnsStatusOnlyForUnsuccessfulResponses(string method, int status)
        {
            using (var transport = new ReportTransport((HttpStatusCode)status, "fixture-private " + Key))
            {
                Assert.Null(Call(transport.Manager, method, out var error));
                Assert.Equal("OA report settings request failed (HTTP " + status + ").", error);
                AssertRequest(transport, method, method == "POST" ? null : UserId);
                Assert.True(transport.ResponseContentDisposed);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAUserIdForBodylessCalls(string userId)
        {
            using (var transport = new ReportTransport(HttpStatusCode.OK, ResponseJson))
            {
                Assert.Null(transport.Manager.GetOaReportSettings(userId, out var getError));
                Assert.Null(transport.Manager.DeleteOaReportSettings(userId, out var deleteError));
                Assert.Equal("An OA report user ID is required.", getError);
                Assert.Equal(getError, deleteError);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAnApiKeyForAllMethods(string key)
        {
            using (var transport = new ReportTransport(HttpStatusCode.OK, ResponseJson, key: key))
            {
                Assert.Null(Call(transport.Manager, "GET", out var getError));
                Assert.Null(Call(transport.Manager, "POST", out var createError));
                Assert.Null(Call(transport.Manager, "DELETE", out var deleteError));
                Assert.Equal("A Route4Me API key is required.", getError);
                Assert.Equal(getError, createError);
                Assert.Equal(getError, deleteError);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false, "OA report settings request failed.")]
        [InlineData(true, "OA report settings request was canceled or timed out.")]
        public void ReportsFixedErrorsForTransportFailureOrCancellation(bool canceled, string expected)
        {
            using (var transport = new ReportTransport(HttpStatusCode.OK, null, failure: canceled ? "canceled" : "network"))
            {
                Assert.Null(Call(transport.Manager, "GET", out var error));
                Assert.Equal(expected, error);
                AssertRequest(transport, "GET", UserId);
            }
        }

        private static OaReportSettingsResponse Call(Route4MeManager manager, string method, out string error)
        {
            switch (method)
            {
                case "GET": return manager.GetOaReportSettings(UserId, out error);
                case "POST": return manager.CreateOaReportSettings(UserId, "Test", new JObject(), out error);
                case "DELETE": return manager.DeleteOaReportSettings(UserId, out error);
                default: throw new ArgumentException("Unknown fixture method.", nameof(method));
            }
        }

        private static void AssertRequest(ReportTransport transport, string method, string userId)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(method, transport.Method.Method);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api/v1/report/settings", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Equal(userId == null ? 1 : 2, query.Count);
            Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
            if (userId == null)
                Assert.Null(query["user_id"]);
            else
                Assert.Equal(userId, Assert.Single(query.GetValues("user_id")));
        }

        private sealed class ReportTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly HttpStatusCode status;
            private readonly string responseBody;
            private readonly string failure;

            internal ReportTransport(HttpStatusCode status, string responseBody, string key = Key, string failure = null)
            {
                this.status = status;
                this.responseBody = responseBody;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."), client);
            }

            internal Route4MeManager Manager { get; }
            internal int Calls { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal string ContentType { get; private set; }
            internal string Body { get; private set; }
            internal bool ResponseContentDisposed { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                ContentType = request.Content?.Headers.ContentType?.ToString();
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (failure == "network")
                    throw new HttpRequestException("fixture-private " + Uri.Query);
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);

                var response = new HttpResponseMessage(status);
                if (responseBody != null)
                    response.Content = new TrackedContent(responseBody, () => ResponseContentDisposed = true);
                if (status == HttpStatusCode.TemporaryRedirect)
                    response.Headers.Location = new Uri("https://example.invalid/");
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class TrackedContent : StringContent
        {
            private readonly Action onDispose;

            internal TrackedContent(string body, Action onDispose) : base(body, Encoding.UTF8, "application/json")
            {
                this.onDispose = onDispose;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) onDispose();
                base.Dispose(disposing);
            }
        }
    }
}
