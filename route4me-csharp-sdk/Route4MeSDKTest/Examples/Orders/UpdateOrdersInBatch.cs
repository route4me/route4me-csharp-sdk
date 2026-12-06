using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Sets the service time for two existing orders.</summary>
        public void UpdateOrdersInBatch(string firstOrderUuid, string secondOrderUuid, int serviceTime)
        {
            var request = new JObject
            {
                ["order_ids"] = new JArray(firstOrderUuid, secondOrderUuid),
                ["data"] = new JObject { ["service_time"] = serviceTime }
            };

            var manager = new Route4MeManagerV5(ActualApiKey);
            var updatedOrders = manager.BatchUpdateOrdersByIds(request, out var error);
            if (error != null || updatedOrders == null)
            {
                Console.Error.WriteLine("Could not update the selected orders.");
                return;
            }

            Console.WriteLine($"Orders returned: {updatedOrders.Count}");
        }
    }
}
