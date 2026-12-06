using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Deletes an orders-platform custom user field by its UUID.</summary>
        public void DeleteOrdersPlatformCustomField(string orderCustomFieldUuid)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var result = manager.DeleteOrdersPlatformCustomUserField(orderCustomFieldUuid, out var error);
            if (error != null)
            {
                Console.Error.WriteLine("Could not delete the orders-platform custom field.");
                return;
            }

            var field = (result?["data"] ?? result?["Data"]) as JObject;
            var deletedUuid = (string)field?["order_custom_field_uuid"];
            Console.WriteLine(deletedUuid == null
                ? "The API did not return the deleted field UUID."
                : $"Deleted field UUID: {deletedUuid}");
        }
    }
}
