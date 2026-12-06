using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists the account's orders custom fields.</summary>
        public void ListOrderCustomFields()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var response = manager.GetOrderCustomFields(out var error);
            if (error != null || response == null)
            {
                Console.Error.WriteLine("Could not list the order custom fields.");
                return;
            }

            if (response["data"] is JArray fields)
                Console.WriteLine($"Order custom fields returned: {fields.Count}");
        }
    }
}
