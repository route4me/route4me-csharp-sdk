using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Gets the complete legacy session-validation response for an explicitly supplied session and member.</summary>
        /// <param name="sessionGuid">The nonblank session GUID, preserved as one encoded query value.</param>
        /// <param name="memberId">The positive member ID, preserved as a 64-bit integer.</param>
        /// <param name="errorString">An empty string for a readable HTTP 200 response, or a fixed error description.</param>
        /// <returns>The complete JSON object, or null on failure, JSON null or an empty response.</returns>
        /// <remarks>
        /// Inspect the returned authenticated field; an HTTP 200 response does not establish authentication.
        /// Textual session_id values are preserved. The session and configured API key are sent in the published query.
        /// Do not log the request, inputs or response. Cookies and redirects are disabled.
        /// The existing ValidateSession method and MemberResponse type retain their behavior.
        /// </remarks>
        public JObject ValidateMemberSession(string sessionGuid, long memberId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(sessionGuid) || memberId <= 0)
            {
                errorString = "A session GUID and positive member ID are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return CompleteAsyncRequest(() => ValidateMemberSessionAsync(sessionGuid, memberId), out errorString);
        }

        private async Task<Tuple<JObject, string>> ValidateMemberSessionAsync(string sessionGuid, long memberId)
        {
            try
            {
                var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
                query.ParametersCollection.Add("session_guid", sessionGuid);
                query.ParametersCollection.Add("member_id", memberId.ToString(CultureInfo.InvariantCulture));
                query.ParametersCollection.Add("format", "json");
                var client = _legacyAccountGeofenceClientOverride ?? LegacyAccountGeofenceClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Get,
                    R4MEInfrastructureSettings.ValidateSession + query.Serialize()))
                {
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        if (response.StatusCode != HttpStatusCode.OK)
                            return Tuple.Create<JObject, string>(null, "Session validation request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                        var text = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var receipt = JsonConvert.DeserializeObject<JObject>(text, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(receipt, string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, string>(null, "Session validation response was not a JSON object.");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, string>(null, "Session validation request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, string>(null, "Session validation request failed.");
            }
        }
    }
}
