using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleProfilesUnpaginatedTests
    {
        private const string Endpoint = "https://wh.route4me.com/modules/api/v5.0/vehicle-profiles";
        private const string Profile = "{\"vehicle_profile_id\":42,\"root_member_id\":7,\"name\":\"Café 東\"," +
            "\"height\":8.5,\"width\":0,\"length\":40,\"weight\":44444,\"max_weight_per_axle\":22222," +
            "\"deleted_at\":null,\"created_at\":\"2023-11-27T15:35:38.000000Z\"," +
            "\"updated_at\":\"2026-12-04T10:15:30+02:00\",\"fuel_type\":\"diesel\"," +
            "\"fuel_consumption_city\":\"35\",\"fuel_consumption_highway\":\"28\"," +
            "\"hazmat_type\":\"corrosive\",\"is_predefined\":false,\"is_default\":true," +
            "\"height_uf_value\":\"8.5 ft\",\"future_field\":{\"enabled\":false}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void BareArrayUsesTheExistingTypedRows(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var payload = " \r\n[" + Profile + ",{\"vehicle_profile_id\":2147483647,\"name\":null}]\t";
                using (var transport = new ProfileTransport(payload))
                {
                    var profiles = transport.Manager.GetVehicleProfiles(new VehicleProfileParameters(), out var error);
                    Assert.Null(error);
                    Assert.NotNull(profiles);
                    Assert.Equal(2, profiles.Data.Length);
                    var first = profiles.Data[0];
                    Assert.Equal(42, first.VehicleProfileId);
                    Assert.Equal(7, first.RootMemberId);
                    Assert.Equal("Café 東", first.Name);
                    Assert.Equal(8.5, first.Height);
                    Assert.Equal(0.0, first.Width);
                    Assert.Equal(40.0, first.Length);
                    Assert.Equal(44444.0, first.Weight);
                    Assert.Equal(22222.0, first.MaxWeightPerAxle);
                    Assert.Null(first.DeletedAt);
                    Assert.Equal("2023-11-27T15:35:38.000000Z", first.CreatedAt);
                    Assert.Equal("2026-12-04T10:15:30+02:00", first.UpdatedAt);
                    Assert.Equal("diesel", first.FuelType);
                    Assert.Equal(35.0, first.FuelConsumptionCity);
                    Assert.Equal(28.0, first.FuelConsumptionHighway);
                    Assert.Equal("corrosive", first.HazmatType);
                    Assert.False(first.IsPredefined.Value);
                    Assert.True(first.IsDefault.Value);
                    Assert.Equal("8.5 ft", first.HeightUfValue);
                    Assert.Equal(int.MaxValue, profiles.Data[1].VehicleProfileId);
                    Assert.Null(profiles.Data[1].Name);
                    Assert.Equal(R4MeUtils.SerializeObjectToJson(Read<VehicleProfile[]>(payload)),
                        R4MeUtils.SerializeObjectToJson(profiles.Data));
                    Assert.Null(profiles.CurrentPage);
                    Assert.Null(profiles.PerPage);
                    Assert.Null(profiles.Total);
                    Assert.Null(profiles.NextPageUrl);
                    AssertRequest(transport, false);
                    Assert.Equal(2, HttpUtility.ParseQueryString(transport.Uri.Query).Count);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("[]", 0)]
        [InlineData("[null]", 1)]
        [InlineData("[{},null]", 2)]
        public void EmptyArrayAndNullRowsRemainRepresented(string payload, int count)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var profiles = transport.Manager.GetVehicleProfiles(new VehicleProfileParameters(), out var error);
                Assert.Null(error);
                Assert.Equal(count, profiles.Data.Length);
                if (count > 0) Assert.Null(profiles.Data[count - 1]);
                if (count == 2) Assert.NotNull(profiles.Data[0]);
                Assert.Null(profiles.Total);
                AssertRequest(transport, false);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ObjectEnvelopePreservesExistingDataAndMetadata(bool withPagination)
        {
            var payload = "{\"data\":[" + Profile + "],\"current_page\":2,\"first_page_url\":\"/profiles?page=1\"," +
                "\"from\":11,\"last_page\":3,\"last_page_url\":\"/profiles?page=3\"," +
                "\"next_page_url\":\"/profiles?page=3\",\"path\":\"/profiles\",\"per_page\":10," +
                "\"prev_page_url\":\"/profiles?page=1\",\"to\":20,\"total\":25}";
            using (var transport = new ProfileTransport(payload))
            {
                var profiles = transport.Manager.GetVehicleProfiles(new VehicleProfileParameters
                {
                    WithPagination = withPagination
                }, out var error);
                Assert.Null(error);
                Assert.Equal(42, Assert.Single(profiles.Data).VehicleProfileId);
                Assert.Equal(2, profiles.CurrentPage);
                Assert.Equal(11, profiles.From);
                Assert.Equal(3, profiles.LastPage);
                Assert.Equal(10, profiles.PerPage);
                Assert.Equal(20, profiles.To);
                Assert.Equal(25, profiles.Total);
                Assert.Equal("/profiles?page=1", profiles.FirstPageUrl);
                Assert.Equal("/profiles?page=3", profiles.LastPageUrl);
                Assert.Equal("/profiles?page=3", profiles.NextPageUrl);
                Assert.Equal("/profiles?page=1", profiles.PreviousPageUrl);
                Assert.Equal("/profiles", profiles.Path);
                Assert.Equal(R4MeUtils.SerializeObjectToJson(Read<VehicleProfilesResponse>(payload)),
                    R4MeUtils.SerializeObjectToJson(profiles));
                AssertRequest(transport, withPagination);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData(false, "{}")]
        [InlineData(true, "{}")]
        [InlineData(false, "{\"data\":[]}")]
        [InlineData(true, "{\"data\":[]}")]
        [InlineData(false, "{\"data\":null}")]
        [InlineData(true, "{\"data\":null}")]
        [InlineData(false, "null")]
        [InlineData(true, "null")]
        public void EmptyObjectNullDataAndNullResponseKeepTheirMeaning(bool withPagination, string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var profiles = transport.Manager.GetVehicleProfiles(new VehicleProfileParameters
                {
                    WithPagination = withPagination
                }, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(profiles);
                else
                {
                    Assert.NotNull(profiles);
                    if (payload.Contains("[]")) Assert.Empty(profiles.Data);
                    else Assert.Null(profiles.Data);
                }
                AssertRequest(transport, withPagination);
            }
        }

        [Theory]
        [InlineData(false, "")]
        [InlineData(true, "")]
        [InlineData(false, " \t\r\n")]
        [InlineData(true, " \t\r\n")]
        [InlineData(false, "{")]
        [InlineData(true, "{")]
        [InlineData(false, "[{")]
        [InlineData(true, "[{")]
        public void InvalidJsonUsesTheExistingErrorConvention(bool withPagination, string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var profiles = transport.Manager.GetVehicleProfiles(new VehicleProfileParameters
                {
                    WithPagination = withPagination
                }, out var error);
                Assert.Null(profiles);
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertRequest(transport, withPagination);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData(false, "http")]
        [InlineData(true, "http")]
        [InlineData(false, "transport")]
        [InlineData(true, "transport")]
        [InlineData(false, "canceled")]
        [InlineData(true, "canceled")]
        public void HttpFailuresAndTransportErrorsRetainExistingShape(bool withPagination, string failure)
        {
            using (var transport = new ProfileTransport("{\"status\":false}", failure))
            {
                var profiles = transport.Manager.GetVehicleProfiles(new VehicleProfileParameters
                {
                    WithPagination = withPagination
                }, out var error);
                Assert.Null(profiles);
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport, withPagination);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingQueryFieldsKeepTheirWireNames(bool withPagination)
        {
            var parameters = new VehicleProfileParameters
            {
                WithPagination = withPagination, Page = 3, PerPage = 17, VehicleProfileId = 42
            };
            parameters.ParametersCollection.Add("per_page", "11");
            using (var transport = new ProfileTransport("{\"data\":[]}"))
            {
                Assert.NotNull(transport.Manager.GetVehicleProfiles(parameters, out var error));
                Assert.Null(error);
                AssertRequest(transport, withPagination);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(6, query.Count);
                Assert.Equal("3", query["page"]);
                Assert.Equal("17", query["perPage"]);
                Assert.Equal("42", query["id"]);
                Assert.Equal("11", query["per_page"]);
                Assert.Equal(withPagination, parameters.WithPagination);
                Assert.Equal((uint)3, parameters.Page);
                Assert.Equal((uint)17, parameters.PerPage);
                Assert.Equal(42, parameters.VehicleProfileId);
                Assert.Equal(1, parameters.ParametersCollection.Count);
                Assert.Equal("11", parameters.ParametersCollection["per_page"]);
            }
        }

        [Fact]
        public void NullParametersKeepTheExistingFailureBoundary()
        {
            using (var transport = new ProfileTransport("{}"))
            {
                var existingFailure = Record.Exception(() => transport.Manager.GetJsonObjectFromAPI<VehicleProfilesResponse>(
                    null, Endpoint, HttpMethodType.Get, out _));
                var listFailure = Record.Exception(() => transport.Manager.GetVehicleProfiles(null, out _));
                Assert.NotNull(existingFailure);
                Assert.NotNull(listFailure);
                Assert.Equal(existingFailure.GetType(), listFailure.GetType());
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void PaginatedArrayResponseKeepsTheExistingSerializerBehavior()
        {
            var payload = "[" + Profile + "]";
            using (var existingTransport = new ProfileTransport(payload))
            using (var listTransport = new ProfileTransport(payload))
            {
                var existing = existingTransport.Manager.GetJsonObjectFromAPI<VehicleProfilesResponse>(
                    new VehicleProfileParameters { WithPagination = true }, Endpoint, HttpMethodType.Get, out var existingError);
                var profiles = listTransport.Manager.GetVehicleProfiles(new VehicleProfileParameters { WithPagination = true },
                    out var error);
                Assert.Equal(existing == null, profiles == null);
                if (existing != null)
                    Assert.Equal(R4MeUtils.SerializeObjectToJson(existing), R4MeUtils.SerializeObjectToJson(profiles));
                Assert.Equal(existingError == null, error == null);
                if (existingError != null)
                {
                    Assert.False(error.Status);
                    Assert.Equal(Assert.Single(existingError.Messages["Error"]), Assert.Single(error.Messages["Error"]));
                }
                AssertRequest(existingTransport, true);
                AssertRequest(listTransport, true);
            }
        }

        private static T Read<T>(string payload)
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(payload))) return stream.ReadObject<T>();
        }

        private static void AssertRequest(ProfileTransport transport, bool withPagination)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/vehicle-profiles", transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Null(transport.Body);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(withPagination ? "1" : "0", query["with_pagination"]);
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
            internal string Body;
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
                return new HttpClientHolder(client, "offline-unpaginated-profiles.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(ResponseStream)
                };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); client?.Dispose(); }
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
