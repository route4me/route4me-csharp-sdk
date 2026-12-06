using System;
using Newtonsoft.Json.Linq;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists V5 territories with address IDs.</summary>
        public void ListTerritoriesV5()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var response = manager.ListTerritories(new TerritoryListParameters { IncludeAddresses = true },
                out var error);
            if (error != null || response == null)
            {
                Console.Error.WriteLine("Could not list territories.");
                return;
            }

            var rows = response as JArray ?? response["results"] as JArray;
            if (rows != null) Console.WriteLine($"Territories returned: {rows.Count}");
        }
    }
}
