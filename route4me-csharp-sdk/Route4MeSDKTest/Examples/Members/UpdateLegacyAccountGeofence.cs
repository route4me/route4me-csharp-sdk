using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Submits the supplied geofence settings for the configured legacy account.</summary>
        public void UpdateLegacyAccountGeofence(string geofenceType, string geofenceSize, string timeOnSite)
        {
            var response = new Route4MeManager(ActualApiKey).UpdateAccountGeofenceSettings(geofenceType,
                geofenceSize, timeOnSite, out var error);
            if (response == null)
                Console.Error.WriteLine(error);
            else
                Console.WriteLine("Received the account geofence response (HTTP {0}, {1} bytes).",
                    (int)response.StatusCode, response.RawBody.Length);
        }
    }
}
