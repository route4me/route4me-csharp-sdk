using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteVehicleContractTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AssignedVehicleRoundTripsOnTheWire(bool useNewtonsoft)
        {
            const string json = "{\"vehicle\":{\"vehicle_id\":\"vehicle-42\"}}";
            using (var input = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var route = useNewtonsoft
                    ? input.ReadObjectNew<DataObjectRoute>()
                    : input.ReadObject<DataObjectRoute>();
                Assert.NotNull(route.Vehilce);
                Assert.Equal("vehicle-42", route.Vehilce.VehicleId);
                var output = useNewtonsoft
                    ? R4MeUtils.SerializeObjectToJson(route, true)
                    : R4MeUtils.SerializeObjectToJson(route);
                var serialized = JObject.Parse(output);
                Assert.Equal("vehicle-42", (string)serialized["vehicle"]["vehicle_id"]);
                Assert.Null(serialized["Vehilce"]);
            }
        }
    }
}
