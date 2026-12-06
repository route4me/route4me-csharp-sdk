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
        private static readonly Lazy<HttpClient> LegacyVehicleJsonUpdateClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(
                new Uri(R4MEInfrastructureSettings.Vehicle_V4).GetLeftPart(UriPartial.Authority),
                allowAutoRedirect: false, useCookies: false));

        /// <summary>Updates a legacy vehicle with an explicit JSON object.</summary>
        /// <param name="vehicleId">The 32-character vehicle ID, encoded as a single path segment.</param>
        /// <param name="changes">The fields to send. The service validates their values.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete JSON response object, or null when unavailable.</returns>
        public JObject UpdateLegacyVehicleJson(string vehicleId, JObject changes, out string errorString)
        {
            return UpdateLegacyVehicleJson(vehicleId, changes, () => LegacyVehicleJsonUpdateClient.Value, out errorString);
        }

        internal JObject UpdateLegacyVehicleJson(string vehicleId, JObject changes, Func<HttpClient> getClient,
            out string errorString)
        {
            if (string.IsNullOrWhiteSpace(vehicleId) || vehicleId.Length != 32 || changes == null)
            {
                errorString = "A 32-character vehicle ID and a JSON update object are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return CompleteAsyncRequest(() => SubmitLegacyVehicleJsonUpdateAsync(vehicleId, changes, getClient),
                out errorString);
        }

        private async Task<Tuple<JObject, string>> SubmitLegacyVehicleJsonUpdateAsync(string vehicleId, JObject changes,
            Func<HttpClient> getClient)
        {
            try
            {
                var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
                var endpoint = R4MEInfrastructureSettings.Vehicle_V4 + "/" + Uri.EscapeDataString(vehicleId) + query.Serialize();
                using (var request = new HttpRequestMessage(HttpMethod.Put, endpoint))
                {
                    request.Content = new StringContent(changes.ToString(Formatting.None), Encoding.UTF8);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    using (var response = await getClient().SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<JObject, string>(null, "Legacy vehicle update request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                        var json = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return Tuple.Create(JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        }), string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, string>(null, "Legacy vehicle update response was not a JSON object.");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, string>(null, "Legacy vehicle update request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, string>(null, "Legacy vehicle update request failed.");
            }
        }
    }
}
