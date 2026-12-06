using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Submits two orders for creation using the supplied addresses.</summary>
        public void CreateOrdersInBatch(string firstAddress, string secondAddress)
        {
            var request = new JObject
            {
                ["data"] = new JArray(
                    new JObject { ["address_1"] = firstAddress },
                    new JObject { ["address_1"] = secondAddress })
            };

            var manager = new Route4MeManagerV5(ActualApiKey);
            var result = manager.BatchCreateOrders(request, out var error);
            if (error != null || result == null)
            {
                Console.Error.WriteLine("Could not submit the order batch.");
                return;
            }

            Console.WriteLine($"Batch status: {result["status"]}");
            Console.WriteLine($"Asynchronous request: {result["async"]}");
        }
    }
}
