using System;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists the first page of routes scheduled for today through the next six days.</summary>
        public void ListRoutesByScheduleDate()
        {
            var start = DateTime.UtcNow.Date;
            var end = start.AddDays(6);
            var request = new JObject
            {
                ["filters"] = new JObject
                {
                    ["schedule_date"] = new JArray(start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                },
                ["timezone"] = "Etc/UTC",
                ["page"] = 1,
                ["per_page"] = 25
            };

            var manager = new Route4MeManagerV5(ActualApiKey);
            var page = manager.GetRoutesList(request, out var error);
            if (error != null || page == null)
            {
                Console.Error.WriteLine("Could not retrieve the route list.");
                return;
            }

            var routes = page["data"] as JArray;
            Console.WriteLine($"Routes on this page: {routes?.Count ?? 0}");
            Console.WriteLine($"Total matching routes: {page["meta"]?["total"]}");
        }
    }
}
