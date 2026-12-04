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
    public class OptimizationProfilesListTests
    {
        private const string ListPath = "/modules/api/v5.0/optimization-profiles";
        private const string ProfileId = "00000000-0000-0000-0000-000000000001";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void GetsTheDefaultListAndPreservesCompleteProfileRows(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string profile = "{\"optimization_profile_id\":\"" + ProfileId + "\",\"profile_name\":\"Café delivery\"," +
                    "\"is_default\":false,\"optimization_type\":\"multi\",\"driver_id\":9007199254740993," +
                    "\"vehicle_id\":null,\"multidepot_enabled\":true,\"depots\":[{\"id\":null,\"title\":\"Depot\"," +
                    "\"extra\":{\"lat\":0,\"lng\":-85.202452123456789},\"max_routes_allowed\":0}]," +
                    "\"avoidance_zones_ids\":[],\"max_weight\":0.1234567890123456789012345678," +
                    "\"created_at\":\"2026-12-03T10:15:30+02:00\",\"updated_at\":\"2026-12-04T10:15:30Z\"," +
                    "\"future_field\":{\"values\":[null,false,0,[],{},\"unchanged\"]}}";
                using (var transport = new ProfileTransport("{\"items\":[" + profile + ",null]}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var response = manager.GetOptimizationProfiles(out var error);
                    Assert.Null(error);
                    Assert.Equal(2, response.Items.Length);
                    var item = response.Items[0];
                    Assert.True(JToken.DeepEquals(ParseJson(profile), item));
                    Assert.Equal(ProfileId, (string)item["optimization_profile_id"]);
                    Assert.Equal("Café delivery", (string)item["profile_name"]);
                    Assert.False((bool)item["is_default"]);
                    Assert.Equal(9007199254740993L, (long)item["driver_id"]);
                    Assert.Equal(JTokenType.Null, item["vehicle_id"].Type);
                    Assert.Equal(-85.202452123456789m, (decimal)item["depots"][0]["extra"]["lng"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)item["max_weight"]);
                    Assert.Equal(JTokenType.String, item["created_at"].Type);
                    Assert.Equal("2026-12-03T10:15:30+02:00", (string)item["created_at"]);
                    Assert.Equal(JTokenType.String, item["updated_at"].Type);
                    Assert.Null(response.Items[1]);
                    AssertRequest(transport);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"items\":[]}")]
        [InlineData("{\"items\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        public void PreservesEmptyMissingAndNullListSemantics(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetOptimizationProfiles(out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(response);
                else if (payload.Contains("[]")) Assert.Empty(response.Items);
                else
                {
                    Assert.NotNull(response);
                    Assert.Null(response.Items);
                }
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("validation")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        [InlineData("scalar-item")]
        public void RequestAndParsingFailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "malformed" ? "{" : failure == "array" ? "[]" : failure == "scalar" ? "42" :
                failure == "scalar-item" ? "{\"items\":[42]}" : "{}";
            using (var transport = new ProfileTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetOptimizationProfiles(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "validation") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExistingProfileLookupKeepsItsIdPathAndWholeObject()
        {
            using (var transport = new ProfileTransport("{\"optimization_profile_id\":\"" + ProfileId + "\",\"profile_name\":\"Existing\"}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var profile = manager.GetOptimizationProfileById(ProfileId, out var error);
                Assert.Null(error);
                Assert.Equal(ProfileId, (string)profile["optimization_profile_id"]);
                Assert.Equal("Existing", (string)profile["profile_name"]);
                AssertRequest(transport, ListPath + "/" + ProfileId);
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

        private static void AssertRequest(ProfileTransport transport, string path = ListPath)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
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
                return new HttpClientHolder(client, "offline-optimization-profiles-list.invalid");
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
                response = new HttpResponseMessage(failure == "validation" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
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
