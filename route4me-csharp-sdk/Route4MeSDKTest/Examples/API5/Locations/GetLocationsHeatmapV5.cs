using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads heatmap data for address-book locations at a given zoom level.</summary>
        public void GetLocationsHeatmapV5()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var request = new JObject
            {
                ["filters"] = new JObject { ["search_query"] = string.Empty },
                ["zoom"] = 10
            };
            var heatmap = manager.GetLocationsHeatmap(request, out var error);
            if (error != null || heatmap == null)
            {
                Console.Error.WriteLine("Could not read the locations heatmap.");
                return;
            }

            if (heatmap["data"] is JArray rows)
                Console.WriteLine($"Heatmap rows returned: {rows.Count}");
        }
    }
}
