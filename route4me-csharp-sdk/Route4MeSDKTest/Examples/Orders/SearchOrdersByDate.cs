using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists up to 20 orders created within a range of Unix timestamps.</summary>
        public void SearchOrdersByDate(long start, long end)
        {
            var request = new JObject
            {
                ["filters"] = new JObject { ["created_timestamp"] = new JArray(start, end) },
                ["order_by"] = new JArray { new JArray("created_timestamp", "desc") },
                ["limit"] = 20,
                ["offset"] = 0
            };

            var manager = new Route4MeManagerV5(ActualApiKey);
            var result = manager.SearchOrders(request, out var error);
            if (error != null || !(result?["results"] is JArray orders))
            {
                Console.Error.WriteLine("Could not search orders.");
                return;
            }

            Console.WriteLine($"Orders returned: {orders.Count}");
        }
    }
}
