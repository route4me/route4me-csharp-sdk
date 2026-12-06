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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyTeamBulkTests
    {
        private const string Key = "fixture-key +/?&#% 雪";
        private const string LegacyPath = "/modules/api/v5.0/team/bulk-insert";
        private const string CurrentPath = "/modules/api/v5.0/team/users/bulk-insert";
        private const string Receipt = "[{\"member_id\":9007199254740993,\"member_first_name\":\"Café 北\"," +
            "\"display_max_routes_future_days\":false,\"session\":null," +
            "\"future\":{\"when\":\"2026-01-02T03:04:05Z\",\"amount\":0.1234567890123456789012345678}}]";

        [Theory]
        [InlineData(null)]
        [InlineData("fail")]
        [InlineData("overwrite")]
        [InlineData("skip")]
        public void SendsPublishedQueryAndPreservesUsersAndReceipt(string conflicts)
        {
            var users = JArray.Parse("[{\"member_first_name\":\"Café 北\",\"OWNER_MEMBER_ID\":9007199254740993," +
                "\"READONLY_USER\":false,\"driving_rate\":0,\"new_member_picture\":null," +
                "\"custom_data\":{\"empty\":\"\",\"values\":[false,0,null,{},[]]}}]");
            users[0]["custom_data"]["amount"] = new JValue(0.1234567890123456789012345678m);
            var owner = new JObject { ["users"] = users };
            var parent = users.Parent;
            var row = users[0];
            var nested = row["custom_data"];
            var before = users.ToString(Formatting.None);
            using (var transport = new BulkTransport(Receipt))
            {
                var result = transport.Manager.BulkCreateTeamMembersLegacy(users, out var error, conflicts);
                Assert.Null(error);
                Assert.Single(result);
                Assert.Equal(9007199254740993L, (long)result[0]["member_id"]);
                Assert.False((bool)result[0]["display_max_routes_future_days"]);
                Assert.Equal(JTokenType.Null, result[0]["session"].Type);
                Assert.Equal(JTokenType.String, result[0]["future"]["when"].Type);
                Assert.Equal("2026-01-02T03:04:05Z", (string)result[0]["future"]["when"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result[0]["future"]["amount"]);
                Assert.Equal("{\"users\":" + before + "}", transport.Body);
                Assert.Equal(before, users.ToString(Formatting.None));
                Assert.Same(parent, users.Parent);
                Assert.Same(users, owner["users"]);
                Assert.Same(row, users[0]);
                Assert.Same(nested, row["custom_data"]);
                transport.AssertLegacyRequest(conflicts);
                Assert.False(transport.RequestStream.CanRead);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Fact]
        public void AllowsAnExplicitEmptyUsersArrayForServerValidation()
        {
            using (var transport = new BulkTransport("[]"))
            {
                Assert.Empty(transport.Manager.BulkCreateTeamMembersLegacy(new JArray(), out var error));
                Assert.Null(error);
                Assert.Equal("{\"users\":[]}", transport.Body);
                transport.AssertLegacyRequest(null);
            }
        }

        [Fact]
        public void RejectsNullUsersBeforeTransport()
        {
            using (var transport = new BulkTransport("[]"))
            {
                Assert.Null(transport.Manager.BulkCreateTeamMembersLegacy(null, out var error));
                AssertError(error, "A users array is required.");
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("Fail")]
        [InlineData("OVERWRITE")]
        [InlineData(" skip ")]
        [InlineData("skip&other=value")]
        public void RejectsUndocumentedConflictRulesBeforeTransport(string conflicts)
        {
            using (var transport = new BulkTransport("[]"))
            {
                Assert.Null(transport.Manager.BulkCreateTeamMembersLegacy(new JArray(), out var error, conflicts));
                AssertError(error, "The conflict rule must be fail, overwrite or skip.");
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredKey(string key)
        {
            using (var transport = new BulkTransport("[]", key: key))
            {
                Assert.Null(transport.Manager.BulkCreateTeamMembersLegacy(new JArray(), out var error));
                AssertError(error, "A Route4Me API key is required.");
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("fixture%26other%3Dvalue")]
        [InlineData("fixture&other=value+/?#雪")]
        public void EncodesTheKeyOnceAsOneQueryValue(string key)
        {
            using (var transport = new BulkTransport("[]", key: key))
            {
                Assert.Empty(transport.Manager.BulkCreateTeamMembersLegacy(new JArray(), out var error, "skip"));
                Assert.Null(error);
                transport.AssertLegacyRequest("skip", key);
            }
        }

        [Theory]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        [InlineData("tr-TR")]
        public void PreservesNumericAndBooleanBodyTypesAcrossCultures(string culture)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                var users = new JArray(new JObject
                {
                    ["OWNER_MEMBER_ID"] = long.MaxValue,
                    ["DriverHourlyRate"] = 0.1234567890123456789012345678m,
                    ["HIDE_VISITED_ADDRESSES"] = false,
                    ["custom_data"] = new JArray(0, false, null, "")
                });
                using (var transport = new BulkTransport("[]"))
                {
                    Assert.Empty(transport.Manager.BulkCreateTeamMembersLegacy(users, out var error, "fail"));
                    Assert.Null(error);
                    Assert.Equal("{\"users\":" + users.ToString(Formatting.None) + "}", transport.Body);
                    Assert.Contains("0.1234567890123456789012345678", transport.Body);
                    Assert.Contains("9223372036854775807", transport.Body);
                    transport.AssertLegacyRequest("fail");
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("null")]
        public void KeepsEmptyAndNullResponsesWithoutInventingAReceipt(string body)
        {
            using (var transport = new BulkTransport(body))
            {
                Assert.Null(transport.Manager.BulkCreateTeamMembersLegacy(new JArray(), out var error));
                Assert.Null(error);
                transport.AssertLegacyRequest(null);
                Assert.False(transport.RequestStream.CanRead);
                if (transport.ResponseContent != null) Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("false")]
        [InlineData("\"fixture-private\"")]
        [InlineData("[{\"fixture-private\":]}]")]
        public void InvalidArrayResponsesHaveFixedErrors(string body)
        {
            using (var transport = new BulkTransport(body))
            {
                Assert.Null(transport.Manager.BulkCreateTeamMembersLegacy(new JArray(), out var error));
                AssertError(error, "Legacy team bulk creation response was not a JSON array.");
                transport.AssertLegacyRequest(null);
                Assert.False(transport.RequestStream.CanRead);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData(201)]
        [InlineData(202)]
        [InlineData(204)]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(406)]
        [InlineData(500)]
        public void Non200ResponsesHaveFixedErrorsWithoutRetryOrFallback(int status)
        {
            using (var transport = new BulkTransport("{\"fixture-private\":true}", status))
            {
                Assert.Null(transport.Manager.BulkCreateTeamMembersLegacy(new JArray(), out var error, "skip"));
                AssertError(error, "Legacy team bulk creation request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").");
                Assert.Equal(status, error.Code);
                transport.AssertLegacyRequest("skip");
                Assert.False(transport.RequestStream.CanRead);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("network", "Legacy team bulk creation request failed.")]
        [InlineData("timeout", "Legacy team bulk creation request was canceled or timed out.")]
        public void TransportFailuresHaveFixedErrorsAndDisposeTheRequest(string failure, string message)
        {
            using (var transport = new BulkTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.BulkCreateTeamMembersLegacy(new JArray(), out var error));
                AssertError(error, message);
                transport.AssertLegacyRequest(null);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallingContext()
        {
            using (var transport = new BulkTransport(Receipt, asynchronous: true))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var result = transport.Manager.BulkCreateTeamMembersLegacy(new JArray(), out var error, "fail");
                        return Tuple.Create(result, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(previous); }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.Single(task.Result.Item1);
                Assert.Null(task.Result.Item2);
                transport.AssertLegacyRequest("fail");
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Fact]
        public void ExistingTypedBulkCreateRetainsItsEndpointValidationAndResult()
        {
            using (var transport = new BulkTransport("{\"status\":true,\"code\":200}", key: "fixture-key"))
            {
                var user = new TeamRequest
                {
                    MemberFirstName = "Fixture",
                    MemberLastName = "Member",
                    MemberEmail = "fixture@example.invalid",
                    MemberType = "SUB_ACCOUNT_DRIVER",
                    OwnerMemberId = 42
                };
                Assert.Null(transport.Manager.BulkCreateTeamMembers(new[] { user }, out var invalid));
                Assert.Contains("Member password is empty", Assert.Single(invalid.Messages["Error"]));
                Assert.Equal(0, transport.Sends);
                user.NewPassword = "fixture-only";
                var result = transport.Manager.BulkCreateTeamMembers(new[] { user }, out var error);
                Assert.Null(error);
                Assert.True(result.Status);
                Assert.Equal(200, result.Code);
                Assert.Equal(LegacyPath, transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal(1, transport.Sends);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
                Assert.Single(query.AllKeys);
                Assert.Equal("fixture-key", query["api_key"]);
                var body = JObject.Parse(transport.Body);
                Assert.Null(body["conflicts"]);
                Assert.Single((JArray)body["users"]);
                Assert.Equal("fixture-only", (string)body["users"][0]["new_password"]);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("fail")]
        [InlineData("overwrite")]
        [InlineData("skip")]
        public void CurrentRawBulkCreateRetainsItsDistinctBodyEndpoint(string conflicts)
        {
            var body = new JObject { ["users"] = new JArray(), ["conflicts"] = conflicts };
            using (var transport = new BulkTransport("[]", key: "fixture-key"))
            {
                var result = transport.Manager.BulkCreateTeamMembersRaw(body, out var error);
                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result));
                Assert.Equal(CurrentPath, transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal(1, transport.Sends);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
                Assert.Single(query.AllKeys);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(body.ToString(Formatting.None), transport.Body);
            }
        }

        private static void AssertError(ResultResponse error, string message)
        {
            Assert.NotNull(error);
            Assert.False(error.Status);
            Assert.Single(error.Messages);
            Assert.Equal(message, Assert.Single(error.Messages["Error"]));
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class ObservedContent : StreamContent
        {
            internal ObservedContent(string body) : base(new MemoryStream(Encoding.UTF8.GetBytes(body))) { }
            internal bool Disposed { get; private set; }
            protected override void Dispose(bool disposing)
            {
                if (disposing) Disposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class BulkTransport : HttpMessageHandler
        {
            private readonly string _body;
            private readonly int _status;
            private readonly string _failure;
            private readonly bool _asynchronous;
            private bool _disposed;
            private HttpResponseMessage _response;

            internal BulkTransport(string body, int status = 200, string key = Key,
                string failure = null, bool asynchronous = false)
            {
                _body = body;
                _status = status;
                _failure = failure;
                _asynchronous = asynchronous;
                Client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Manager = new Route4MeManagerV5(key,
                    _ => new HttpClientHolder(Client, "https://wh.route4me.com"), null, routeExportClient: Client);
            }

            internal Route4MeManagerV5 Manager { get; }
            internal HttpClient Client { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Body { get; private set; }
            internal string ContentType { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool CanCancel { get; private set; }
            internal Stream RequestStream { get; private set; }
            internal ObservedContent ResponseContent { get; private set; }

            internal void AssertLegacyRequest(string conflicts, string key = Key)
            {
                Assert.Equal(1, Sends);
                Assert.Equal(HttpMethod.Post, Method);
                Assert.Equal("https://wh.route4me.com", Uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal(LegacyPath, Uri.AbsolutePath);
                Assert.Empty(Uri.Fragment);
                Assert.Equal("application/json; charset=utf-8", ContentType);
                Assert.Equal("application/json", Accept);
                Assert.False(HasCookie);
                Assert.False(HasAuthorization);
                Assert.True(CanCancel);
                Assert.Equal(TimeSpan.FromMinutes(30), Client.Timeout);
                var query = HttpUtility.ParseQueryString(Uri.Query, Encoding.UTF8);
                Assert.Equal(conflicts == null ? 1 : 2, query.Count);
                Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
                if (conflicts == null) Assert.Null(query["conflicts"]);
                else Assert.Equal(conflicts, Assert.Single(query.GetValues("conflicts")));
                Assert.Null(JObject.Parse(Body)["conflicts"]);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                ContentType = request.Content.Headers.ContentType.ToString();
                Accept = request.Headers.Accept.ToString();
                HasCookie = request.Headers.Contains("Cookie");
                HasAuthorization = request.Headers.Authorization != null;
                CanCancel = cancellationToken.CanBeCanceled;
                if (_asynchronous) await Task.Yield();
                if (_failure == "network") throw new HttpRequestException("fixture-private-exception");
                if (_failure == "timeout") throw new OperationCanceledException("fixture-private-exception");
                _response = new HttpResponseMessage((HttpStatusCode)_status)
                {
                    RequestMessage = request,
                    ReasonPhrase = "fixture-private-reason"
                };
                if (_body != null) _response.Content = ResponseContent = new ObservedContent(_body);
                if (_status == 302 || _status == 307)
                    _response.Headers.Location = new Uri("https://example.invalid/not-followed");
                return _response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !_disposed)
                {
                    _disposed = true;
                    _response?.Dispose();
                    Client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
