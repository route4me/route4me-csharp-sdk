using System.Globalization;
using System.Net.Http;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Deletes one destination through the legacy route endpoint.</summary>
        /// <param name="routeId">The explicit ID of the route containing the destination.</param>
        /// <param name="destinationId">The positive route destination ID, preserved as a 64-bit integer.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete JSON receipt, including the server's deleted field, or null when unavailable.</returns>
        /// <remarks>
        /// Sends a bodyless DELETE to /api.v4/route.php. The deleted field is not inferred from HTTP success.
        /// Empty or JSON-null successful replies return null. Invoke only for a destination you intend to remove.
        /// </remarks>
        /// <example><code>var receipt = manager.RemoveRouteDestinationViaRoute(testRouteId, testDestinationId, out var error);</code></example>
        public JObject RemoveRouteDestinationViaRoute(string routeId, long destinationId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(routeId) || destinationId <= 0)
            {
                errorString = "A route ID and positive route destination ID are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("route_id", routeId);
            query.ParametersCollection.Add("route_destination_id", destinationId.ToString(CultureInfo.InvariantCulture));
            query.ParametersCollection.Add("format", "json");
            return CompleteAsyncRequest(() => SubmitLegacyRouteMutationAsync(
                R4MEInfrastructureSettings.RouteHost, query, null, "Route destination deletion", HttpMethod.Delete),
                out errorString);
        }
    }
}
