using System;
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
    public class MemberConfigurationSettingsV5Tests
    {
        private const string SettingsPath = "/modules/api/v5.0/member-configuration-settings";

        [Theory]
        [InlineData("status", "success", "result")]
        [InlineData("result", "string", "status")]
        public void PreservesBothPublishedEnvelopesWithoutAliasingFields(string field, string value, string absent)
        {
            var payload = "{\"" + field + "\":\"" + value + "\",\"data\":[{" +
                "\"member_id\":9007199254740993,\"config_key\":\"FIXTURE_SETTING\",\"config_value\":\"fixture value\"," +
                "\"is_hidden_value\":false,\"can_unhide_value\":true}]}";
            using (var transport = new SettingsTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var settings = manager.GetMemberConfigurationSettings(null, out var error);
                Assert.Null(error);
                Assert.Equal(value, (string)settings[field]);
                Assert.Null(settings[absent]);
                Assert.Equal(2, settings.Count);
                var row = Assert.Single(Assert.IsType<JArray>(settings["data"]));
                Assert.Equal(9007199254740993L, row["member_id"].Value<long>());
                Assert.Equal("FIXTURE_SETTING", (string)row["config_key"]);
                Assert.Equal("fixture value", (string)row["config_value"]);
                Assert.False(row["is_hidden_value"].Value<bool>());
                Assert.True(row["can_unhide_value"].Value<bool>());
                AssertRequest(transport);
                Assert.Equal(1, HttpUtility.ParseQueryString(transport.Uri.Query).Count);
            }
        }

        [Fact]
        public void RetainsDistinctStatusAndResultAlongWithDatesNullsAndAdditionalValues()
        {
            const string payload = "{\"status\":\"success\",\"result\":\"OK\",\"data\":[{" +
                "\"member_id\":0,\"config_key\":\"FIXTURE_DATE\",\"config_value\":\"2026-12-03T10:15:30+02:00\"," +
                "\"is_hidden_value\":true,\"can_unhide_value\":false},null]," +
                "\"future\":{\"precise\":0.1234567890123456789012345678,\"values\":[null,false,0,[],{}]}}";
            using (var transport = new SettingsTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var settings = manager.GetMemberConfigurationSettings(null, out var error);
                Assert.Null(error);
                Assert.Equal("success", (string)settings["status"]);
                Assert.Equal("OK", (string)settings["result"]);
                Assert.Equal(2, ((JArray)settings["data"]).Count);
                Assert.Equal(0L, settings["data"][0]["member_id"].Value<long>());
                Assert.Equal(JTokenType.String, settings["data"][0]["config_value"].Type);
                Assert.Equal("2026-12-03T10:15:30+02:00", (string)settings["data"][0]["config_value"]);
                Assert.True(settings["data"][0]["is_hidden_value"].Value<bool>());
                Assert.False(settings["data"][0]["can_unhide_value"].Value<bool>());
                Assert.Equal(JTokenType.Null, settings["data"][1].Type);
                Assert.Equal(0.1234567890123456789012345678m, settings["future"]["precise"].Value<decimal>());
                var values = Assert.IsType<JArray>(settings["future"]["values"]);
                Assert.Equal(5, values.Count);
                Assert.Equal(JTokenType.Null, values[0].Type);
                Assert.False(values[1].Value<bool>());
                Assert.Equal(0, values[2].Value<int>());
                Assert.Empty(Assert.IsType<JArray>(values[3]));
                Assert.Empty(Assert.IsType<JObject>(values[4]));
                AssertRequest(transport);
            }
        }

        [Fact]
        public void SendsOnlyTheDocumentedFiltersAndDoesNotMutateOptions()
        {
            const string mcs = "fixture /?#+%&=日本語";
            var configKey = new string('k', 64);
            var options = new MemberConfigurationSettingsOptions { Mcs = mcs, ConfigKey = configKey };
            using (var transport = new SettingsTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetMemberConfigurationSettings(options, out var error));
                Assert.Null(error);
                AssertRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal(mcs, query["mcs"]);
                Assert.Equal(configKey, query["config_key"]);
                Assert.Equal(mcs, options.Mcs);
                Assert.Equal(configKey, options.ConfigKey);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void EachFilterCanBeSuppliedIndependently(bool mcsOnly)
        {
            var options = mcsOnly
                ? new MemberConfigurationSettingsOptions { Mcs = "fixture" }
                : new MemberConfigurationSettingsOptions { ConfigKey = "FIXTURE_SETTING" };
            using (var transport = new SettingsTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetMemberConfigurationSettings(options, out var error));
                Assert.Null(error);
                AssertRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal(mcsOnly ? "fixture" : "FIXTURE_SETTING", query[mcsOnly ? "mcs" : "config_key"]);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NullOptionsAndUnsetFiltersUseOnlyTheClientApiKey(bool nullOptions)
        {
            using (var transport = new SettingsTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetMemberConfigurationSettings(nullOptions ? null : new MemberConfigurationSettingsOptions(), out var error));
                Assert.Null(error);
                AssertRequest(transport);
                Assert.Equal(1, HttpUtility.ParseQueryString(transport.Uri.Query).Count);
            }
        }

        [Fact]
        public void ExplicitEmptyFiltersRemainSuppliedForApiValidation()
        {
            using (var transport = new SettingsTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetMemberConfigurationSettings(new MemberConfigurationSettingsOptions
                {
                    Mcs = "", ConfigKey = ""
                }, out var error));
                Assert.Null(error);
                AssertRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal(string.Empty, query["mcs"]);
                Assert.Equal(string.Empty, query["config_key"]);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        public void PreservesEmptyMissingAndNullResponses(string payload)
        {
            using (var transport = new SettingsTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var settings = manager.GetMemberConfigurationSettings(null, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(settings);
                else if (payload == "{}") Assert.Empty(Assert.IsType<JObject>(settings));
                else if (payload == "{\"data\":[]}") Assert.Empty(Assert.IsType<JArray>(settings["data"]));
                else Assert.Equal(JTokenType.Null, settings["data"].Type);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("bad-request", 400)]
        [InlineData("validation", 406)]
        [InlineData("server-error", 500)]
        [InlineData("transport", 200)]
        [InlineData("canceled", 200)]
        [InlineData("malformed", 200)]
        [InlineData("array", 200)]
        [InlineData("scalar", 200)]
        public void RequestAndParsingFailuresKeepTheExistingErrorShape(string failure, int status)
        {
            var payload = failure == "malformed" ? "{" : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{}";
            using (var transport = new SettingsTransport(payload, failure, (HttpStatusCode)status))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetMemberConfigurationSettings(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (status != 200) Assert.Contains(status.ToString(), message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExistingV4ConfigurationLookupKeepsItsEndpointAndTypedResponse()
        {
            using (var transport = new SettingsTransport("{\"result\":\"OK\",\"data\":[]}"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var result = manager.GetConfigurationData(new Route4MeSDK.QueryTypes.MemberConfigurationParameters
                {
                    ConfigKey = "FIXTURE_SETTING"
                }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal("OK", result.Result);
                Assert.Empty(result.Data);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api.v4/configuration-settings.php", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("FIXTURE_SETTING", query["config_key"]);
                Assert.Null(transport.Body);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingV4ConfigurationListReadsAllSettingsWithoutAKeyFilter(bool supplyEmptyOptions)
        {
            const string payload = "{\"result\":\"OK\",\"data\":[{\"member_id\":5," +
                "\"config_key\":\"FIXTURE_DISPLAY_OPTION\",\"config_value\":\"Fixture\"}]}";
            using (var transport = new SettingsTransport(payload))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var parameters = supplyEmptyOptions ? new Route4MeSDK.QueryTypes.MemberConfigurationParameters() : null;
                var result = manager.GetConfigurationData(parameters, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal("OK", result.Result);
                var setting = Assert.Single(result.Data);
                Assert.Equal(5, setting.MemberId);
                Assert.Equal("FIXTURE_DISPLAY_OPTION", setting.ConfigKey);
                Assert.Equal("Fixture", setting.ConfigValue);
                AssertV4UnfilteredRequest(transport, HttpMethod.Get);
                Assert.Null(transport.Body);
            }
        }

        [Theory]
        [InlineData("Fixture & Café")]
        [InlineData("")]
        public void ExistingV4ConfigurationUpdatePutsTheKeyAndValueInTheJsonBody(string value)
        {
            using (var transport = new SettingsTransport("{\"result\":\"OK\",\"affected\":1}"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var result = manager.UpdateConfigurationKey(new Route4MeSDK.QueryTypes.MemberConfigurationParameters
                {
                    ConfigKey = "FIXTURE_DISPLAY_OPTION",
                    ConfigValue = value
                }, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal("OK", result.Result);
                Assert.Equal(1, result.Affected);
                AssertV4UnfilteredRequest(transport, HttpMethod.Put);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(2, body.Count);
                Assert.Equal("FIXTURE_DISPLAY_OPTION", body["config_key"].Value<string>());
                Assert.Equal(value, body["config_value"].Value<string>());
            }
        }

        private static void AssertV4UnfilteredRequest(SettingsTransport transport, HttpMethod method)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(method, transport.Method);
            Assert.Equal("/api.v4/configuration-settings.php", transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private static void AssertRequest(SettingsTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(SettingsPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Null(query["organization_api_key"]);
            Assert.Null(query["member_id"]);
            Assert.Null(transport.Authorization);
            Assert.Null(transport.Body);
        }

        private sealed class SettingsTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly HttpStatusCode status;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Authorization;
            internal string Body;

            internal SettingsTransport(string payload, string failure = null, HttpStatusCode status = HttpStatusCode.OK)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-member-configuration.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Authorization = request.Headers.Authorization?.ToString();
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return response;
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
