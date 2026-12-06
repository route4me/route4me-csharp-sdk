using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Explicitly verifies a test device; the request may record a device entitlement.</summary>
        public void VerifyDeviceLicense(string deviceId, string deviceType)
        {
            var response = new Route4MeManager(ActualApiKey).VerifyDeviceLicense(deviceId, deviceType, out var error);
            if (response == null)
                Console.Error.WriteLine(error);
            else
                Console.WriteLine("Received the device license response ({0} bytes).", response.Length);
        }
    }
}
