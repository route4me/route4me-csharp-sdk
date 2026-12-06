using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists the first page of destinations for an existing route.</summary>
        public void ListRouteDestinations(string routeId)
        {
            var request = new JObject
            {
                ["filters"] = new JObject { ["route_id"] = new JArray(routeId) },
                ["page"] = 1,
                ["per_page"] = 20
            };
            var manager = new Route4MeManagerV5(ActualApiKey);
            var result = manager.GetDestinationsList(request, out var error);
            if (error != null || result == null)
            {
                Console.Error.WriteLine("Could not retrieve the route destinations.");
                return;
            }

            var destinations = result["items"] as JArray;
            Console.WriteLine($"Destinations on this page: {destinations?.Count ?? 0}");
            Console.WriteLine($"Total matching destinations: {result["total_items_count"]}");
        }
    }
}
