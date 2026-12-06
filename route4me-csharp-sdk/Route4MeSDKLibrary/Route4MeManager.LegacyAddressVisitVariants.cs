using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string LegacyApiAddressVisitEndpoint = R4MEInfrastructureSettings.MainHost +
            "/api/address/update_address_visited.php";
        private const string LegacyRouteAddressVisitEndpoint =
            "https://www.route4me.com/api/route/mark_address_visited.php";

        /// <summary>Sets or clears a legacy address visit through the bodyless API address endpoint.</summary>
        /// <param name="routeId">The route containing the address.</param>
        /// <param name="addressId">The positive address ID.</param>
        /// <param name="memberId">The positive member ID.</param>
        /// <param name="isVisited">True to mark the visit or false to clear it.</param>
        /// <param name="errorString">An empty string on HTTP success, or a fixed error description.</param>
        /// <returns>The unparsed HTTP success response bytes, or null on failure.</returns>
        public byte[] SetLegacyApiAddressVisited(string routeId, long addressId, long memberId, bool isVisited,
            out string errorString)
        {
            var query = CreateLegacyAddressVisitQuery(routeId, addressId, memberId, isVisited, out errorString);
            if (query == null) return null;

            return CompleteLegacyAddressVisitPut<byte[]>(LegacyApiAddressVisitEndpoint, query, null, null,
                "Legacy API address visit", ReadLegacyAddressVisitBytesAsync, out errorString);
        }

        /// <summary>Marks a legacy address as visited through the route action published by the Go SDK.</summary>
        /// <param name="routeId">The route containing the address.</param>
        /// <param name="addressId">The positive address ID.</param>
        /// <param name="memberId">The positive member ID.</param>
        /// <param name="errorString">An empty string on HTTP 200, or a fixed error description.</param>
        /// <returns>The complete JSON response, or null on failure or an empty HTTP 200 response.</returns>
        public JObject MarkLegacyRouteAddressVisited(string routeId, long addressId, long memberId, out string errorString)
        {
            var query = CreateLegacyAddressVisitQuery(routeId, addressId, memberId, true, out errorString);
            if (query == null) return null;

            query.ParametersCollection.Add("format", "json");
            return CompleteLegacyAddressVisitPut<JObject>(LegacyRouteAddressVisitEndpoint, query, "{}\n", HttpStatusCode.OK,
                "Legacy route address visit", ReadLegacyRouteVisitJsonAsync, out errorString);
        }

        private LegacyEncodedQueryParameters CreateLegacyAddressVisitQuery(string routeId, long addressId,
            long memberId, bool isVisited, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(routeId) || addressId <= 0 || memberId <= 0)
            {
                errorString = "A route ID and positive address and member IDs are required.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("route_id", routeId);
            query.ParametersCollection.Add("address_id", addressId.ToString(CultureInfo.InvariantCulture));
            query.ParametersCollection.Add("member_id", memberId.ToString(CultureInfo.InvariantCulture));
            query.ParametersCollection.Add("is_visited", isVisited ? "1" : "0");
            errorString = string.Empty;
            return query;
        }

        private T CompleteLegacyAddressVisitPut<T>(string endpoint, LegacyEncodedQueryParameters query, string body,
            HttpStatusCode? expectedStatus, string operation, Func<HttpResponseMessage, Task<T>> readReceipt,
            out string errorString) where T : class
        {
            try
            {
                var result = Task.Run(() => SubmitLegacyAddressVisitPutAsync(endpoint + query.Serialize(), body,
                    expectedStatus, operation, readReceipt)).GetAwaiter().GetResult();
                errorString = result.Item2;
                return result.Item1;
            }
            catch (JsonException)
            {
                errorString = operation + " response was not a JSON object.";
                return null;
            }
            catch (OperationCanceledException)
            {
                errorString = operation + " request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = operation + " request failed.";
                return null;
            }
        }

        private async Task<Tuple<T, string>> SubmitLegacyAddressVisitPutAsync<T>(string endpoint, string body,
            HttpStatusCode? expectedStatus, string operation, Func<HttpResponseMessage, Task<T>> readReceipt)
            where T : class
        {
            var client = _legacyAccountGeofenceClientOverride ?? LegacyAccountGeofenceClient.Value;
            using (var request = new HttpRequestMessage(HttpMethod.Put, endpoint))
            {
                if (body != null)
                {
                    request.Content = new StringContent(body, Encoding.UTF8);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                }

                using (var response = await client.SendAsync(request).ConfigureAwait(false))
                {
                    var isSuccess = expectedStatus.HasValue
                        ? response.StatusCode == expectedStatus.Value
                        : response.IsSuccessStatusCode;
                    if (!isSuccess)
                        return Tuple.Create<T, string>(null, operation + " request failed (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                    var receipt = await readReceipt(response).ConfigureAwait(false);
                    return Tuple.Create(receipt, string.Empty);
                }
            }
        }

        private static async Task<byte[]> ReadLegacyAddressVisitBytesAsync(HttpResponseMessage response)
        {
            return response.Content == null ? Array.Empty<byte>() :
                await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }

        private static async Task<JObject> ReadLegacyRouteVisitJsonAsync(HttpResponseMessage response)
        {
            var text = response.Content == null ? string.Empty :
                await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            return JsonConvert.DeserializeObject<JObject>(text, new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            });
        }
    }
}
