using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string AppLicensePurchaseEndpoint = R4MEInfrastructureSettings.MainHost +
            "/api/member/user_license.php";

        /// <summary>Records the receipt from an already completed mobile app license purchase.</summary>
        /// <param name="purchase">All eight values from the completed purchase.</param>
        /// <param name="errorString">An empty string for HTTP 200, or a fixed error description.</param>
        /// <returns>The complete response bytes, including a non-200 body, or null if no complete response arrived.</returns>
        /// <remarks>
        /// The operation submits a receipt to Route4Me. Handle its input and response as confidential.
        /// Interpret the service response before treating the license as confirmed.
        /// </remarks>
        public byte[] RecordAppLicensePurchase(AppLicensePurchase purchase, out string errorString)
        {
            if (purchase == null)
            {
                errorString = "A completed app license purchase receipt is required.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            try
            {
                var reply = Task.Run(() => SubmitAppLicensePurchaseAsync(purchase)).GetAwaiter().GetResult();
                errorString = reply.Item2;
                return reply.Item1;
            }
            catch (OperationCanceledException)
            {
                errorString = "App license receipt request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = "App license receipt request failed.";
                return null;
            }
        }

        private async Task<Tuple<byte[], string>> SubmitAppLicensePurchaseAsync(AppLicensePurchase purchase)
        {
            var body = new JObject
            {
                ["member_id"] = purchase.MemberId,
                ["session_guid"] = purchase.SessionGuid,
                ["device_id"] = purchase.DeviceId,
                ["device_type"] = purchase.DeviceType,
                ["subscription_name"] = purchase.SubscriptionName,
                ["token"] = purchase.Token,
                ["payload"] = purchase.Payload,
                ["format"] = purchase.Format
            };
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            var client = _legacyAccountGeofenceClientOverride ?? LegacyAccountGeofenceClient.Value;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8))
            {
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                using (var response = await client.PostWithTimeoutAsync(AppLicensePurchaseEndpoint + query.Serialize(),
                    content).ConfigureAwait(false))
                using (response.RequestMessage)
                {
                    var bytes = response.Content == null ? Array.Empty<byte>() :
                        await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (response.StatusCode == HttpStatusCode.OK)
                        return Tuple.Create(bytes, string.Empty);

                    var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                    return Tuple.Create(bytes, "App license receipt request failed (HTTP " + status + ").");
                }
            }
        }
    }
}
