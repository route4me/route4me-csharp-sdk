using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists a page of routes scheduled in the date range for the supplied timezone.</summary>
        public void ListRoutesByDateAndTimeZone(string startDate, string endDate, string timeZone)
        {
            var request = new JObject
            {
                ["filters"] = new JObject { ["schedule_date"] = new JArray(startDate, endDate) },
                ["timezone"] = timeZone,
                ["order_by"] = new JArray { new JArray("route_created_unix", "desc") },
                ["page"] = 1,
                ["per_page"] = 30
            };
            var manager = new Route4MeManagerV5(ActualApiKey);
            var page = manager.GetRoutesByDateTimeZone(request, out var error);
            if (error != null || page == null)
            {
                Console.Error.WriteLine("Could not retrieve routes for the supplied date range.");
                return;
            }

            var routes = page["data"] as JArray;
            Console.WriteLine($"Routes on this page: {routes?.Count ?? 0}");
        }
    }
}
