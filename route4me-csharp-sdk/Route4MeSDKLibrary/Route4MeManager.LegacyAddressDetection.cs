using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDKLibrary;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private static readonly Lazy<HttpClient> LegacyRouteMutationClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(new Uri(R4MEInfrastructureSettings.GetAddress)
                .GetLeftPart(UriPartial.Authority), allowAutoRedirect: false, useCookies: false));
        private readonly HttpClient _legacyRouteMutationClient;

        internal Route4MeManager(Func<string, HttpClientHolder> acquireHttpClientHolder,
            HttpClient legacyRouteMutationClient, string apiKey) : this(apiKey, acquireHttpClientHolder)
        {
            _legacyRouteMutationClient = legacyRouteMutationClient ??
                throw new ArgumentNullException(nameof(legacyRouteMutationClient));
        }

        /// <summary>Sets the detected-visit flag on one route destination.</summary>
        /// <param name="routeId">The ID of the route that contains the destination.</param>
        /// <param name="destinationId">The positive route destination ID.</param>
        /// <param name="isVisited">The explicit Boolean value to send.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        /// <example><code>var stop = manager.SetAddressDetectedVisited(routeId, destinationId, true, out var error);</code></example>
        public JObject SetAddressDetectedVisited(string routeId, long destinationId, bool isVisited,
            out string errorString)
        {
            return SetAddressDetectionFlag(routeId, destinationId, "is_visited", isVisited, "visit", out errorString);
        }

        /// <summary>Sets the detected-departure flag on one route destination.</summary>
        /// <param name="routeId">The ID of the route that contains the destination.</param>
        /// <param name="destinationId">The positive route destination ID.</param>
        /// <param name="isDeparted">The explicit Boolean value to send.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        /// <example><code>var stop = manager.SetAddressDetectedDeparted(routeId, destinationId, true, out var error);</code></example>
        public JObject SetAddressDetectedDeparted(string routeId, long destinationId, bool isDeparted,
            out string errorString)
        {
            return SetAddressDetectionFlag(routeId, destinationId, "is_departed", isDeparted, "departure", out errorString);
        }

        private JObject SetAddressDetectionFlag(string routeId, long destinationId, string flag, bool value,
            string operation, out string errorString)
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
            var body = new JObject { [flag] = value };
            return CompleteAsyncRequest(() => SubmitLegacyRouteMutationAsync(
                R4MEInfrastructureSettings.GetAddress, query, body, "Detected address " + operation), out errorString);
        }

        private Task<Tuple<JObject, string>> SubmitLegacyRouteMutationAsync(string endpoint,
            LegacyEncodedQueryParameters query, JObject body, string label, HttpMethod method = null)
        {
            return SubmitLegacyRouteMutationAsync(endpoint, query, body, label, async content =>
            {
                var text = content == null ? string.Empty :
                    await content.ReadAsStringAsync().ConfigureAwait(false);
                return JsonConvert.DeserializeObject<JObject>(text, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }, method);
        }

        private async Task<Tuple<T, string>> SubmitLegacyRouteMutationAsync<T>(string endpoint,
            LegacyEncodedQueryParameters query, JObject body, string label,
            Func<HttpContent, Task<T>> readResponse, HttpMethod method = null) where T : class
        {
            try
            {
                var client = _legacyRouteMutationClient ?? LegacyRouteMutationClient.Value;
                using (var request = new HttpRequestMessage(method ?? HttpMethod.Put, endpoint + query.Serialize()))
                {
                    if (body != null)
                    {
                        request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8);
                        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    }
                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<T, string>(null, label + " request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                        return Tuple.Create(await readResponse(response.Content).ConfigureAwait(false), string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<T, string>(null, label + " response was not a JSON object.");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<T, string>(null, label + " request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<T, string>(null, label + " request failed.");
            }
        }
    }
}
