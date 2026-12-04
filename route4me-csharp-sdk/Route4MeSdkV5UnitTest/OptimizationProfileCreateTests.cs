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
    public class OptimizationProfileCreateTests
    {
        private const string ProfilePath = "/modules/api/v5.0/optimization-profiles";
        private const string ProfileId = "fixture-profile";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SendsCompleteSettingsWithoutChangingCallerOwnership(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var profile = (JObject)ParseJson(@"{
                    'profile_name':'Café & delivery 日本語','is_default':false,
                    'ignore_time_windows':false,'max_distance':0,'vehicle_id':null,
                    'driver_id':9007199254740993,'max_weight':0.1234567890123456789012345678,
                    'append_date_to_route_name':false,'breaks_enabled':false,'breaks_mode':null,
                    'breaks_mode_params':[0,1],'breaks_duration':null,'multidepot_enabled':true,
                    'depots':[{'id':null,'title':'Fixture depot','extra':{'lat':0,'lng':-85.1234567890123456789},
                               'max_routes_allowed':0}],
                    'mixed_fleet_is_enabled':false,'mixed_fleet_vehicles_ids':[],
                    'future':{'at':'2030-01-01T10:15:30+02:00','values':[null,false,0,[],{}]}
                }");
                var owner = new JObject { ["profile"] = profile };
                var parent = profile.Parent;
                var originalDepots = profile["depots"];
                var before = profile.DeepClone();
                var returned = (JObject)profile.DeepClone();
                returned["optimization_profile_id"] = ProfileId;
                returned["created_at"] = "2030-01-01T10:15:30+02:00";
                returned["depot_timezone"] = JValue.CreateNull();
                using (var transport = new ProfileTransport(returned.ToString(Formatting.None)))
                {
                    var result = transport.Manager.CreateOptimizationProfile(profile, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(before, ParseJson(transport.Body)));
                    Assert.True(JToken.DeepEquals(returned, result));
                    Assert.Same(parent, profile.Parent);
                    Assert.Same(profile, owner["profile"]);
                    Assert.Same(originalDepots, profile["depots"]);
                    Assert.True(JToken.DeepEquals(before, profile));
                    Assert.Equal(ProfileId, (string)result["optimization_profile_id"]);
                    Assert.False((bool)result["is_default"]);
                    Assert.Equal(0, (int)result["max_distance"]);
                    Assert.Equal(JTokenType.Null, result["vehicle_id"].Type);
                    Assert.Equal(9007199254740993L, (long)result["driver_id"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["max_weight"]);
                    Assert.Equal(JTokenType.String, result["created_at"].Type);
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(JTokenType.Null, result["depot_timezone"].Type);
                    AssertPostRequest(transport);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RetainsBareAndWrappedResourcesWithoutUnwrapping(bool wrapped)
        {
            const string resource = "{\"optimization_profile_id\":\"fixture-profile\",\"profile_name\":\"Fixture\",\"is_default\":false}";
            var payload = wrapped ? "{\"data\":" + resource + ",\"future\":null}" : resource;
            using (var transport = new ProfileTransport(payload))
            {
                var result = transport.Manager.CreateOptimizationProfile(ValidProfile(), out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                if (wrapped)
                {
                    Assert.Equal(ProfileId, (string)result["data"]["optimization_profile_id"]);
                    Assert.Equal(JTokenType.Null, result["future"].Type);
                    Assert.Null(result["optimization_profile_id"]);
                }
                else Assert.Null(result["data"]);
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{\"profile_name\":null}")]
        [InlineData("{\"profile_name\":42}")]
        [InlineData("{\"profile_name\":false}")]
        [InlineData("{\"profile_name\":{}}")]
        [InlineData("{\"profile_name\":[]}")]
        [InlineData("{\"profile_name\":\"\"}")]
        [InlineData("{\"profile_name\":\" \\t\\r\\n\"}")]
        public void RequiresANonemptyStringNameBeforeTransport(string payload)
        {
            using (var transport = new ProfileTransport("{}"))
            {
                var profile = payload == null ? null : (JObject)ParseJson(payload);
                Assert.Null(transport.Manager.CreateOptimizationProfile(profile, out var error));
                Assert.False(error.Status);
                Assert.Contains("profile_name", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("Fixture")]
        [InlineData("  Fixture  ")]
        [InlineData("Café 日本語")]
        public void KeepsTheSuppliedNameAndOmitsUnspecifiedSettings(string name)
        {
            var profile = new JObject { ["profile_name"] = name };
            using (var transport = new ProfileTransport("{}"))
            {
                Assert.NotNull(transport.Manager.CreateOptimizationProfile(profile, out var error));
                Assert.Null(error);
                var body = Assert.IsType<JObject>(ParseJson(transport.Body));
                Assert.Single(body.Properties());
                Assert.Equal(name, (string)body["profile_name"]);
                Assert.True(JToken.DeepEquals(profile, body));
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesEmptyAndNullResponseSemantics(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var result = transport.Manager.CreateOptimizationProfile(ValidProfile(), out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData("{\"data\":]}")]
        [InlineData("[]")]
        [InlineData("42")]
        public void InvalidJsonKeepsTheExistingErrorShape(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                Assert.Null(transport.Manager.CreateOptimizationProfile(ValidProfile(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData(406, true)]
        [InlineData(406, false)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresKeepStructuredAndRawPostErrors(int status, bool streamContent)
        {
            var payload = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"profile_name\":[\"Fixture rejected\"]}}"
                : "{\"error\":\"Fixture failure\"}";
            var profile = ValidProfile();
            var original = profile.DeepClone();
            using (var transport = new ProfileTransport(payload, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.CreateOptimizationProfile(profile, out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["profile_name"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                Assert.True(JToken.DeepEquals(original, profile));
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData("network")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new ProfileTransport("{}", failure))
            {
                Assert.Null(transport.Manager.CreateOptimizationProfile(ValidProfile(), out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "network") Assert.Contains("Fixture transport failure", message);
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData("read")]
        [InlineData("list")]
        [InlineData("update")]
        [InlineData("delete")]
        public void ExistingProfileOperationsKeepTheirDistinctContracts(string operation)
        {
            var payload = operation == "list" ? "{\"items\":[{\"optimization_profile_id\":\"fixture-profile\"}]}" :
                operation == "delete" ? "{\"status\":false}" : "{\"optimization_profile_id\":\"fixture-profile\"}";
            using (var transport = new ProfileTransport(payload))
            {
                if (operation == "read")
                {
                    var result = transport.Manager.GetOptimizationProfileById(ProfileId, out var error);
                    Assert.Null(error);
                    Assert.Equal(ProfileId, (string)result["optimization_profile_id"]);
                    Assert.Equal(HttpMethod.Get, transport.Method);
                    Assert.False(transport.HasContent);
                }
                else if (operation == "list")
                {
                    var result = transport.Manager.GetOptimizationProfiles(out var error);
                    Assert.Null(error);
                    Assert.Equal(ProfileId, (string)Assert.Single(result.Items)["optimization_profile_id"]);
                    Assert.Equal(HttpMethod.Get, transport.Method);
                    Assert.False(transport.HasContent);
                }
                else if (operation == "update")
                {
                    var profile = new JObject { ["profile_name"] = "" };
                    var result = transport.Manager.UpdateOptimizationProfile(ProfileId, profile, out var error);
                    Assert.Null(error);
                    Assert.Equal(ProfileId, (string)result["optimization_profile_id"]);
                    Assert.Equal(HttpMethod.Put, transport.Method);
                    Assert.True(JToken.DeepEquals(profile, ParseJson(transport.Body)));
                }
                else
                {
                    var result = transport.Manager.DeleteOptimizationProfile(ProfileId, out var error);
                    Assert.Null(error);
                    Assert.False(result.status);
                    Assert.Equal(HttpMethod.Delete, transport.Method);
                }
                AssertCommonRequest(transport);
                Assert.Equal(ProfilePath + (operation == "list" ? "" : "/" + ProfileId), transport.Uri.AbsolutePath);
            }
        }

        private static JObject ValidProfile() => new JObject { ["profile_name"] = "Fixture profile" };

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

        private static void AssertPostRequest(ProfileTransport transport)
        {
            AssertCommonRequest(transport);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(ProfilePath, transport.Uri.AbsolutePath);
            Assert.True(transport.HasContent);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.CharSet);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertCommonRequest(ProfileTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Null(query["profile_name"]);
        }

        private sealed class ProfileTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private readonly int status;
            private readonly bool streamContent;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasContent;
            internal string Body;
            internal string ContentType;
            internal string CharSet;
            internal string Accept;
            internal bool CanBeCanceled;

            internal ProfileTransport(string payload, string failure = null, int status = 200, bool streamContent = true)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                this.streamContent = streamContent;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-profile-create.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasContent = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                CanBeCanceled = cancellationToken.CanBeCanceled;
                if (HasContent)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType?.MediaType;
                    CharSet = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "network") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage((HttpStatusCode)status);
                if (streamContent) response.Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)));
                else response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly ProfileTransport owner;
                internal FakeHandler(ProfileTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
