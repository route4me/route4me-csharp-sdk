using System;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string TelematicsGatewayVirtualVendorEndpoint = "https://production-api-telematics.route4me.com/api";

        /// <summary>Registers the virtual telematics vendor account for one member.</summary>
        /// <param name="memberId">The positive member ID to register explicitly.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete JSON receipt, or null on failure or an empty successful response.</returns>
        /// <remarks>
        /// The published GET performs registration with is_virtual=true and uses the manager's API key.
        /// Handle the response as confidential because it can contain a token.
        /// </remarks>
        public JObject RegisterVirtualTelematicsVendorAccount(long memberId, out string errorString)
        {
            if (memberId <= 0)
            {
                errorString = "A positive member ID is required.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return GetTelematicsTokenJson<JObject>(
                () => new Uri(TelematicsGatewayVirtualVendorEndpoint + "?api_key=" + Uri.EscapeDataString(_mApiKey) +
                    "&member_id=" + memberId.ToString(CultureInfo.InvariantCulture) + "&is_virtual=true"),
                "Virtual telematics vendor registration", "text/html", null,
                "Virtual telematics vendor registration returned invalid JSON.", out errorString,
                () => _telematicsGatewayReadClient ?? TelematicsGatewayReadClient.Value);
        }
    }
}
