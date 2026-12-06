using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Creates a text field through the orders-platform API.</summary>
        public void CreateOrdersPlatformCustomField(string name, string label)
        {
            var definition = new JObject
            {
                ["order_custom_field_name"] = name,
                ["order_custom_field_label"] = label,
                ["order_custom_field_type"] = "text",
                ["order_custom_field_type_info"] = new JObject { ["short_label"] = label }
            };
            var manager = new Route4MeManagerV5(ActualApiKey);
            var response = manager.CreateOrdersPlatformCustomUserField(definition, out var error);
            if (error != null || response == null)
            {
                Console.Error.WriteLine("Could not create the order custom user field.");
                return;
            }

            var field = response["data"] ?? response["Data"];
            Console.WriteLine($"Created field UUID: {field?["order_custom_field_uuid"]}");
        }
    }
}
