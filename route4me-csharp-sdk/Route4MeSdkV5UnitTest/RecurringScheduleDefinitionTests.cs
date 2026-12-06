using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RecurringScheduleDefinitionTests
    {
        private const string FixtureKey = "fixture + &?=/ 北";
        private const string Uid = "0007 /?#%雪";
        private const string Path = "/modules/api/v5.0/recurring-routes/schedules";

        [Theory]
        [InlineData("list")]
        [InlineData("create")]
        [InlineData("delete")]
        public void PreservesTheCompleteDefinitionResponse(string operation)
        {
            const string body = "{\"data\":[{\"schedule_uid\":\"0007\",\"root_member_id\":9007199254740993," +
                "\"schedule\":\"{\\\"enabled\\\":false}\",\"schedule_blacklist\":[\"2030-01-02\"]}]," +
                "\"meta\":{\"at\":\"2030-01-01T00:00:00Z\",\"ratio\":0.1234567890123456789012345678," +
                "\"extras\":[null,0,false,{},[]]}}";
            using (var transport = new DefinitionTransport(body))
            {
                var response = Invoke(transport, operation, out var error);

                Assert.Null(error);
                using (var reader = new JsonTextReader(new System.IO.StringReader(body))
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                })
                    Assert.True(JToken.DeepEquals(JToken.ReadFrom(reader), response));
                Assert.Equal(JTokenType.String, response["data"][0]["schedule"].Type);
                Assert.Equal(9007199254740993L, response["data"][0]["root_member_id"].Value<long>());
                Assert.Equal(JTokenType.String, response["meta"]["at"].Type);
                Assert.Equal(0.1234567890123456789012345678m, response["meta"]["ratio"].Value<decimal>());
                AssertWire(transport, operation, operation == "create" ? "{}" : null);
            }
        }

        [Fact]
        public void SendsDocumentedCreateFieldsAndEncodedScheduleWithoutChangingTheRequest()
        {
            var definition = new JObject
            {
                ["name"] = "  Fixture Café 北 ",
                ["root_member_id"] = 9007199254740993L,
                ["schedule_uid"] = "0007",
                ["schedule"] = "{ \"enabled\": false, \"mode\": \"daily\", \"from\": \"2030-01-01\" }",
                ["schedule_blacklist"] = new JArray("2030-01-02"),
                ["timezone"] = "UTC",
                ["advance_interval"] = 1,
                ["advance_schedule_interval_days"] = 0
            };
            var original = definition.DeepClone();
            using (var transport = new DefinitionTransport("{\"data\":[]}"))
            {
                Assert.NotNull(transport.Manager.CreateSchedule(definition, out var error));

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(original, definition));
                Assert.Null(definition.Parent);
                AssertWire(transport, "create", original.ToString(Formatting.None));
            }
        }

        [Fact]
        public void SendsExplicitEmptyCreateObjectWithNoClientDefaults()
        {
            using (var transport = new DefinitionTransport("{}"))
            {
                Assert.NotNull(transport.Manager.CreateSchedule(new JObject(), out var error));

                Assert.Null(error);
                AssertWire(transport, "create", "{}");
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData(false, "false")]
        [InlineData(true, "true")]
        public void DeletesOnlyOneEscapedUidAndSendsTheCascadeFlagOnlyWhenExplicit(bool? withRoutes, string wireValue)
        {
            using (var transport = new DefinitionTransport("{\"data\":[]}"))
            {
                var response = transport.Manager.DeleteSchedule(Uid, out var error, withRoutes);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(response["data"]));
                AssertWire(transport, "delete", cascade: wireValue);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void DeletionRequiresOneExplicitUid(string uid)
        {
            using (var transport = new DefinitionTransport("{}"))
            {
                Assert.Null(transport.Manager.DeleteSchedule(uid, out var error));

                Assert.False(error.Status);
                Assert.Contains("schedule UID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Sends);
            }
        }

        [Fact]
        public void DoesNotCreateWithoutAnExplicitDefinition()
        {
            using (var transport = new DefinitionTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateSchedule(null, out var error));

                Assert.False(error.Status);
                Assert.Contains("definition", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("list", 200, "")]
        [InlineData("create", 200, "null")]
        [InlineData("delete", 204, null)]
        public void DoesNotInventAResponseForEmptyOrNullSuccess(string operation, int status, string body)
        {
            using (var transport = new DefinitionTransport(body, status))
            {
                Assert.Null(Invoke(transport, operation, out var error));

                Assert.Null(error);
                AssertWire(transport, operation, operation == "create" ? "{}" : null);
            }
        }

        [Theory]
        [InlineData("list", 302)]
        [InlineData("create", 406)]
        [InlineData("delete", 307)]
        [InlineData("delete", 404)]
        public void ReportsAStatusErrorWithNoRedirectFallbackOrRepeat(string operation, int status)
        {
            using (var transport = new DefinitionTransport("fixture-private " + FixtureKey, status))
            {
                Assert.Null(Invoke(transport, operation, out var error));

                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Equal("Recurring schedule definition request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", Assert.Single(error.Messages["Error"]));
                AssertWire(transport, operation, operation == "create" ? "{}" : null);
            }
        }

        [Theory]
        [InlineData("list", "[]")]
        [InlineData("create", "{")]
        [InlineData("delete", "true")]
        public void ReturnsAnErrorForUnexpectedJsonInsteadOfReshapingIt(string operation, string body)
        {
            using (var transport = new DefinitionTransport(body))
            {
                Assert.Null(Invoke(transport, operation, out var error));

                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertWire(transport, operation, operation == "create" ? "{}" : null);
            }
        }

        [Fact]
        public void DoesNotAddAnApiKeyQueryWhenTheManagerHasNone()
        {
            using (var transport = new DefinitionTransport("{}", key: null))
            {
                Assert.NotNull(transport.Manager.GetSchedules(out var error));

                Assert.Null(error);
                AssertWire(transport, "list", key: null);
            }
        }

        [Theory]
        [InlineData("network", " failed.")]
        [InlineData("timeout", " was canceled or timed out.")]
        public void PostTransportFailuresAreFixedAndDoNotRepeat(string failure, string message)
        {
            using (var transport = new DefinitionTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.CreateSchedule(new JObject(), out var error));

                Assert.False(error.Status);
                Assert.Equal("Recurring schedule definition request" + message, Assert.Single(error.Messages["Error"]));
                AssertWire(transport, "create", "{}");
            }
        }

        private static JObject Invoke(DefinitionTransport transport, string operation, out ResultResponse error)
        {
            switch (operation)
            {
                case "list": return transport.Manager.GetSchedules(out error);
                case "create": return transport.Manager.CreateSchedule(new JObject(), out error);
                case "delete": return transport.Manager.DeleteSchedule(Uid, out error);
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static void AssertWire(DefinitionTransport transport, string operation, string body = null,
            string cascade = null, string key = FixtureKey)
        {
            var expectedMethod = operation == "list" ? HttpMethod.Get :
                operation == "create" ? HttpMethod.Post : HttpMethod.Delete;
            Assert.Equal(1, transport.Sends);
            Assert.Equal(expectedMethod, transport.Method);
            Assert.Equal("https://wh.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(operation == "delete" ? Path + "/0007%20%2F%3F%23%25%E9%9B%AA" : Path,
                transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.Authorization);
            Assert.Equal("application/json", transport.Accept);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Equal((key == null ? 0 : 1) + (cascade == null ? 0 : 1), query.AllKeys.Length);
            if (key != null) Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
            if (cascade != null) Assert.Equal(cascade, Assert.Single(query.GetValues("with_routes")));
            Assert.Equal(body, transport.Body);
            if (body == null) Assert.Null(transport.ContentType);
            else
            {
                Assert.Equal("application/json", transport.ContentType);
                Assert.Equal("utf-8", transport.Charset);
            }
            Assert.True(transport.HasCancellationToken);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private sealed class DefinitionTransport : HttpMessageHandler
        {
            private readonly string _response;
            private readonly int _status;
            private readonly string _failure;

            internal DefinitionTransport(string response, int status = 200, string key = FixtureKey, string failure = null)
            {
                _response = response;
                _status = status;
                _failure = failure;
                Client = new HttpClient(this, disposeHandler: false)
                {
                    BaseAddress = new Uri("https://wh.route4me.com"),
                    Timeout = TimeSpan.FromMinutes(30)
                };
                Client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                Manager = new Route4MeManagerV5(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    null, routeExportClient: Client);
            }

            internal HttpClient Client { get; }
            internal Route4MeManagerV5 Manager { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool Authorization { get; private set; }
            internal string Accept { get; private set; }
            internal string ContentType { get; private set; }
            internal string Charset { get; private set; }
            internal string Body { get; private set; }
            internal bool HasCancellationToken { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                Authorization = request.Headers.Authorization != null;
                Accept = request.Headers.Accept.ToString();
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Charset = request.Content?.Headers.ContentType?.CharSet;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                HasCancellationToken = cancellationToken.CanBeCanceled;

                if (_failure == "network") throw new HttpRequestException("fixture-private " + FixtureKey);
                if (_failure == "timeout") throw new OperationCanceledException("fixture-private " + FixtureKey);

                var response = new HttpResponseMessage((HttpStatusCode)_status);
                if (_response != null) response.Content = new StringContent(_response, Encoding.UTF8, "application/json");
                if (_status == 302 || _status == 307) response.Headers.Location = new Uri("https://example.invalid/unused");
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
