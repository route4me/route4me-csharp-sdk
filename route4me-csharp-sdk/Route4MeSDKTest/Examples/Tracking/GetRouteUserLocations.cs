using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists account members with a reported position for the specified route.</summary>
        public void GetRouteUserLocations(string routeId)
        {
            var manager = new Route4MeManager(ActualApiKey);
            var locations = manager.GetUserLocationsForRoute(routeId, out var error);
            if (locations == null)
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine($"Members with a position on the route: {locations.Length}");
        }
    }
}
