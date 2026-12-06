using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads the OA proxy data for a regular route ID.</summary>
        public void ReadOaRouteData(string oaApiKey, string routeId)
        {
            var manager = new Route4MeManager(oaApiKey);
            var response = manager.GetOaRouteData(routeId, out var error);
            PrintOaRouteDataSections(response, error);
        }

        /// <summary>Reads actual telemetry for an analyzed route ID.</summary>
        public void ReadOaActualRouteData(string oaApiKey, string analyzedRouteId)
        {
            var manager = new Route4MeManager(oaApiKey);
            var response = manager.GetOaActualRouteData(analyzedRouteId, out var error);
            PrintOaRouteDataSections(response, error);
        }

        /// <summary>Reads combined analysis data and metadata for an analyzed route ID.</summary>
        public void ReadOaCombinedRouteData(string oaApiKey, string analyzedRouteId)
        {
            var manager = new Route4MeManager(oaApiKey);
            var response = manager.GetOaCombinedRouteData(analyzedRouteId, out var error);
            PrintOaRouteDataSections(response, error);
        }

        private static void PrintOaRouteDataSections(JObject response, string error)
        {
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine($"Route data response sections: {response?.Count ?? 0}");
        }
    }
}
