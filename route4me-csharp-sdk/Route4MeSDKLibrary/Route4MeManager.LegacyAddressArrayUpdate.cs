using System;
using System.Globalization;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Submits a legacy route-address update containing an explicit addresses array.</summary>
        /// <param name="routeId">The intended route ID, encoded as one query value.</param>
        /// <param name="destinationId">The positive target destination ID, preserved as a 64-bit integer.</param>
        /// <param name="changes">The complete JSON request, including an addresses array. Empty arrays are allowed.</param>
        /// <param name="errorString">An empty string for an HTTP success, or a fixed error description.</param>
        /// <returns>The unparsed successful response bytes, including an empty array, or null on failure.</returns>
        /// <remarks>
        /// Supplied parameters and other properties are sent unchanged; the service validates their meaning.
        /// The response is not interpreted as confirmation that any address changed.
        /// Handle the request and response as confidential. The typed UpdateRouteDestination API is unchanged.
        /// </remarks>
        public byte[] UpdateRouteAddressWithAddresses(string routeId, long destinationId, JObject changes,
            out string errorString)
        {
            if (string.IsNullOrWhiteSpace(routeId) || destinationId <= 0)
            {
                errorString = "A route ID and positive route destination ID are required.";
                return null;
            }
            if (!(changes?["addresses"] is JArray))
            {
                errorString = "A JSON request containing an addresses array is required.";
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
            return CompleteAsyncRequest(() => SubmitLegacyRouteMutationAsync<byte[]>(
                R4MEInfrastructureSettings.GetAddress, query, changes, "Route address array update",
                content => content == null ? Task.FromResult(Array.Empty<byte>()) : content.ReadAsByteArrayAsync()),
                out errorString);
        }
    }
}
