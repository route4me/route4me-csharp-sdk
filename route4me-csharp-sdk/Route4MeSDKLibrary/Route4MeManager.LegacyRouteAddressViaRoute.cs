using System;
using System.Globalization;
using System.Net.Http;
using System.Threading.Tasks;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string LegacyRouteAddressViaRouteEndpoint = "https://www.route4me.com/api.v4/route.php";

        /// <summary>Reads a legacy route address through the WWW route endpoint.</summary>
        /// <param name="routeId">The unescaped route ID.</param>
        /// <param name="routeDestinationId">The positive 64-bit route destination ID.</param>
        /// <param name="errorString">An empty string on HTTP success, or a fixed error description.</param>
        /// <returns>The complete HTTP 2xx body bytes, including an empty array, or null on failure.</returns>
        public byte[] GetLegacyRouteAddressViaRoute(string routeId, long routeDestinationId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeDestinationId <= 0)
            {
                errorString = "A route ID and positive route destination ID are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            try
            {
                var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
                query.ParametersCollection.Add("route_id", routeId);
                query.ParametersCollection.Add("route_destination_id", routeDestinationId.ToString(CultureInfo.InvariantCulture));

                var result = Task.Run(() => ReadLegacyRouteAddressViaRouteAsync(query)).GetAwaiter().GetResult();
                errorString = result.Item2;
                return result.Item1;
            }
            catch (OperationCanceledException)
            {
                errorString = "Legacy route endpoint address request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = "Legacy route endpoint address request failed.";
                return null;
            }
        }

        private async Task<Tuple<byte[], string>> ReadLegacyRouteAddressViaRouteAsync(LegacyEncodedQueryParameters query)
        {
            var client = _legacyAccountGeofenceClientOverride ?? LegacyAccountGeofenceClient.Value;
            using (var request = new HttpRequestMessage(HttpMethod.Get, LegacyRouteAddressViaRouteEndpoint + query.Serialize()))
            using (var response = await client.SendAsync(request).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                    return Tuple.Create<byte[], string>(null, "Legacy route endpoint address request failed (HTTP " +
                        ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                var body = response.Content == null ? Array.Empty<byte>() :
                    await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                return Tuple.Create(body, string.Empty);
            }
        }
    }
}
