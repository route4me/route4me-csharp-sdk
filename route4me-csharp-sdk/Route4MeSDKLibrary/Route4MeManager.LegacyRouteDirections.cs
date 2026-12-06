using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Recomputes directions for an existing legacy route.</summary>
        /// <param name="routeId">The route ID.</param>
        /// <param name="memberId">The positive member ID in the request's route parameters.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete route response, or null when unavailable.</returns>
        /// <example><code>var route = manager.RecomputeRouteDirections(routeId, memberId, out var error);</code></example>
        public JObject RecomputeRouteDirections(string routeId, long memberId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(routeId) || memberId <= 0)
            {
                errorString = "A route ID and positive member ID are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("route_id", routeId);
            query.ParametersCollection.Add("recompute_directions", "1");
            var body = new JObject { ["parameters"] = new JObject { ["member_id"] = memberId } };
            return CompleteAsyncRequest(() => SubmitLegacyRouteMutationAsync(
                R4MEInfrastructureSettings.RouteHost, query, body, "Route direction recomputation"), out errorString);
        }
    }
}
