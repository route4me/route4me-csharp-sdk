using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Gets the route destinations for an existing order.</summary>
        public void GetDestinationsByOrder(string orderUuid)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var result = manager.GetDestinationsByOrder(orderUuid, out var error);
            if (error != null || result == null)
            {
                Console.Error.WriteLine("Could not retrieve route destinations for the order.");
                return;
            }

            var destinations = result["items"] as JArray;
            Console.WriteLine($"Route destinations for the order: {destinations?.Count ?? 0}");
        }
    }
}
