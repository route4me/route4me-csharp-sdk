using System;
using System.Globalization;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDKLibrary;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string DepotJobHost = "https://apps.route4me.com";
        private const string DepotJobsPath = "/depots/api/v0.1/jobs/";
        private static readonly Lazy<HttpClient> DepotJobClient = new Lazy<HttpClient>(() =>
        {
            var client = HttpClientHolderManager.CreateHttpClient(DepotJobHost, allowAutoRedirect: false, useCookies: false);
            client.DefaultRequestHeaders.Accept.Clear();
            return client;
        });
        private readonly HttpClient _depotJobClientOverride;

        internal Route4MeManager(string apiKey, Func<string, HttpClientHolder> acquireHttpClientHolder,
            HttpClient oaClientOverride, HttpClient depotJobClientOverride)
            : this(apiKey, acquireHttpClientHolder, oaClientOverride)
        {
            _depotJobClientOverride = depotJobClientOverride;
        }

        /// <summary>Reads the depot jobs API response for a single job ID.</summary>
        /// <param name="jobId">The unescaped job ID, including any leading zeros.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response array, or null when the response is absent or the request failed.</returns>
        public JArray GetDepotJob(string jobId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(jobId) || jobId == "." || jobId == "..")
            {
                errorString = "A depot job ID other than a dot segment is required.";
                return null;
            }

            if (string.IsNullOrEmpty(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return CompleteAsyncRequest(() => GetDepotJobAsync(jobId), out errorString);
        }

        private async Task<Tuple<JArray, string>> GetDepotJobAsync(string jobId)
        {
            try
            {
                var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
                var endpoint = DepotJobHost + DepotJobsPath + Uri.EscapeDataString(jobId) + query.Serialize();
                var client = _depotJobClientOverride ?? DepotJobClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Get, endpoint))
                using (var response = await client.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create<JArray, string>(null, "Depot job request failed (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                    var json = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var result = JsonConvert.DeserializeObject<JArray>(json, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                    return Tuple.Create(result, string.Empty);
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JArray, string>(null, "Depot job response was not a JSON array.");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JArray, string>(null, "Depot job request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<JArray, string>(null, "Depot job request failed.");
            }
        }
    }
}
