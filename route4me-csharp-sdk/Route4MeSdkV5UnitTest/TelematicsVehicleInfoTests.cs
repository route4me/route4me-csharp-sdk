using System;
using System.Globalization;
using System.IO;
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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TelematicsVehicleInfoTests
    {
        private const string ManagerKey = "fixture-manager-key";
        private const string ApiToken = "fixture-token+/&?= #日本語";
        private const string VehicleId = "fixture-vehicle";
        private const string InfoPath = "/api/info/vehicle/";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void RetainsMixedVehicleFieldsAndNestedInformation(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "{\"member_id\":9007199254740993,\"vehicle_id\":\"fixture-vehicle\"," +
                    "\"external_id\":\"external-fixture\",\"created_time\":4102444800,\"vehicle_alias\":7," +
                    "\"vehicle_license_plate\":\"fixture-plate\",\"vehicle_make\":null,\"vehicle_model_year\":null," +
                    "\"vehicle_model\":null,\"latitude\":0,\"longitude\":-74.12345678901234567890123456," +
                    "\"last_moved_at\":4102444801,\"last_position_received\":4102444802," +
                    "\"custom_data\":{\"enableAuxWarning\":[false,true],\"enableControlExternalRelay\":false," +
                    "\"activeFrom\":\"2026-12-04T10:15:30+02:00\",\"deviceFlags\":{\"future\":null}," +
                    "\"devicePlans\":[],\"future\":{\"precise\":0.1234567890123456789012345678}}," +
                    "\"vin_data\":{\"ModelYear\":2030,\"ManufacturerId\":42,\"VIN\":\"fixture-vin\",\"ABS\":\"\"}," +
                    "\"future_field\":[null,false,0,{},[]]}";
                using (var transport = new InfoTransport(payload))
                {
                    var info = transport.Manager.GetTelematicsGatewayVehicleInfo(ApiToken, VehicleId, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), info));
                    Assert.Equal(9007199254740993L, info["member_id"].Value<long>());
                    Assert.Equal(4102444800L, info["created_time"].Value<long>());
                    Assert.Equal(JTokenType.Integer, info["vehicle_alias"].Type);
                    Assert.Equal(JTokenType.Null, info["vehicle_make"].Type);
                    Assert.Equal(-74.12345678901234567890123456m, info["longitude"].Value<decimal>());
                    Assert.Equal(JTokenType.String, info["custom_data"]["activeFrom"].Type);
                    Assert.False(info["custom_data"]["enableControlExternalRelay"].Value<bool>());
                    Assert.Equal(0.1234567890123456789012345678m, info["custom_data"]["future"]["precise"].Value<decimal>());
                    Assert.Equal(2030, info["vin_data"]["ModelYear"].Value<int>());
                    Assert.Equal(string.Empty, info["vin_data"]["ABS"].Value<string>());
                    AssertInfoRequest(transport, ApiToken, VehicleId);
                    Assert.True(transport.Content.IsDisposed);
                    Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("fixture-vehicle")]
        [InlineData("vehicle /?#+ café 日本語")]
        [InlineData("vehicle%2Fpart")]
        public void EscapesTheIdAndUsesOnlyTheExplicitGatewayToken(string vehicleId)
        {
            using (var transport = new InfoTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetTelematicsGatewayVehicleInfo(ApiToken, vehicleId, out var error));
                Assert.Equal(string.Empty, error);
                AssertInfoRequest(transport, ApiToken, vehicleId);
                Assert.DoesNotContain("/", transport.Uri.AbsolutePath.Substring(InfoPath.Length));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RejectsMissingTokensBeforeTransport(string token)
        {
            using (var transport = new InfoTransport("{}"))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleInfo(token, VehicleId, out var error));
                Assert.Equal("A telematics gateway API token is required.", error);
                AssertNoCredentials(error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentIdsBeforeTransport(string vehicleId)
        {
            using (var transport = new InfoTransport("{}"))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleInfo(ApiToken, vehicleId, out var error));
                Assert.Equal("A telematics vehicle ID other than a dot segment is required.", error);
                AssertNoCredentials(error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void KeepsEmptyAndNullResponseMeanings(string payload)
        {
            using (var transport = new InfoTransport(payload))
            {
                var info = transport.Manager.GetTelematicsGatewayVehicleInfo(ApiToken, VehicleId, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "{}") Assert.Empty(info);
                else Assert.Null(info);
                AssertInfoRequest(transport, ApiToken, VehicleId);
                Assert.True(transport.Content.IsDisposed);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("42")]
        [InlineData("false")]
        [InlineData("{\"token\":\"" + ApiToken + "\",\"vehicle\":\"" + VehicleId + "\",\"broken\":]}")]
        public void InvalidJsonNeverExposesResponseValues(string payload)
        {
            using (var transport = new InfoTransport(payload))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleInfo(ApiToken, VehicleId, out var error));
                Assert.Equal("Legacy telematics gateway returned invalid vehicle information JSON.", error);
                AssertNoCredentials(error);
                AssertInfoRequest(transport, ApiToken, VehicleId);
                Assert.True(transport.Content.IsDisposed);
            }
        }

        [Theory]
        [InlineData(400)]
        [InlineData(401)]
        [InlineData(500)]
        public void HttpFailuresExposeOnlyTheStatusCode(int status)
        {
            using (var transport = new InfoTransport(CredentialText(), status: status))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleInfo(ApiToken, VehicleId, out var error));
                Assert.Equal("Legacy telematics gateway request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                AssertNoCredentials(error);
                AssertInfoRequest(transport, ApiToken, VehicleId);
                Assert.True(transport.Content.IsDisposed);
            }
        }

        [Theory]
        [InlineData("acquire")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("read")]
        public void ExceptionsCannotExposeCredentialsOrRequestUris(string failure)
        {
            using (var transport = new InfoTransport("{}", failure))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleInfo(ApiToken, VehicleId, out var error));
                Assert.Equal(failure == "canceled"
                    ? "Legacy telematics gateway request was canceled or timed out."
                    : "Legacy telematics gateway request failed.", error);
                AssertNoCredentials(error);
                Assert.Equal(1, transport.AcquireCount);
                if (failure == "acquire") Assert.Equal(0, transport.RequestCount);
                else AssertInfoRequest(transport, ApiToken, VehicleId);
            }
        }

        [Theory]
        [InlineData("gateway-locations")]
        [InlineData("gateway-errors")]
        [InlineData("v5-vehicle")]
        public void ExistingGatewayAndV5ReadsKeepTheirContracts(string operation)
        {
            using (var transport = new InfoTransport(operation == "gateway-locations" ? "[]" : "{}"))
            {
                if (operation == "gateway-locations")
                {
                    Assert.Empty(transport.Manager.GetTelematicsGatewayVehicleLocations(ApiToken, "fixture-connection", out var error));
                    Assert.Equal(string.Empty, error);
                    Assert.Equal("/api/connections/fixture-connection/vehicles/locations", transport.Uri.AbsolutePath);
                }
                else if (operation == "gateway-errors")
                {
                    Assert.NotNull(transport.Manager.GetTelematicsGatewayErrors(ApiToken, null, null, out var error));
                    Assert.Equal(string.Empty, error);
                    Assert.Equal("/api/errors", transport.Uri.AbsolutePath);
                }
                else
                {
                    var manager = new Route4MeManagerV5(ManagerKey, transport.Acquire);
                    Assert.NotNull(manager.GetVehicleById(VehicleId, out var error));
                    Assert.Null(error);
                    Assert.Equal("/modules/api/v5.0/vehicles/" + VehicleId, transport.Uri.AbsolutePath);
                }
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                if (operation == "v5-vehicle")
                {
                    Assert.Equal("https://wh.route4me.com", transport.Authority);
                    Assert.Equal(2, query.Count);
                    Assert.Equal(ManagerKey, query["api_key"]);
                    Assert.Equal("0", query["with_pagination"]);
                    Assert.Null(query["api_token"]);
                }
                else
                {
                    Assert.Equal("https://production-api-telematics.route4me.com", transport.Authority);
                    Assert.Equal(1, query.Count);
                    Assert.Equal(ApiToken, query["api_token"]);
                    Assert.Null(query["api_key"]);
                }
            }
        }

        [Fact]
        public void HistoricalMockInfoConstantsRemainUnchanged()
        {
            Assert.Equal("https://virtserver.swaggerhub.com/Route4Me/telematics-gateway/1.0.0/info/vehicles",
                R4MEInfrastructureSettingsV5.TelematicsInfoVehicles);
            Assert.Equal("https://virtserver.swaggerhub.com/Route4Me/telematics-gateway/1.0.0/info/vehicle/{vehicle_id}/track",
                R4MEInfrastructureSettingsV5.TelematicsInfoVehicle);
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            }) return JToken.ReadFrom(reader);
        }

        private static string CredentialText() => ApiToken + " " + VehicleId + " " + ManagerKey + " " +
            "https://production-api-telematics.route4me.com" + InfoPath + Uri.EscapeDataString(VehicleId) +
            "?api_token=" + Uri.EscapeDataString(ApiToken);

        private static void AssertNoCredentials(string error)
        {
            Assert.DoesNotContain(ApiToken, error);
            Assert.DoesNotContain(Uri.EscapeDataString(ApiToken), error);
            Assert.DoesNotContain(ManagerKey, error);
            Assert.DoesNotContain(VehicleId, error);
            Assert.DoesNotContain("api_token=", error);
            Assert.DoesNotContain("https://", error);
        }

        private static void AssertInfoRequest(InfoTransport transport, string apiToken, string vehicleId)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://production-api-telematics.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(InfoPath + Uri.EscapeDataString(vehicleId), transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.Equal("text/html", transport.Accept);
            Assert.Null(transport.Authorization);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal(apiToken, Assert.Single(query.GetValues("api_token")));
            Assert.Null(query["api_key"]);
            Assert.DoesNotContain(ManagerKey, transport.Uri.AbsoluteUri);
        }

        private sealed class InfoTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly int status;
            private HttpResponseMessage response;
            internal Route4MeManager Manager { get; }
            internal HttpClient Client;
            internal TrackedContent Content;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal string Accept;
            internal string Authorization;

            internal InfoTransport(string payload, string failure = null, int status = 200)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                Manager = new Route4MeManager(ManagerKey, Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                if (failure == "acquire") throw new InvalidOperationException(CredentialText());
                Client = new HttpClient(this, false) { BaseAddress = new Uri(authority), Timeout = TimeSpan.FromMinutes(30) };
                Client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                return new HttpClientHolder(Client, "offline-telematics-vehicle-info.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                Authorization = request.Headers.Authorization?.ToString();
                if (failure == "transport") throw new HttpRequestException(CredentialText());
                if (failure == "canceled") throw new OperationCanceledException(CredentialText());
                Content = new TrackedContent(payload);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = failure == "read" ? (HttpContent)new UnreadableContent() : Content
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); Content?.Dispose(); Client?.Dispose(); }
                base.Dispose(disposing);
            }
        }

        private sealed class TrackedContent : StringContent
        {
            internal TrackedContent(string value) : base(value, Encoding.UTF8, "application/json") { }
            internal bool IsDisposed;
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class UnreadableContent : HttpContent
        {
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context) =>
                Task.FromException(new IOException(CredentialText()));
            protected override bool TryComputeLength(out long length) { length = 0; return false; }
        }
    }
}
