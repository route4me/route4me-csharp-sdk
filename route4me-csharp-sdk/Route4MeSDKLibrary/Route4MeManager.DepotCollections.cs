using System;
using System.Globalization;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string DepotRoutesPath = "/depots/api/v0.1/routes/";

        /// <summary>Lists the depot jobs available to the configured account.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete jobs array, or null when the response is absent or the request failed.</returns>
        public JArray ListDepotJobs(out string errorString)
        {
            if (string.IsNullOrEmpty(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            // The job collection uses the same path as a single job without the ID segment.
            return CompleteAsyncRequest(() => GetDepotJobAsync(string.Empty), out errorString);
        }

        /// <summary>Lists the routes for one depot in the depot jobs API.</summary>
        /// <param name="depotId">The unescaped depot ID, including any leading zeros.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete object containing the routes, or null when absent or the request failed.</returns>
        public JObject GetDepotRoutes(string depotId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(depotId) || depotId == "." || depotId == "..")
            {
                errorString = "A depot ID other than a dot segment is required.";
                return null;
            }

            if (string.IsNullOrEmpty(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return CompleteAsyncRequest(() => GetDepotRoutesAsync(depotId), out errorString);
        }

        private async Task<Tuple<JObject, string>> GetDepotRoutesAsync(string depotId)
        {
            try
            {
                var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
                var endpoint = DepotJobHost + DepotRoutesPath + Uri.EscapeDataString(depotId) + query.Serialize();
                var client = _depotJobClientOverride ?? DepotJobClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Get, endpoint))
                using (var response = await client.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create<JObject, string>(null, "Depot routes request failed (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                    var json = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var result = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                    return Tuple.Create(result, string.Empty);
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, string>(null, "Depot routes response was not a JSON object.");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, string>(null, "Depot routes request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, string>(null, "Depot routes request failed.");
            }
        }
    }
}
