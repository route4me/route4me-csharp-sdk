using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Updates only the name of an existing vehicle profile.</summary>
        public void UpdateVehicleProfileName(long profileId, string profileName)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var changes = new JObject { ["name"] = profileName };
            var profile = manager.PatchVehicleProfile(profileId, changes, out var error);
            if (error != null)
            {
                Console.Error.WriteLine("The vehicle profile update failed.");
                return;
            }

            Console.WriteLine(profile == null
                ? "The API returned no vehicle profile."
                : "Vehicle profile name updated.");
        }
    }
}
