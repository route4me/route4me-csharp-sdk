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
    public class VehicleCapacityProfileReadTests
    {
        private const long ProfileId = 9007199254740993L;
        private const string CapacityPath = "/modules/api/v5.0/vehicle-capacity-profiles/";
        private const string ProfileJson = "{\"vehicle_capacity_profile_id\":9007199254740993," +
            "\"root_member_id\":9223372036854775806,\"name\":\"Café delivery 東\"," +
            "\"max_volume\":null,\"max_weight\":0.1234567890123456789012345678," +
            "\"max_items_number\":0,\"max_revenue\":0,\"deleted_at\":null," +
            "\"created_at\":\"2026-12-04T10:15:30+02:00\",\"updated_at\":\"2026-12-04T11:15:30Z\"," +
            "\"max_volume_unit\":\"cu m\",\"max_weight_unit\":\"kg\"," +
            "\"future_field\":{\"values\":[null,false,0,[],{}]}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void ReadsTheCompleteBareResourceInAnyCallerCulture(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new ProfileTransport(ProfileJson))
                {
                    var result = transport.Manager.GetVehicleCapacityProfileById(ProfileId, out var error);
                    Assert.Null(error);
                    AssertRequest(transport, CapacityPath + "9007199254740993");
                    Assert.True(JToken.DeepEquals(ParseJson(ProfileJson), result));
                    Assert.Equal(ProfileId, (long)result["vehicle_capacity_profile_id"]);
                    Assert.Equal(9223372036854775806L, (long)result["root_member_id"]);
                    Assert.Equal(JTokenType.Null, result["max_volume"].Type);
                    Assert.Equal(JTokenType.Null, result["deleted_at"].Type);
                    Assert.Equal(0, (int)result["max_items_number"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["max_weight"]);
                    Assert.Equal("cu m", (string)result["max_volume_unit"]);
                    Assert.Equal("kg", (string)result["max_weight_unit"]);
                    Assert.Equal(JTokenType.String, result["created_at"].Type);
                    Assert.Equal("2026-12-04T10:15:30+02:00", (string)result["created_at"]);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void RetainsThePreviouslyPublishedDataEnvelope()
        {
            var payload = "{\"data\":" + ProfileJson + ",\"meta\":{\"future\":\"2026-12-04T11:15:30Z\"}}";
            using (var transport = new ProfileTransport(payload))
            {
                var result = transport.Manager.GetVehicleCapacityProfileById(ProfileId, out var error);
                Assert.Null(error);
                AssertRequest(transport, CapacityPath + "9007199254740993");
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Null(result["vehicle_capacity_profile_id"]);
                Assert.Equal(ProfileId, (long)result["data"]["vehicle_capacity_profile_id"]);
                Assert.Equal(JTokenType.String, result["meta"]["future"].Type);
            }
        }

        [Theory]
        [InlineData(0L, "0")]
        [InlineData(-1L, "-1")]
        [InlineData(long.MinValue, "-9223372036854775808")]
        [InlineData(long.MaxValue, "9223372036854775807")]
        public void SendsTheInvariantIntegerIdForApiValidation(long id, string expectedId)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
                culture.NumberFormat.NegativeSign = "negative";
                CultureInfo.CurrentCulture = culture;
                using (var transport = new ProfileTransport("{}"))
                {
                    Assert.NotNull(transport.Manager.GetVehicleCapacityProfileById(id, out var error));
                    Assert.Null(error);
                    AssertRequest(transport, CapacityPath + expectedId);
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
        public void PreservesEmptyAndNullResponses(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var result = transport.Manager.GetVehicleCapacityProfileById(42, out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertRequest(transport, CapacityPath + "42");
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void ReturnsTheExistingGetAndParsingErrors(string failure)
        {
            var payload = failure == "array" ? "[]" : failure == "scalar" ? "42" : "{";
            using (var transport = new ProfileTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetVehicleCapacityProfileById(42, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "404" || failure == "406") Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport, CapacityPath + "42");
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingVehicleProfileMethodsKeepTheirResourceAndModels(bool list)
        {
            const string profile = "{\"vehicle_profile_id\":42,\"name\":\"Truck dimensions\",\"height\":3.2}";
            using (var transport = new ProfileTransport(list ? "{\"data\":[" + profile + "]}" : profile))
            {
                if (list)
                {
                    var result = transport.Manager.GetVehicleProfiles(new VehicleProfileParameters(), out var error);
                    Assert.Null(error);
                    Assert.Equal(42, Assert.Single(result.Data).VehicleProfileId);
                    Assert.Equal("Truck dimensions", result.Data[0].Name);
                    AssertRequest(transport, "/modules/api/v5.0/vehicle-profiles", expectedPagination: "0");
                }
                else
                {
                    var result = transport.Manager.GetVehicleProfileById(
                        new VehicleProfileParameters { VehicleProfileId = 42 }, out var error);
                    Assert.Null(error);
                    Assert.Equal(42, result.VehicleProfileId);
                    Assert.Equal(3.2, result.Height);
                    AssertRequest(transport, "/modules/api/v5.0/vehicle-profiles/42", expectedPagination: "0");
                }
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

        private static void AssertRequest(ProfileTransport transport, string path, string expectedPagination = null)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(expectedPagination == null ? 1 : 2, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(expectedPagination, query["with_pagination"]);
            Assert.False(transport.HasContent);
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
            internal bool HasContent;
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
                return new HttpClientHolder(client, "offline-capacity-profile-read.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasContent = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failure"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK;
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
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
