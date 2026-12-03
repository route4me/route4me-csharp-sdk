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
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleDeletionTests
    {
        private const string VehicleId = "0123456789abcdef0123456789abcdef";
        private const string InvalidIdError = "The vehicle ID is not specified";

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LegacyOverloadsSendDeleteAndReturnVehicle(bool v4Parameters)
        {
            using (var transport = new RecordingTransport())
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                string error;
                var result = v4Parameters
                    ? manager.DeleteVehicle(new VehicleV4Parameters { VehicleId = VehicleId }, out error)
                    : manager.DeleteVehicle(new VehicleParameters { VehicleId = VehicleId }, out error);

                Assert.True(string.IsNullOrEmpty(error), error);
                Assert.NotNull(result);
                Assert.Equal(VehicleId, result.VehicleId);
                Assert.Equal("deleted fixture", result.VehicleAlias);
                AssertDeleteRequest(transport, "/modules/api/vehicles/" + VehicleId);
            }
        }

        [Fact]
        public void V5UsesVersionedEndpointAndReturnsVehicle()
        {
            using (var transport = new RecordingTransport())
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.DeleteVehicle(VehicleId, out var error);

                Assert.Null(error);
                Assert.NotNull(result);
                Assert.Equal(VehicleId, result.VehicleId);
                Assert.Equal("deleted fixture", result.VehicleAlias);
                Assert.Equal(true, result.IsDeleted);
                AssertDeleteRequest(transport, "/modules/api/v5.0/vehicles/" + VehicleId);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("too-short")]
        [InlineData("123456789012345678901234567890123")]
        public void InvalidVehicleIdsKeepExistingFailureResults(string vehicleId)
        {
            using (var transport = new RecordingTransport())
            {
                var legacy = new Route4MeManager("fixture-key", transport.Acquire);
                var parameters = vehicleId == null ? null : new VehicleParameters { VehicleId = vehicleId };
                Assert.Null(legacy.DeleteVehicle(parameters, out var error));
                Assert.Equal(InvalidIdError, error);
                var v4Parameters = vehicleId == null ? null : new VehicleV4Parameters { VehicleId = vehicleId };
                Assert.Null(legacy.DeleteVehicle(v4Parameters, out error));
                Assert.Equal(InvalidIdError, error);

                var v5 = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(v5.DeleteVehicle(vehicleId, out var response));
                Assert.False(response.Status);
                Assert.Equal(new[] { InvalidIdError }, response.Messages["Error"]);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("legacy")]
        [InlineData("legacy-v4")]
        [InlineData("v5")]
        public void TransportFailuresPreserveExistingErrorResults(string variant)
        {
            using (var transport = new RecordingTransport { FailRequest = true })
            {
                if (variant == "v5")
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.Null(manager.DeleteVehicle(VehicleId, out var response));
                    Assert.False(response.Status);
                    Assert.NotEmpty(response.Messages);
                }
                else
                {
                    var manager = new Route4MeManager("fixture-key", transport.Acquire);
                    string error;
                    VehicleV4Response result = variant == "legacy-v4"
                        ? manager.DeleteVehicle(new VehicleV4Parameters { VehicleId = VehicleId }, out error)
                        : manager.DeleteVehicle(new VehicleParameters { VehicleId = VehicleId }, out error);
                    Assert.Null(result);
                    Assert.Contains("offline failure", error);
                }

                Assert.Equal(HttpMethod.Delete, transport.Method);
                Assert.Equal(1, transport.RequestCount);
            }
        }

        private static void AssertDeleteRequest(RecordingTransport transport, string expectedPath)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Delete, transport.Method);
            Assert.Equal(expectedPath, transport.Uri.AbsolutePath);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.NotNull(JObject.Parse(transport.Body));
        }

        private sealed class RecordingTransport : HttpMessageHandler
        {
            private HttpClient client;
            private HttpResponseMessage response;

            public bool FailRequest { get; set; }
            public int AcquireCount { get; private set; }
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public Uri Uri { get; private set; }
            public HttpMethod Method { get; private set; }
            public string Body { get; private set; }
            public string ContentType { get; private set; }

            public HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (FailRequest) throw new HttpRequestException("offline failure");

                var json = "{\"vehicle_id\":\"" + VehicleId + "\",\"vehicle_alias\":\"deleted fixture\",\"is_deleted\":true}";
                response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json)))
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
