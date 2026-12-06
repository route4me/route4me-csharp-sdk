using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string DeviceLicenseVerificationPath = "/api/device/verify_device_license.php";

        /// <summary>Submits a device license verification request, which may record a device entitlement.</summary>
        /// <param name="deviceId">An explicit, nonblank device identifier, sent unchanged.</param>
        /// <param name="deviceType">An explicit, nonblank device type, sent unchanged.</param>
        /// <param name="errorString">An empty string for HTTP 200, or a fixed error description.</param>
        /// <returns>The unparsed HTTP 200 response bytes, including an empty array for an empty body;
        /// null on failure. The response does not imply that a license was granted.</returns>
        public byte[] VerifyDeviceLicense(string deviceId, string deviceType, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(deviceType))
            {
                errorString = "A device ID and device type are required.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            try
            {
                var reply = Task.Run(() => VerifyDeviceLicenseCoreAsync(deviceId, deviceType))
                    .GetAwaiter().GetResult();
                errorString = reply.Item2;
                return reply.Item1;
            }
            catch (OperationCanceledException)
            {
                errorString = "Device license request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = "Device license request failed.";
                return null;
            }
        }

        private async Task<Tuple<byte[], string>> VerifyDeviceLicenseCoreAsync(string deviceId, string deviceType)
        {
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            var endpoint = LegacyAccountGeofenceHost + DeviceLicenseVerificationPath + query.Serialize();
            // Reuse the strict legacy client: ordinary TLS checks, no redirects or cookies, and no retry loop.
            var client = _legacyAccountGeofenceClientOverride ?? LegacyAccountGeofenceClient.Value;
            var payload = new JObject
            {
                ["device_id"] = deviceId,
                ["device_type"] = deviceType,
                ["format"] = "json"
            };
            using (var body = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            using (var response = await client.PostWithTimeoutAsync(endpoint, body).ConfigureAwait(false))
            using (response.RequestMessage)
            {
                if (response.StatusCode != HttpStatusCode.OK)
                {
                    var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                    return Tuple.Create<byte[], string>(null, "Device license request failed (HTTP " + status + ").");
                }

                var rawBody = response.Content == null ? Array.Empty<byte>() :
                    await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                return Tuple.Create(rawBody, string.Empty);
            }
        }
    }
}
