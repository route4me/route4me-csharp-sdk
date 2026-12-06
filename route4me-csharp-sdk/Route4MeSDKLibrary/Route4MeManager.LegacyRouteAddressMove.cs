using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Submits the supplied legacy route address changes.</summary>
        /// <param name="routeId">The explicit route ID, encoded as one query value.</param>
        /// <param name="changes">The JSON request object, typically containing an addresses array.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete route response object, or null when unavailable.</returns>
        public JObject MoveAddressesFromRoute(string routeId, JObject changes, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(routeId) || changes == null)
            {
                errorString = "A route ID and JSON address changes are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("route_id", routeId);
            return CompleteAsyncRequest(() => SubmitLegacyRouteMutationAsync(
                R4MEInfrastructureSettings.RouteHost, query, changes, "Route address move"), out errorString);
        }
    }
}
