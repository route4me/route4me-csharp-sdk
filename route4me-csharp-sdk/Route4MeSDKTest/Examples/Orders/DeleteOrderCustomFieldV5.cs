using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Deletes a custom field created for testing.</summary>
        public void DeleteOrderCustomFieldV5(long testOrderCustomFieldId)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var response = manager.DeleteOrderCustomField(testOrderCustomFieldId, out var error);
            if (error != null || response == null)
            {
                Console.Error.WriteLine("Could not delete the order custom field.");
                return;
            }

            Console.WriteLine($"Order custom field delete status: {response["status"]}");
        }
    }
}
