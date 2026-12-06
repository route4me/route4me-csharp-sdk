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
        private static readonly Lazy<HttpClient> TelematicsGatewayResyncClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(
                new Uri(R4MEInfrastructureSettings.TelematicsGatewayConnections).GetLeftPart(UriPartial.Authority),
                allowAutoRedirect: false, useCookies: false));

        /// <summary>Starts vehicle resynchronization for a connection on the legacy telematics gateway.</summary>
        /// <remarks>
        /// The gateway uses GET for this operation, which changes synchronization state.
        /// An acknowledgment confirms receipt of the request. The SDK sends a single request and does not
        /// follow redirects, retry failures, or poll for completion.
        /// </remarks>
        /// <param name="apiToken">The gateway API token, separate from the manager's Route4Me API key.</param>
        /// <param name="connectionToken">The gateway connection token, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success or a credential-free error message.</param>
        /// <returns>The complete JSON acknowledgment, or null when a request or response error occurs.</returns>
        public JObject ResyncTelematicsGatewayConnectionVehicles(string apiToken, string connectionToken,
            out string errorString)
        {
            return ResyncTelematicsGatewayConnectionVehicles(apiToken, connectionToken,
                () => TelematicsGatewayResyncClient.Value, out errorString);
        }

        internal static JObject ResyncTelematicsGatewayConnectionVehicles(string apiToken, string connectionToken,
            Func<HttpClient> acquireClient, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(apiToken))
            {
                errorString = "A telematics gateway API token is required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(connectionToken) || connectionToken == "." || connectionToken == "..")
            {
                errorString = "A telematics connection token other than a dot segment is required.";
                return null;
            }

            return CompleteAsyncRequest(() => ResyncTelematicsGatewayConnectionVehiclesAsync(
                apiToken, connectionToken, acquireClient), out errorString);
        }

        private static async Task<Tuple<JObject, string>> ResyncTelematicsGatewayConnectionVehiclesAsync(
            string apiToken, string connectionToken, Func<HttpClient> acquireClient)
        {
            const string invalidResponse = "Telematics gateway resync did not return a JSON acknowledgment.";
            try
            {
                var uri = new Uri(R4MEInfrastructureSettings.TelematicsGatewayConnections + "/" +
                    Uri.EscapeDataString(connectionToken) + "/vehicles/resync?api_token=" +
                    Uri.EscapeDataString(apiToken));

                using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                {
                    request.Headers.Accept.ParseAdd("application/json");
                    using (var response = await acquireClient().SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<JObject, string>(null, "Telematics gateway resync request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                        var json = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var acknowledgment = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(acknowledgment,
                            acknowledgment == null ? invalidResponse : string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, string>(null, invalidResponse);
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, string>(null, "Telematics gateway resync request was canceled or timed out.");
            }
            catch (Exception)
            {
                // Transport diagnostics may contain the request URI and both tokens.
                return Tuple.Create<JObject, string>(null, "Telematics gateway resync request failed.");
            }
        }
    }
}
