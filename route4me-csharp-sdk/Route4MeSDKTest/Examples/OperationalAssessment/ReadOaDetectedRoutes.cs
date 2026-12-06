using System;
using System.Numerics;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists a member's detected routes for the supplied timestamp bounds.</summary>
        public void ListOaDetectedRoutes(string oaApiKey, BigInteger memberId, BigInteger timestampFrom,
            BigInteger timestampTo)
        {
            var manager = new Route4MeManager(oaApiKey);
            var response = manager.ListOaDetectedRoutes(memberId, timestampFrom, timestampTo, out var error);
            PrintDetectedRouteCount(response, error);
    }

        /// <summary>Reads the detected routes matching an internal route ID.</summary>
        public void ReadOaDetectedRoute(string oaApiKey, BigInteger memberId, string internalRouteId)
        {
            var manager = new Route4MeManager(oaApiKey);
            var response = manager.GetOaDetectedRoute(memberId, internalRouteId, out var error);
            PrintDetectedRouteCount(response, error);
        }

        private static void PrintDetectedRouteCount(JObject response, string error)
        {
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            var routes = response?["data"] as JArray;
            Console.WriteLine($"Detected routes returned: {routes?.Count ?? 0}");
        }
    }
}
