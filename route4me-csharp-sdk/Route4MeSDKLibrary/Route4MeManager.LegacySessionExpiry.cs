using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string LegacySessionExpiryPath = "/datafeed/session/expire_session.php";

        /// <summary>Sends the published legacy session-expiry request for an explicitly supplied session and user.</summary>
        /// <param name="sessionGuid">The nonblank session GUID. Its text is preserved and encoded as one query value.</param>
        /// <param name="userId">The positive user ID, preserved as a 64-bit integer.</param>
        /// <param name="errorString">An empty string for HTTP 200, or a fixed error description.</param>
        /// <returns>The unparsed HTTP 200 body bytes, including an empty array, or null on failure.</returns>
        /// <remarks>
        /// This operation can end a session despite its GET verb. It does not infer that the session expired.
        /// The session credential is sent in the published query. Do not log the request, inputs or response bytes.
        /// Cookies and redirects are disabled. ValidateSession retains its separate contract.
        /// </remarks>
        public byte[] ExpireMemberSession(string sessionGuid, long userId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(sessionGuid) || userId <= 0)
            {
                errorString = "A session GUID and positive user ID are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return CompleteAsyncRequest(() => ExpireMemberSessionAsync(sessionGuid, userId), out errorString);
        }

        private async Task<Tuple<byte[], string>> ExpireMemberSessionAsync(string sessionGuid, long userId)
        {
            try
            {
                var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
                query.ParametersCollection.Add("session_guid", sessionGuid);
                query.ParametersCollection.Add("user_id", userId.ToString(CultureInfo.InvariantCulture));
                query.ParametersCollection.Add("format", "json");
                var client = _legacyAccountGeofenceClientOverride ?? LegacyAccountGeofenceClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Get,
                    LegacyAccountGeofenceHost + LegacySessionExpiryPath + query.Serialize()))
                using (var response = await client.SendAsync(request).ConfigureAwait(false))
                {
                    if (response.StatusCode != HttpStatusCode.OK)
                        return Tuple.Create<byte[], string>(null, "Session expiry request failed (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                    var body = response.Content == null ? Array.Empty<byte>() :
                        await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    return Tuple.Create(body, string.Empty);
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<byte[], string>(null, "Session expiry request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<byte[], string>(null, "Session expiry request failed.");
            }
        }
    }
}
