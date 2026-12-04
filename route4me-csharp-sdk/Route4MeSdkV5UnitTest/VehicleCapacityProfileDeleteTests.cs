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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleCapacityProfileDeleteTests
    {
        private const long ProfileId = 9007199254740993L;
        private const string CapacityPath = "/modules/api/v5.0/vehicle-capacity-profiles/";
        private const string ProfileJson = "{\"vehicle_capacity_profile_id\":9007199254740993," +
            "\"root_member_id\":9223372036854775806,\"name\":\"Café delivery 東\"," +
            "\"max_volume\":null,\"max_weight\":0.1234567890123456789012345678," +
            "\"max_items_number\":0,\"max_revenue\":0,\"deleted_at\":\"2026-12-04T10:15:30+02:00\"," +
            "\"created_at\":\"2026-12-01T10:15:30Z\",\"updated_at\":\"2026-12-04T11:15:30Z\"," +
            "\"max_volume_unit\":\"cu m\",\"max_weight_unit\":\"kg\"," +
            "\"future_field\":{\"values\":[null,false,0,[],{}]}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void DeletesWithoutJsonBodyAndRetainsTheCompleteResource(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new ProfileTransport(ProfileJson))
                {
                    var result = transport.Manager.DeleteVehicleCapacityProfile(ProfileId, out var error);
                    Assert.Null(error);
                    AssertDeleteRequest(transport, "9007199254740993");
                    Assert.True(JToken.DeepEquals(ParseJson(ProfileJson), result));
                    Assert.Equal(ProfileId, (long)result["vehicle_capacity_profile_id"]);
                    Assert.Equal(9223372036854775806L, (long)result["root_member_id"]);
                    Assert.Equal(JTokenType.Null, result["max_volume"].Type);
                    Assert.Equal(0, (int)result["max_items_number"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["max_weight"]);
                    Assert.Equal("cu m", (string)result["max_volume_unit"]);
                    Assert.Equal("kg", (string)result["max_weight_unit"]);
                    Assert.Equal(JTokenType.String, result["deleted_at"].Type);
                    Assert.Equal("2026-12-04T10:15:30+02:00", (string)result["deleted_at"]);
                    Assert.Null(result["status"]);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void KeepsThePreviouslyPublishedDataEnvelope()
        {
            var payload = "{\"data\":" + ProfileJson + ",\"future\":{\"status\":false}}";
            using (var transport = new ProfileTransport(payload))
            {
                var result = transport.Manager.DeleteVehicleCapacityProfile(ProfileId, out var error);
                Assert.Null(error);
                AssertDeleteRequest(transport, "9007199254740993");
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Null(result["vehicle_capacity_profile_id"]);
                Assert.Equal(ProfileId, (long)result["data"]["vehicle_capacity_profile_id"]);
                Assert.False((bool)result["future"]["status"]);
            }
        }

        [Theory]
        [InlineData(0L, "0")]
        [InlineData(-1L, "-1")]
        [InlineData(long.MinValue, "-9223372036854775808")]
        [InlineData(long.MaxValue, "9223372036854775807")]
        public void SendsInvariantIntegerIdsForApiValidation(long id, string expectedId)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
                culture.NumberFormat.NegativeSign = "negative";
                CultureInfo.CurrentCulture = culture;
                using (var transport = new ProfileTransport("{}"))
                {
                    Assert.NotNull(transport.Manager.DeleteVehicleCapacityProfile(id, out var error));
                    Assert.Null(error);
                    AssertDeleteRequest(transport, expectedId);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void DoesNotInferAStatusFromEmptyOrNullResponses(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var result = transport.Manager.DeleteVehicleCapacityProfile(42, out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertDeleteRequest(transport, "42");
            }
        }

        [Theory]
        [InlineData("validation")]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void ReturnsExistingRequestAndParsingErrors(string failure)
        {
            var payload = failure == "validation"
                ? "{\"status\":false,\"code\":406,\"messages\":{\"id\":[\"Fixture rejected\"]}}"
                : failure == "404" || failure == "406"
                    ? "{\"status\":false,\"messages\":[\"Fixture failure\"]}"
                    : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{";
            using (var transport = new ProfileTransport(payload, failure))
            {
                Assert.Null(transport.Manager.DeleteVehicleCapacityProfile(42, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["id"]));
                }
                else if (failure == "404" || failure == "406")
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                }
                AssertDeleteRequest(transport, "42");
            }
        }

        [Fact]
        public void CapacityProfileLookupRemainsAGet()
        {
            using (var transport = new ProfileTransport(ProfileJson))
            {
                var result = transport.Manager.GetVehicleCapacityProfileById(ProfileId, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(ProfileJson), result));
                AssertRequest(transport, HttpMethod.Get, CapacityPath + "9007199254740993");
                Assert.Null(transport.BodyBytes);
                Assert.Null(transport.ContentType);
            }
        }

        [Fact]
        public void ExistingVehicleProfileDeletionKeepsItsSeparateEndpoint()
        {
            using (var transport = new ProfileTransport("{}"))
            {
                transport.Manager.DeleteVehicleProfile(new VehicleProfileParameters { VehicleProfileId = 42 }, out var error);
                Assert.Null(error);
                AssertRequest(transport, HttpMethod.Delete, "/modules/api/v5.0/vehicle-profiles/42");
                Assert.Equal("application/json", transport.ContentType);
                Assert.Empty(JObject.Parse(Encoding.UTF8.GetString(transport.BodyBytes)));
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

        private static void AssertDeleteRequest(ProfileTransport transport, string id)
        {
            AssertRequest(transport, HttpMethod.Delete, CapacityPath + id);
            Assert.NotNull(transport.BodyBytes);
            Assert.Empty(transport.BodyBytes);
            Assert.Null(transport.ContentType);
        }

        private static void AssertRequest(ProfileTransport transport, HttpMethod method, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(method, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class ProfileTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal byte[] BodyBytes;
            internal string ContentType;
            internal TrackingStream ResponseStream;

            internal ProfileTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-capacity-profile-delete.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    BodyBytes = await request.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType?.MediaType;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" || failure == "validation" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK;
                response = new HttpResponseMessage(status);
                if (failure == "404" || failure == "406")
                    response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                else
                {
                    ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
                }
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

        private sealed class TrackingStream : MemoryStream
        {
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            internal bool IsDisposed;
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
