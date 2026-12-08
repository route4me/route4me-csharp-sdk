using System.Net.Http;
using System.Threading.Tasks;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Requests the distance between two addresses from the legacy distance endpoint.</summary>
        /// <param name="start">The start address, passed as an unescaped string.</param>
        /// <param name="end">The end address, passed as an unescaped string.</param>
        /// <param name="errorString">An empty string on HTTP success, or an error description.</param>
        /// <returns>The response text as supplied by the service, or null on failure.</returns>
        /// <example><code>
        /// var response = manager.CalculateDistance("100 Main St, Trenton, NJ", "200 Broad St, Newark, NJ", out var error);
        /// </code></example>
        public string CalculateDistance(string start, string end, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(start) || string.IsNullOrWhiteSpace(end))
            {
                errorString = "A start address and an end address are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("start", start);
            query.ParametersCollection.Add("end", end);
            return CompleteAsyncRequest(() => SubmitLegacyRouteMutationAsync(
                R4MEInfrastructureSettings.MainHost + "/api/distance.php", query, null, "Distance",
                content => content == null ? Task.FromResult(string.Empty) : content.ReadAsStringAsync(),
                HttpMethod.Get), out errorString);
        }
    }
}
