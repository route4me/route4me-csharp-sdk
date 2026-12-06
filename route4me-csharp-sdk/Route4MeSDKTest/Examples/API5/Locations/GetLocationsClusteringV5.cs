using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads clusters for address-book locations at a given zoom level.</summary>
        public void GetLocationsClusteringV5()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var request = new JObject
            {
                ["filters"] = new JObject { ["search_query"] = string.Empty },
                ["clustering"] = new JObject { ["zoom"] = 10 },
                ["with_clusters"] = true
            };
            var response = manager.GetLocationsClustering(request, out var error);
            if (error != null || response == null)
            {
                Console.Error.WriteLine("Could not read clustered locations.");
                return;
            }

            if (response["clusters"] is JArray clusters)
                Console.WriteLine($"Clusters returned: {clusters.Count}");
        }
    }
}
