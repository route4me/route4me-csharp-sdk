using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Downloads the requested route as CSV and displays the size of the resulting file.</summary>
        public void ExportRouteV5(string routeId)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var content = manager.ExportRoute(routeId, out var error, allCustomFields: false,
                columns: new[] { "route_id" });

            if (error != null)
            {
                Console.Error.WriteLine("Route export failed.");
                return;
            }

            Console.WriteLine($"Downloaded {content.Length} bytes.");
        }
    }
}
