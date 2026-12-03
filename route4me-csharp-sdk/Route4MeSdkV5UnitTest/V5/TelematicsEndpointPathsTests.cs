using Xunit;
using Settings = Route4MeSDK.R4MEInfrastructureSettingsV5;

namespace Route4MeSdkV5UnitTest.V5
{
    public class TelematicsEndpointPathsTests
    {
        [Theory]
        [InlineData(Settings.TelematicsCustomerNotifications, "/customers/{customer_id}/notifications")]
        [InlineData(Settings.TelematicsOneTimeNotifications, "/one-time-notifications")]
        [InlineData(Settings.TelematicsMemberModules, "/user-activated-modules")]
        [InlineData(Settings.TelematicsMemberModuleId, "/user-activated-modules/{module_id}")]
        [InlineData(Settings.TelematicsMemberModuleVehicles, "/user-activated-modules/{module_id}/vehicles")]
        [InlineData(Settings.TelematicsMemberModuleVehicleId, "/user-activated-modules/{module_id}/vehicles/{vehicle_id}")]
        [InlineData(Settings.TelematicsVendors, "/vendors")]
        [InlineData(Settings.TelematicsVendorId, "/vendors/{vendor_id}")]
        public void TelematicsEndpointsUseExpectedPath(string endpoint, string expectedPath)
        {
            Assert.Equal(Settings.StagingHost + expectedPath, endpoint);
        }
    }
}
