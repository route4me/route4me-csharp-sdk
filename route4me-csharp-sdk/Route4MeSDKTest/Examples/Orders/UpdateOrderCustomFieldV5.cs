using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Updates the label of an existing test order custom field.</summary>
        public void UpdateOrderCustomFieldV5(long orderCustomFieldId, string label)
        {
            var changes = new JObject { ["order_custom_field_label"] = label };
            var manager = new Route4MeManagerV5(ActualApiKey);
            var response = manager.UpdateOrderCustomField(orderCustomFieldId, changes, out var error);
            if (error != null || response == null)
            {
                Console.Error.WriteLine("Could not update the order custom field.");
                return;
            }

            Console.WriteLine($"Order custom field update status: {response["status"]}");
        }
    }
}
