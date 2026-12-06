using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Records or clears a member's visit to an existing route address.</summary>
        public void MarkAddressVisitedViaPut(string routeId, long addressId, long memberId, bool isVisited)
        {
            var manager = new Route4MeManager(ActualApiKey);
            var result = manager.MarkAddressVisitedViaPut(routeId, addressId, memberId, isVisited, out var error);
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine((bool?)result?["status"] == true
                ? "Address visit updated."
                : "The visit update was not confirmed.");
        }
    }
}
