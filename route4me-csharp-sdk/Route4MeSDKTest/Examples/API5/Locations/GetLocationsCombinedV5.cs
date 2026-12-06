using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads a page of locations and the corresponding display columns.</summary>
        public void GetLocationsCombinedV5()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var request = new JObject
            {
                ["filters"] = new JObject { ["search_query"] = string.Empty },
                ["page"] = 1,
                ["per_page"] = 10
            };
            var response = manager.GetLocationsCombined(request, out var error);
            if (error != null || response == null)
            {
                Console.Error.WriteLine("Could not read the combined locations.");
                return;
            }

            if (response["data"] is JObject data && data["items"] is JArray items)
                Console.WriteLine($"Locations returned: {items.Count}");
            if (response["config"] is JObject config && config["columns"] is JArray columns)
                Console.WriteLine($"Columns returned: {columns.Count}");
        }
    }
}
