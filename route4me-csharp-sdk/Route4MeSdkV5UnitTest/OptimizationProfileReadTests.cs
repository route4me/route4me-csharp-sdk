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
    public class OptimizationProfileReadTests
    {
        private const string ProfileId = "00000000-0000-0000-0000-000000000001";
        private const string ProfilePath = "/modules/api/v5.0/optimization-profiles/";
        private const string BareProfile = "{\"optimization_profile_id\":\"" + ProfileId + "\"," +
            "\"profile_name\":\"Café deliveries\",\"is_default\":false,\"optimization_type\":\"multi\"," +
            "\"driver_id\":9007199254740993,\"vehicle_id\":null,\"depot_timezone\":null," +
            "\"multidepot_enabled\":true,\"depots\":[{\"id\":null,\"title\":\"Depot east\"," +
            "\"extra\":{\"lat\":0,\"lng\":-85.202452123456789},\"max_routes_allowed\":0}]," +
            "\"avoidance_zones_enabled\":false,\"avoidance_zones_ids\":[],\"max_weight\":0.1234567890123456789012345678," +
            "\"created_at\":\"2026-12-03T10:15:30+02:00\",\"updated_at\":\"2026-12-04T10:15:30Z\"," +
            "\"future_field\":{\"values\":[null,false,0,[],{},\"unchanged\"]}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesTheDocumentedBareResourceAndNestedValues(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new ProfileTransport(BareProfile))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var profile = manager.GetOptimizationProfileById(ProfileId, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(BareProfile), profile));
                    Assert.Equal("Café deliveries", profile["profile_name"].Value<string>());
                    Assert.False(profile["is_default"].Value<bool>());
                    Assert.Equal(9007199254740993L, profile["driver_id"].Value<long>());
                    Assert.Equal(JTokenType.Null, profile["vehicle_id"].Type);
                    Assert.Equal(JTokenType.Null, profile["depot_timezone"].Type);
                    Assert.Equal(JTokenType.String, profile["created_at"].Type);
                    Assert.Equal("2026-12-03T10:15:30+02:00", profile["created_at"].Value<string>());
                    Assert.Equal(0m, profile["depots"][0]["extra"]["lat"].Value<decimal>());
                    Assert.Equal(-85.202452123456789m, profile["depots"][0]["extra"]["lng"].Value<decimal>());
                    Assert.Equal(0.1234567890123456789012345678m, profile["max_weight"].Value<decimal>());
                    Assert.Null(profile["data"]);
                    AssertRequest(transport, ProfileId);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void PreservesAnExistingDataEnvelopeWithoutUnwrappingIt()
        {
            var payload = "{\"data\":" + BareProfile + ",\"status\":true,\"future_envelope_field\":null}";
            using (var transport = new ProfileTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetOptimizationProfileById(ProfileId, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), response));
                Assert.Equal(ProfileId, response["data"]["optimization_profile_id"].Value<string>());
                Assert.Equal(JTokenType.String, response["data"]["updated_at"].Type);
                Assert.True(response["status"].Value<bool>());
                Assert.Equal(JTokenType.Null, response["future_envelope_field"].Type);
                Assert.Null(response["optimization_profile_id"]);
                AssertRequest(transport, ProfileId);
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
                Assert.NotNull(manager.GetOptimizationProfileById(id, out var error));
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
                Assert.Null(manager.GetOptimizationProfileById(id, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("optimization profile ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        public void EmptyAndNullObjectsArePreserved(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetOptimizationProfileById(ProfileId, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(response);
                else Assert.Empty(response);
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
        public void RequestAndParsingFailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "malformed" ? "{" : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{}";
            using (var transport = new ProfileTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetOptimizationProfileById(ProfileId, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "not-found") Assert.Contains("404", message);
                if (failure == "validation") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, ProfileId);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(ProfileTransport transport, string encodedId)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(ProfilePath + encodedId, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.False(transport.HasBody);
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
            internal bool HasBody;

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
                return new HttpClientHolder(client, "offline-optimization-profile.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "not-found" ? HttpStatusCode.NotFound :
                    failure == "validation" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK;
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
