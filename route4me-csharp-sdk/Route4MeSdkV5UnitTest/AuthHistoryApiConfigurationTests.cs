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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AuthHistoryApiConfigurationTests
    {
        private const string ApiKey = "fixture-key";
        private const string ConfigurationPath = "/modules/api/v5.0/auth-history/apiconf";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesBothConfigurationObjectsAndAdditionalFields(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "{\"api_capabilities\":{\"fixture_feature\":false,\"fixture_limit\":0," +
                    "\"fixture_id\":9007199254740993,\"nested\":{\"values\":[null,0,false,{},[]]}}," +
                    "\"api_preferences\":{\"fixture_name\":\"Café 日本語\",\"fixture_date\":\"2030-01-01T10:15:30+02:00\"," +
                    "\"fixture_ratio\":0.1234567890123456789012345678,\"unset\":null},\"future\":[{\"enabled\":true}]}";
                using (var transport = new ConfigurationTransport(payload))
                {
                    var configuration = transport.Manager.GetAuthHistoryApiConfiguration(out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), configuration));
                    Assert.IsType<JObject>(configuration["api_capabilities"]);
                    Assert.IsType<JObject>(configuration["api_preferences"]);
                    Assert.False((bool)configuration["api_capabilities"]["fixture_feature"]);
                    Assert.Equal(0, (int)configuration["api_capabilities"]["fixture_limit"]);
                    Assert.Equal(9007199254740993L, (long)configuration["api_capabilities"]["fixture_id"]);
                    Assert.Equal(JTokenType.String, configuration["api_preferences"]["fixture_date"].Type);
                    Assert.Equal("Café 日本語", (string)configuration["api_preferences"]["fixture_name"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)configuration["api_preferences"]["fixture_ratio"]);
                    Assert.Equal(JTokenType.Null, configuration["api_preferences"]["unset"].Type);
                    Assert.True((bool)configuration["future"][0]["enabled"]);
                    AssertConfigurationRequest(transport);
                    Assert.True(transport.Stream.WasDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"api_capabilities\":{},\"api_preferences\":{}}")]
        [InlineData("{\"api_capabilities\":null,\"api_preferences\":null}")]
        [InlineData("{\"api_capabilities\":{\"fixture_feature\":false}}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesEmptyMissingAndNullResponses(string payload)
        {
            using (var transport = new ConfigurationTransport(payload))
            {
                var result = transport.Manager.GetAuthHistoryApiConfiguration(out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertConfigurationRequest(transport);
                Assert.True(transport.Stream.WasDisposed);
            }
        }

        [Theory]
        [InlineData("{\"api_capabilities\":]}")]
        [InlineData("[]")]
        [InlineData("false")]
        public void InvalidJsonKeepsTheExistingErrorShape(string payload)
        {
            using (var transport = new ConfigurationTransport(payload))
            {
                Assert.Null(transport.Manager.GetAuthHistoryApiConfiguration(out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertConfigurationRequest(transport);
                Assert.True(transport.Stream.WasDisposed);
            }
        }

        [Theory]
        [InlineData(401)]
        [InlineData(403)]
        [InlineData(500)]
        public void HttpFailuresKeepTheExistingGetErrorShape(int status)
        {
            using (var transport = new ConfigurationTransport("{\"fixture_error\":true}", status: status))
            {
                Assert.Null(transport.Manager.GetAuthHistoryApiConfiguration(out var error));
                Assert.False(error.Status);
                Assert.Contains(status.ToString(CultureInfo.InvariantCulture), Assert.Single(error.Messages["Error"]));
                AssertConfigurationRequest(transport);
            }
        }

        [Theory]
        [InlineData("network")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new ConfigurationTransport("{}", failure))
            {
                Assert.Null(transport.Manager.GetAuthHistoryApiConfiguration(out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "network") Assert.Contains("Fixture transport failure", message);
                AssertConfigurationRequest(transport);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingLegacyCapabilitiesKeepsItsEndpointAndTypedResponse(bool commercial)
        {
            var payload = "{\"commercial\":" + (commercial ? "true" : "false") +
                ",\"avoid\":[\"fixture-zone\"],\"LicensedModules\":[\"fixture-module\"]}";
            using (var transport = new ConfigurationTransport(payload))
            {
                var manager = new Route4MeManager(ApiKey, transport.Acquire);
                var result = manager.GetMemberCapabilities("fixture-capability-key", out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(commercial, result.Commercial);
                Assert.Equal("fixture-zone", Assert.Single(result.Avoid));
                Assert.Equal("fixture-module", Assert.Single(result.LicensedModules));
                AssertRequest(transport, "https://api.route4me.com", "/api/member/capabilities.php", 2);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("fixture-capability-key", query["ApiKey"]);
            }
        }

        [Fact]
        public void ExistingMemberSettingsKeepsItsOwnEndpointAndEnvelope()
        {
            const string payload = "{\"result\":true,\"data\":[{\"config_key\":\"FIXTURE_SETTING\",\"config_value\":false}]}";
            using (var transport = new ConfigurationTransport(payload))
            {
                var result = transport.Manager.GetMemberConfigurationSettings(null, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertRequest(transport, "https://wh.route4me.com", "/modules/api/v5.0/member-configuration-settings", 1);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertConfigurationRequest(ConfigurationTransport transport)
        {
            AssertRequest(transport, "https://wh.route4me.com", ConfigurationPath, 1);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Null(query["ApiKey"]);
            Assert.Null(query["mcs"]);
            Assert.Null(query["config_key"]);
            Assert.Null(query["organization_api_key"]);
        }

        private static void AssertRequest(ConfigurationTransport transport, string authority, string path, int queryCount)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(authority, transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.Null(transport.Authorization);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(queryCount, query.Count);
            Assert.Equal(ApiKey, query["api_key"]);
        }

        private sealed class ConfigurationTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private readonly int status;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal string Accept;
            internal string Authorization;
            internal TrackingStream Stream;

            internal ConfigurationTransport(string payload, string failure = null, int status = 200)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                Manager = new Route4MeManagerV5(ApiKey, Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-api-configuration.invalid");
            }

            private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                Authorization = request.Headers.Authorization?.ToString();
                if (failure == "network") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                Stream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage((HttpStatusCode)status) { Content = new StreamContent(Stream) };
                return Task.FromResult(response);
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly ConfigurationTransport owner;
                internal FakeHandler(ConfigurationTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool WasDisposed;
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) WasDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
