using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads one page of territories and their address-book location counts.</summary>
        public void GetLocationsTerritoriesV5()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var request = new JObject
            {
                ["filters"] = new JObject { ["search_query"] = string.Empty },
                ["territories_page"] = 1,
                ["territories_per_page"] = 10
            };
            var response = manager.GetLocationsTerritories(request, out var error);
            if (error != null || response == null)
            {
                Console.Error.WriteLine("Could not read location counts by territory.");
                return;
            }

            if (response["items"] is JArray territories)
                Console.WriteLine($"Territories returned: {territories.Count}");
        }
    }
}
