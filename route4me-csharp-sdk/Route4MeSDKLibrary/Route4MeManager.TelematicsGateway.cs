using System;
using System.Net.Http;
using Newtonsoft.Json.Linq;
using Route4MeSDKLibrary;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private static readonly Lazy<HttpClient> TelematicsGatewayReadClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(
                new Uri(R4MEInfrastructureSettings.TelematicsGatewayConnections).GetLeftPart(UriPartial.Authority),
                allowAutoRedirect: false, useCookies: false));

        private readonly HttpClient _telematicsGatewayReadClient;

        internal Route4MeManager(string apiKey, Func<string, HttpClientHolder> acquireHttpClientHolder,
            HttpClient oaClientOverride, HttpClient depotJobClientOverride, HttpClient telematicsGatewayReadClient)
            : this(apiKey, acquireHttpClientHolder, oaClientOverride, depotJobClientOverride)
        {
            _telematicsGatewayReadClient = telematicsGatewayReadClient ??
                throw new ArgumentNullException(nameof(telematicsGatewayReadClient));
        }

        /// <summary>Lists the vehicles linked to a connection in the legacy telematics gateway.</summary>
        /// <param name="apiToken">The gateway API token, separate from the manager's Route4Me API key.</param>
        /// <param name="connectionToken">The connection token encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <returns>The complete vehicle array, including provider-specific fields, or null when unavailable.</returns>
        public JArray GetTelematicsGatewayConnectionVehicles(string apiToken, string connectionToken,
            out string errorString)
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

            return GetTelematicsTokenJson<JArray>(
                () => new Uri(R4MEInfrastructureSettings.TelematicsGatewayConnections + "/" +
                    Uri.EscapeDataString(connectionToken) + "/vehicles?api_token=" + Uri.EscapeDataString(apiToken)),
                "Legacy telematics gateway", "application/json", null,
                "Legacy telematics gateway returned invalid linked vehicle JSON.", out errorString,
                () => _telematicsGatewayReadClient ?? TelematicsGatewayReadClient.Value);
        }
    }
}
