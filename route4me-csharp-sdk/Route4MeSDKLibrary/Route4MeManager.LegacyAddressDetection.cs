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
        private static readonly Lazy<HttpClient> LegacyAddressDetectionClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(new Uri(R4MEInfrastructureSettings.GetAddress)
                .GetLeftPart(UriPartial.Authority), allowAutoRedirect: false, useCookies: false));
        private readonly HttpClient _legacyAddressDetectionClient;

        internal Route4MeManager(Func<string, HttpClientHolder> acquireHttpClientHolder,
            HttpClient legacyAddressDetectionClient, string apiKey) : this(apiKey, acquireHttpClientHolder)
        {
            _legacyAddressDetectionClient = legacyAddressDetectionClient ??
                throw new ArgumentNullException(nameof(legacyAddressDetectionClient));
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
            return CompleteAsyncRequest(() => SubmitAddressDetectionFlagAsync(query, flag, value, operation),
                out errorString);
        }

        private async Task<Tuple<JObject, string>> SubmitAddressDetectionFlagAsync(
            LegacyEncodedQueryParameters query, string flag, bool value, string operation)
        {
            var label = "Detected address " + operation;
            try
            {
                var client = _legacyAddressDetectionClient ?? LegacyAddressDetectionClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Put,
                    R4MEInfrastructureSettings.GetAddress + query.Serialize()))
                {
                    var json = new JObject { [flag] = value };
                    request.Content = new StringContent(json.ToString(Formatting.None), Encoding.UTF8);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<JObject, string>(null, label + " request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                        var text = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return Tuple.Create(JsonConvert.DeserializeObject<JObject>(text, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        }), string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, string>(null, label + " response was not a JSON object.");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, string>(null, label + " request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, string>(null, label + " request failed.");
            }
        }
    }
}
