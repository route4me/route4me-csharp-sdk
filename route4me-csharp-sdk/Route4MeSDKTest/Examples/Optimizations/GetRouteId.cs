using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Print the ID of the first route returned for an existing optimization.</summary>
        public void GetRouteId(string optimizationProblemId)
        {
            var route4Me = new Route4MeManager(ActualApiKey);
            var routeId = route4Me.GetRouteId(optimizationProblemId, out var error);
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine(string.IsNullOrEmpty(routeId) ? "No route ID was returned." : routeId);
        }
    }
}
