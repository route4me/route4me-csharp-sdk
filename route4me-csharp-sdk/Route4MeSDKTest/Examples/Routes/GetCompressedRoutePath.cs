using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Retrieves the encoded polyline for an existing route.</summary>
        public void GetCompressedRoutePath(string routeId)
        {
            var manager = new Route4MeManager(ActualApiKey);
            var route = manager.GetRouteCompressedPathPoints(routeId, out var error);
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine((string)route?["path"] ?? "No compressed path was returned.");
        }
    }
}
