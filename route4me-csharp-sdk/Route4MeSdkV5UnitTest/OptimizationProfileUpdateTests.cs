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
    public class OptimizationProfileUpdateTests
    {
        private const string ProfileId = "00000000-0000-0000-0000-000000000001";
        private const string ProfilePath = "/modules/api/v5.0/optimization-profiles/";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SendsTheCompleteWritePayloadAndPreservesCallerOwnership(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var profile = (JObject)ParseJson(@"{
                    'profile_name':'Café & delivery','is_default':false,'optimization_type':'multi',
                    'driver_id':9007199254740993,'vehicle_id':null,'append_date_to_route_name':false,
                    'avoid_highways':false,'avoid_tolls':true,'avoidance_zones_enabled':false,'avoidance_zones_ids':[],
                    'breaks_enabled':false,'breaks_mode':null,'breaks_mode_params':[0,1],'breaks_repeats_number':0,
                    'breaks_duration':null,'multidepot_enabled':true,
                    'depots':[{'id':null,'title':'Depot','extra':{'lat':0,'lng':-85.202452123456789},'max_routes_allowed':0}],
                    'facility_id':null,'max_weight':0.1234567890123456789012345678,'max_distance':0,
                    'ignore_time_windows':false,'max_pieces':0,'mixed_fleet_is_enabled':false,
                    'mixed_fleet_vehicles_ids':[],'optimization_mode':'balance','balance_routes_number':1,
                    'prioritize_distance':0,'route_end_mode':'any','route_name':null,'enable_flexible_start_time':false,
                    'depot_local_time':0,'service_time_override_is_enabled':false,'service_time_override_duration':0,
                    'service_time_slowdown':0,'travel_time_slowdown':0,'turn_avoidance':'allow_all',
                    'use_depot_as_advanced_constraint':false,'resolve_drivers_by_skills':false,
                    'speed_cap':0,'speed_cap_unit':null,
                    'future_field':{'values':[null,false,0,[],{},'2026-12-03T10:15:30+02:00']}
                }");
                var owner = new JObject { ["profile"] = profile };
                var parent = profile.Parent;
                var before = profile.DeepClone();
                var responsePayload = (JObject)before.DeepClone();
                responsePayload["optimization_profile_id"] = ProfileId;
                responsePayload["depot_timezone"] = JValue.CreateNull();
                responsePayload["created_at"] = "2026-12-03T10:15:30+02:00";
                responsePayload["updated_at"] = "2026-12-04T10:15:30Z";
                using (var transport = new ProfileTransport(responsePayload.ToString(Formatting.None)))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var result = manager.UpdateOptimizationProfile(ProfileId, profile, out var error);
                    Assert.Null(error);
                    AssertRequest(transport, ProfileId);
                    Assert.True(JToken.DeepEquals(before, ParseJson(transport.Body)));
                    Assert.Same(parent, profile.Parent);
                    Assert.Same(profile, owner["profile"]);
                    Assert.True(JToken.DeepEquals(before, profile));
                    Assert.True(JToken.DeepEquals(responsePayload, result));
                    Assert.Equal(9007199254740993L, (long)result["driver_id"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["max_weight"]);
                    Assert.Equal(JTokenType.String, result["created_at"].Type);
                    Assert.Equal("2026-12-03T10:15:30+02:00", (string)result["created_at"]);
                    Assert.Equal(JTokenType.Null, result["depot_timezone"].Type);
                    Assert.False((bool)result["is_default"]);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t")]
        public void LeavesStringNameValidationAndOmittedSettingsToTheService(string name)
        {
            var profile = new JObject { ["profile_name"] = name };
            using (var transport = new ProfileTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.UpdateOptimizationProfile(ProfileId, profile, out var error));
                Assert.Null(error);
                AssertRequest(transport, ProfileId);
                var body = (JObject)ParseJson(transport.Body);
                Assert.Single(body.Properties());
                Assert.Equal(name, (string)body["profile_name"]);
                Assert.True(JToken.DeepEquals(body, profile));
            }
        }

        [Theory]
        [InlineData("profile /?#+%&=日本語", "profile%20%2F%3F%23%2B%25%26%3D%E6%97%A5%E6%9C%AC%E8%AA%9E")]
        [InlineData("%2e%2e", "%252e%252e")]
        [InlineData(" profile ", "%20profile%20")]
        public void EncodesTheUnchangedIdAsOnePathSegment(string id, string encodedId)
        {
            using (var transport = new ProfileTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.UpdateOptimizationProfile(id, ValidProfile(), out var error));
                Assert.Null(error);
                AssertRequest(transport, encodedId);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentIdsBeforeTransport(string id)
        {
            using (var transport = new ProfileTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateOptimizationProfile(id, ValidProfile(), out var error));
                Assert.False(error.Status);
                Assert.Contains("optimization profile ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{\"profile_name\":null}")]
        [InlineData("{\"profile_name\":42}")]
        [InlineData("{\"profile_name\":{}}")]
        [InlineData("{\"profile_name\":[]}")]
        public void RequiresTheDocumentedStringNameBeforeTransport(string payload)
        {
            using (var transport = new ProfileTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateOptimizationProfile(ProfileId,
                    payload == null ? null : (JObject)ParseJson(payload), out var error));
                Assert.False(error.Status);
                Assert.Contains("profile_name", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        public void PreservesEmptyAndNullResponses(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.UpdateOptimizationProfile(ProfileId, ValidProfile(), out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertRequest(transport, ProfileId);
            }
        }

        [Theory]
        [InlineData("not-found")]
        [InlineData("validation")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "not-found"
                ? "{\"status\":false,\"code\":404,\"messages\":[\"Fixture missing\"]}"
                : failure == "validation"
                    ? "{\"status\":false,\"code\":406,\"messages\":{\"profile_name\":[\"Fixture rejected\"]}}"
                    : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{";
            using (var transport = new ProfileTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateOptimizationProfile(ProfileId, ValidProfile(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "not-found")
                    Assert.Contains("Fixture missing", Assert.Single(error.Messages["ErrorMessageContent"]));
                else if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["profile_name"]));
                }
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                AssertRequest(transport, ProfileId);
            }
        }

        [Fact]
        public void ExistingProfileLookupRemainsAGetWithoutABody()
        {
            using (var transport = new ProfileTransport("{\"optimization_profile_id\":\"" + ProfileId + "\",\"profile_name\":\"Existing\"}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetOptimizationProfileById(ProfileId, out var error);
                Assert.Null(error);
                Assert.Equal(ProfileId, (string)result["optimization_profile_id"]);
                AssertRequest(transport, ProfileId, HttpMethod.Get);
                Assert.Null(transport.Body);
            }
        }

        private static JObject ValidProfile() => new JObject { ["profile_name"] = "Fixture" };

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(ProfileTransport transport, string encodedId, HttpMethod method = null)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(method ?? HttpMethod.Put, transport.Method);
            Assert.Equal(ProfilePath + encodedId, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            if (method != HttpMethod.Get)
            {
                Assert.Equal("application/json", transport.ContentType);
                Assert.Equal("utf-8", transport.Charset);
                Assert.NotNull(transport.Body);
            }
        }

        private sealed class ProfileTransport : HttpMessageHandler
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
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal ProfileTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-optimization-profile-update.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "not-found" ? HttpStatusCode.NotFound :
                    failure == "validation" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK;
                response = new HttpResponseMessage(status)
                {
                    Content = failure == "not-found" ? (HttpContent)new StringContent(payload) :
                        new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
