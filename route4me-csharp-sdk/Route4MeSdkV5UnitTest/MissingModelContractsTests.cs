using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using LegacyOverrideAddresses = Route4MeSDK.DataTypes.OverrideAddresses;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class MissingModelContractsTests
    {
        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void AddressOverridesUseTheirDeclaredWireNames(bool newtonsoft, bool v5)
        {
            const string json = "{\"time\":1700000000,\"address_stop_type\":\"delivery\",\"group\":\"warehouse\"}";
            object model;
            if (v5)
            {
                var value = Read<OverrideAddresses>(json, newtonsoft);
                Assert.Equal(1700000000L, value.Time);
                Assert.Equal("delivery", value.AddressStopType);
                Assert.Equal("warehouse", value.Group);
                model = value;
            }
            else
            {
                var value = Read<LegacyOverrideAddresses>(json, newtonsoft);
                Assert.Equal(1700000000L, value.Time);
                Assert.Equal("delivery", value.AddressStopType);
                Assert.Equal("warehouse", value.Group);
                model = value;
            }
            AssertWireShape(json, Write(model, newtonsoft));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TemporaryVehiclesRetainAssignmentFields(bool newtonsoft)
        {
            const string json = "{\"vehicle_id\":\"vehicle-one\",\"vehicle_license_plate\":\"ABC-123\"," +
                                "\"assigned_member_id\":\"42\",\"expires_at\":\"2030-01-01 00:00:00\",\"force-assignment\":false}";
            var model = Read<VehicleTemporary>(json, newtonsoft);
            Assert.Equal("vehicle-one", model.VehicleId);
            Assert.Equal("ABC-123", model.VehicleLicensePlate);
            Assert.Equal("42", model.AssignedMemberId);
            Assert.Equal("2030-01-01 00:00:00", model.ExpiresAt);
            Assert.Equal(false, model.ForceAssignment);
            AssertWireShape(json, Write(model, newtonsoft));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void VehicleTrackResponsesRetainNestedPositionFields(bool newtonsoft)
        {
            const string json = "{\"data\":[{\"vehicle_id\":\"vehicle-one\",\"member_id\":42," +
                                "\"lat\":0.25,\"lng\":-72.5,\"altitude\":15,\"speed\":0,\"timestamp\":1700000000}]}";
            var model = Read<VehicleTrackResponse>(json, newtonsoft);
            var position = Assert.Single(model.Data);
            Assert.Equal("vehicle-one", position.VehicleId);
            Assert.Equal(42, position.MemberId);
            Assert.Equal(0.25, position.Latitude);
            Assert.Equal(-72.5, position.Longitude);
            Assert.Equal(15, position.Altitude);
            Assert.Equal(0, position.Speed);
            Assert.Equal(1700000000L, position.Timestamp);
            AssertWireShape(json, Write(model, newtonsoft));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RouteTableConfigurationRetainsNestedCapabilitiesAndPreferences(bool newtonsoft)
        {
            const string json = "{\"api_capabilities\":{\"sortable_fields\":[\"route_name\"]," +
                                "\"sortable_fields_combinations\":[[\"route_name\",\"route_id\"]]," +
                                "\"multi_sorting_enabled\":false,\"filterable_fields\":[\"route_id\"],\"search\":true}," +
                                "\"api_preferences\":{\"force_server_side_search\":false,\"partial_load\":true,\"simple_pagination\":false}}";
            var model = Read<RouteDataTableConfigResponse>(json, newtonsoft);
            Assert.Equal(new[] { "route_name" }, model.ApiCapabilities.SortableFields);
            Assert.Equal(new[] { "route_name", "route_id" }, Assert.Single(model.ApiCapabilities.SortableFieldsCombinations));
            Assert.Equal(false, model.ApiCapabilities.MultiSortingEnabled);
            Assert.Equal(new[] { "route_id" }, model.ApiCapabilities.FilterableFields);
            Assert.Equal(true, model.ApiCapabilities.Search);
            Assert.Equal(false, model.ApiPreferences.ForceServerSideSearch);
            Assert.Equal(true, model.ApiPreferences.PartialLoad);
            Assert.Equal(false, model.ApiPreferences.SimplePagination);
            AssertWireShape(json, Write(model, newtonsoft));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OmittedOptionalMembersKeepTheirExistingDefaults(bool newtonsoft)
        {
            Assert.Null(Read<LegacyOverrideAddresses>("{}", newtonsoft).Time);
            Assert.Null(Read<OverrideAddresses>("{}", newtonsoft).Group);
            Assert.Null(Read<VehicleTemporary>("{}", newtonsoft).ForceAssignment);
            Assert.Null(Read<VehicleTrackItem>("{}", newtonsoft).Latitude);
            Assert.Null(Read<RouteDataTableConfigResponse>("{}", newtonsoft).ApiCapabilities);
            Assert.Null(Read<ApiCapabilitiesCls>("{}", newtonsoft).MultiSortingEnabled);
            Assert.Null(Read<ApiPreferencesCls>("{}", newtonsoft).PartialLoad);
        }

        private static T Read<T>(string json, bool newtonsoft)
        {
            if (newtonsoft) return R4MeUtils.ReadObjectNew<T>(json);
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                return stream.ReadObject<T>();
        }

        private static string Write(object model, bool newtonsoft)
        {
            if (newtonsoft) return R4MeUtils.SerializeObjectToJson(model, true);
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(model.GetType(),
                    new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).WriteObject(stream, model);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        private static void AssertWireShape(string expected, string actual)
        {
            Assert.True(JToken.DeepEquals(JToken.Parse(expected), JToken.Parse(actual)), actual);
        }
    }
}
