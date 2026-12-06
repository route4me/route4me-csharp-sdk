using System;
using System.Globalization;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Gets the complete legacy address response for one route destination.</summary>
        /// <param name="routeId">The unescaped ID of the route that contains the destination.</param>
        /// <param name="routeDestinationId">The positive 64-bit route destination ID.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <param name="includeNotes">True to request notes, false to disable them, or null to use the API default.</param>
        /// <returns>The complete JSON object, or null for an empty or JSON-null response or a failed request.</returns>
        public JObject GetLegacyRouteAddress(string routeId, long routeDestinationId, out string errorString,
            bool? includeNotes = null)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeDestinationId <= 0)
            {
                errorString = "A route ID and positive route destination ID are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            try
            {
                var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
                query.ParametersCollection.Add("route_id", routeId);
                query.ParametersCollection.Add("route_destination_id", routeDestinationId.ToString(CultureInfo.InvariantCulture));
                if (includeNotes.HasValue)
                    query.ParametersCollection.Add("notes", includeNotes.Value ? "1" : "0");

                var result = Task.Run(() => SubmitLegacyRouteMutationAsync(R4MEInfrastructureSettings.GetAddress,
                    query, null, "Legacy route address", HttpMethod.Get)).GetAwaiter().GetResult();
                errorString = result.Item2;
                return result.Item1;
            }
            catch (Exception)
            {
                errorString = "Legacy route address request failed.";
                return null;
            }
        }
    }
}
