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
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleLicensePlateResponseTests
    {
        private const string Plate = "FIXTURE-PLATE";
        private const string LicensePath = "/modules/api/v5.0/vehicles/license";
        private const string BareVehicle = "{\"vehicle_id\":\"fixture-id\",\"vehicle_alias\":\"Fixture café 日本語\"," +
            "\"vehicle_vin\":\"fixture-vin\",\"vehicle_license_plate\":\"FIXTURE-PLATE\",\"vehicle_make\":\"fixture-make\"," +
            "\"vehicle_model_year\":2024,\"vehicle_model\":\"fixture-model\",\"vehicle_year_acquired\":2023," +
            "\"vehicle_cost_new\":12345.125,\"purchased_new\":false,\"license_start_date\":\"2030-01-01T10:15:30+02:00\"," +
            "\"license_end_date\":null,\"is_operational\":true,\"profile\":{\"name\":\"unmodeled profile\"}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void BareVehiclePopulatesTheExistingTypedModel(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new LicenseTransport(BareVehicle))
                {
                    var result = transport.Manager.GetVehicleByLicensePlate(Parameters(), out var error);
                    Assert.Null(error);
                    var vehicle = Assert.IsType<VehicleReduced>(result.Data.Vehicle);
                    Assert.Equal("fixture-id", vehicle.VehicleId);
                    Assert.Equal("Fixture café 日本語", vehicle.VehicleAlias);
                    Assert.Equal("fixture-vin", vehicle.VehicleVin);
                    Assert.Equal(Plate, vehicle.VehicleLicensePlate);
                    Assert.Equal("fixture-make", vehicle.VehicleMake);
                    Assert.Equal(2024, vehicle.VehicleModelYear);
                    Assert.Equal("fixture-model", vehicle.VehicleModel);
                    Assert.Equal(2023, vehicle.VehicleYearAcquired);
                    Assert.Equal(12345.125, vehicle.VehicleCostNew);
                    Assert.False(vehicle.PurchasedNew.Value);
                    Assert.Equal("2030-01-01T10:15:30+02:00", vehicle.LicenseStartDate);
                    Assert.Null(vehicle.LicenseEndDate);
                    Assert.True(vehicle.IsOsperational.Value);
                    Assert.Equal(Serialize(Read<VehicleReduced>(BareVehicle)), Serialize(vehicle));
                    AssertRequest(transport, Plate);
                    Assert.True(transport.Stream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("{\"vehicle_model_year\":0,\"vehicle_year_acquired\":0,\"vehicle_cost_new\":0,\"purchased_new\":false,\"is_operational\":false}")]
        [InlineData("{\"vehicle_id\":null,\"vehicle_alias\":null,\"vehicle_vin\":null,\"vehicle_license_plate\":null,\"vehicle_make\":null,\"vehicle_model_year\":null,\"vehicle_model\":null,\"vehicle_year_acquired\":null,\"vehicle_cost_new\":null,\"purchased_new\":null,\"license_start_date\":null,\"license_end_date\":null,\"is_operational\":null}")]
        [InlineData("{\"vehicle_alias\":null}")]
        public void BareZeroAndNullFieldsUseTheExistingDataContractTypes(string payload)
        {
            using (var transport = new LicenseTransport(payload))
            {
                var result = transport.Manager.GetVehicleByLicensePlate(Parameters(), out var error);
                Assert.Null(error);
                Assert.NotNull(result.Data.Vehicle);
                Assert.Equal(Serialize(Read<VehicleReduced>(payload)), Serialize(result.Data.Vehicle));
                AssertRequest(transport, Plate);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"data\":null}")]
        [InlineData("{\"data\":{}}")]
        [InlineData("{\"data\":{\"vehicle\":null}}")]
        [InlineData("{\"data\":{\"vehicle\":{\"vehicle_id\":\"wrapped\",\"vehicle_model_year\":0,\"purchased_new\":false,\"is_operational\":null}}}")]
        public void LegacyEnvelopesMatchTheOriginalSerializer(string payload)
        {
            using (var transport = new LicenseTransport(payload))
            {
                var result = transport.Manager.GetVehicleByLicensePlate(Parameters(), out var error);
                Assert.Null(error);
                AssertEquivalent(Read<VehicleResponse>(payload), result);
                AssertRequest(transport, Plate);
            }
        }

        [Theory]
        [InlineData("{\"data\":null,\"vehicle_model_year\":\"not an integer\"}")]
        [InlineData("{\"vehicle_model_year\":\"not an integer\",\"data\":null}")]
        [InlineData("{\"vehicle_model_year\":\"not an integer\",\"data\":{\"vehicle\":{\"vehicle_id\":\"wrapped\"}}}")]
        public void ExplicitLegacyDataTakesPrecedenceOverBareFields(string payload)
        {
            using (var transport = new LicenseTransport(payload))
            {
                var result = transport.Manager.GetVehicleByLicensePlate(Parameters(), out var error);
                Assert.Null(error);
                AssertEquivalent(Read<VehicleResponse>(payload), result);
            }
        }

        [Theory]
        [InlineData("A")]
        [InlineData(" ")]
        [InlineData(" A&B /?+#=\"café 日本語\" ")]
        public void KeepsExistingPlateValidationAndEscaping(string plate)
        {
            var parameters = Parameters(plate);
            using (var transport = new LicenseTransport(BareVehicle))
            {
                Assert.NotNull(transport.Manager.GetVehicleByLicensePlate(parameters, out var error));
                Assert.Null(error);
                Assert.Equal(plate, parameters.VehicleLicensePlate);
                AssertRequest(transport, plate);
            }
        }

        [Fact]
        public void PreservesAllExistingQueryControlsAndCallerState()
        {
            var parameters = Parameters();
            parameters.WithPagination = true;
            parameters.Page = 7;
            parameters.PerPage = 15;
            parameters.ParametersCollection.Add("extra", "one & two");
            parameters.ParametersCollection.Add("extra", "three");
            var before = parameters.Serialize("fixture-key");
            using (var transport = new LicenseTransport(BareVehicle))
            {
                Assert.NotNull(transport.Manager.GetVehicleByLicensePlate(parameters, out var error));
                Assert.Null(error);
                Assert.Equal(before, parameters.Serialize("fixture-key"));
                AssertCommon(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(6, query.Count);
                Assert.Equal("1", query["with_pagination"]);
                Assert.Equal("7", query["page"]);
                Assert.Equal("15", query["perPage"]);
                Assert.Equal(new[] { "one & two", "three" }, query.GetValues("extra"));
                Assert.Equal(Plate, query["vehicle_license_plate"]);
            }
        }

        [Theory]
        [InlineData("null-parameters")]
        [InlineData("null-plate")]
        [InlineData("empty-plate")]
        public void MissingPlatesKeepTheExistingValidationError(string scenario)
        {
            var parameters = scenario == "null-parameters" ? null : Parameters(scenario == "null-plate" ? null : "");
            using (var transport = new LicenseTransport(BareVehicle))
            {
                Assert.Null(transport.Manager.GetVehicleByLicensePlate(parameters, out var error));
                Assert.False(error.Status);
                Assert.Equal("The vehicle license plate is not specified", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("{\"data\":]}")]
        public void InvalidOriginalResponsesStillReportDeserializationErrors(string payload)
        {
            Assert.ThrowsAny<Exception>(() => Read<VehicleResponse>(payload));
            using (var transport = new LicenseTransport(payload))
            {
                Assert.Null(transport.Manager.GetVehicleByLicensePlate(Parameters(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertRequest(transport, Plate);
                Assert.True(transport.Stream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("{\"vehicle_model_year\":\"not an integer\"}")]
        [InlineData("{\"purchased_new\":{}}")]
        public void InvalidBareFieldsUseDataContractErrors(string payload)
        {
            Assert.ThrowsAny<Exception>(() => Read<VehicleReduced>(payload));
            using (var transport = new LicenseTransport(payload))
            {
                Assert.Null(transport.Manager.GetVehicleByLicensePlate(Parameters(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("network")]
        [InlineData("canceled")]
        public void RequestFailuresKeepTheExistingGetErrorConvention(string failure)
        {
            using (var transport = new LicenseTransport("{\"error\":\"fixture failure\"}", failure))
            {
                Assert.Null(transport.Manager.GetVehicleByLicensePlate(Parameters(), out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "network") Assert.Contains("Fixture transport failure", message);
                else if (failure != "canceled") Assert.Contains(failure, message);
                AssertRequest(transport, Plate);
            }
        }

        [Fact]
        public void IgnoresUnknownValuesWithoutConvertingTheirNumbers()
        {
            var payload = "{\"future\":" + new string('9', 500) +
                ",\"nested\":{\"data\":null},\"vehicle_alias\":\"fixture\"}";
            using (var transport = new LicenseTransport(payload))
            {
                var result = transport.Manager.GetVehicleByLicensePlate(Parameters(), out var error);
                Assert.Null(error);
                Assert.Equal(Serialize(Read<VehicleReduced>(payload)), Serialize(result.Data.Vehicle));
            }
        }

        [Fact]
        public void ExistingVehicleIdLookupKeepsItsTypedEndpoint()
        {
            using (var transport = new LicenseTransport("{\"vehicle_id\":\"fixture-id\",\"vehicle_alias\":\"fixture\"}"))
            {
                var result = transport.Manager.GetVehicleById("fixture-id", out var error);
                Assert.Null(error);
                Assert.Equal("fixture-id", result.VehicleId);
                Assert.Equal("/modules/api/v5.0/vehicles/fixture-id", transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("0", query["with_pagination"]);
                Assert.Null(query["vehicle_license_plate"]);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PublicModelsRetainTheirExistingSerializationShape(bool useNewtonsoft)
        {
            var original = new VehicleResponse
            {
                Data = new DataVehicle { Vehicle = Read<VehicleReduced>(BareVehicle) }
            };
            var json = useNewtonsoft ? R4MeUtils.SerializeObjectToJson(original, true) : Serialize(original);
            var roundTrip = useNewtonsoft ? JsonConvert.DeserializeObject<VehicleResponse>(json) : Read<VehicleResponse>(json);
            AssertEquivalent(original, roundTrip);
            Assert.Contains("\"data\"", json);
            Assert.Contains("\"vehicle\"", json);
            Assert.Contains("\"is_operational\"", json);
            Assert.DoesNotContain("IsOsperational", json);
        }

        private static VehicleParameters Parameters(string plate = Plate) => new VehicleParameters { VehicleLicensePlate = plate };
        private static string Serialize(object value) => R4MeUtils.SerializeObjectToJson(value);
        private static T Read<T>(string json)
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json))) return stream.ReadObject<T>();
        }
        private static void AssertEquivalent(VehicleResponse expected, VehicleResponse actual)
        {
            if (expected == null) Assert.Null(actual);
            else
            {
                Assert.NotNull(actual);
                Assert.Equal(Serialize(expected), Serialize(actual));
            }
        }
        private static void AssertRequest(LicenseTransport transport, string plate)
        {
            AssertCommon(transport);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(3, query.Count);
            Assert.Equal(plate, Assert.Single(query.GetValues("vehicle_license_plate")));
            Assert.Equal("0", query["with_pagination"]);
        }
        private static void AssertCommon(LicenseTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(LicensePath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Null(transport.Body);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
        }
        private sealed class LicenseTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal HttpClient Client;
            internal TrackingStream Stream;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string Accept;
            internal LicenseTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }
            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-license-plate.invalid");
            }
            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (failure == "network") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                Stream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable : failure == "500" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK)
                { Content = new StreamContent(Stream) };
                return response;
            }
            public void Dispose() { response?.Dispose(); Client?.Dispose(); }
            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly LicenseTransport owner;
                internal FakeHandler(LicenseTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request);
            }
        }
        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed;
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
