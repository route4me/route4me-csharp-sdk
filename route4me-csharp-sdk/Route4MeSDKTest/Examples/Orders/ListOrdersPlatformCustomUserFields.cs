using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists the account's custom user fields through the orders-platform API.</summary>
        public void ListOrdersPlatformCustomUserFields()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var response = manager.GetOrdersPlatformCustomUserFields(out var error);
            if (error != null || response == null)
            {
                Console.Error.WriteLine("Could not list the orders-platform custom user fields.");
                return;
            }

            if (response["data"] is JArray fields)
                Console.WriteLine($"Orders-platform custom user fields returned: {fields.Count}");
        }
    }
}
