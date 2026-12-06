using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Records or clears a member's departure from an existing route address.</summary>
        public void MarkAddressDepartedViaPut(string routeId, long addressId, long memberId, bool isDeparted)
        {
            var manager = new Route4MeManager(ActualApiKey);
            var result = manager.MarkAddressDepartedViaPut(routeId, addressId, memberId, isDeparted, out var error);
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine((bool?)result?["status"] == true
                ? "Address departure updated."
                : "The departure update was not confirmed.");
        }
    }
}
