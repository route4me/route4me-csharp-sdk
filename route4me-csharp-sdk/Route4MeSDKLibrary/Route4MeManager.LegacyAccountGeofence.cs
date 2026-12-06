using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Route4MeSDK.DataTypes;
using Route4MeSDKLibrary;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string LegacyAccountGeofenceHost = "https://api.route4me.com";
        private const string LegacyAccountGeofencePath = "/actions/myAccount_settings_action.php";
        private static readonly Lazy<HttpClient> LegacyAccountGeofenceClient = new Lazy<HttpClient>(() =>
        {
            var client = HttpClientHolderManager.CreateHttpClient(LegacyAccountGeofenceHost,
                allowAutoRedirect: false, useCookies: false);
            client.DefaultRequestHeaders.Accept.Clear();
            return client;
        });

        private readonly HttpClient _legacyAccountGeofenceClientOverride;

        internal Route4MeManager(HttpClient legacyAccountGeofenceClientOverride, string apiKey,
            Func<string, HttpClientHolder> acquireHttpClientHolder) : this(apiKey, acquireHttpClientHolder)
        {
            _legacyAccountGeofenceClientOverride = legacyAccountGeofenceClientOverride ??
                throw new ArgumentNullException(nameof(legacyAccountGeofenceClientOverride));
        }

        /// <summary>Submits the three legacy account geofence settings as supplied.</summary>
        /// <param name="geofenceType">The geofence type as form text.</param>
        /// <param name="geofenceSize">The geofence size as form text.</param>
        /// <param name="timeOnSite">The time on site as form text.</param>
        /// <param name="errorString">An empty string for HTTP 200, or a fixed error description.</param>
        /// <returns>The HTTP 200 response status, headers and unparsed body bytes, or null on failure.</returns>
        public AccountGeofenceUpdateResponse UpdateAccountGeofenceSettings(string geofenceType, string geofenceSize,
            string timeOnSite, out string errorString)
        {
            if (geofenceType == null || geofenceSize == null || timeOnSite == null)
            {
                errorString = "The geofence type, size and time on site are required.";
                return null;
            }

            if (string.IsNullOrEmpty(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            try
            {
                var reply = Task.Run(() => SubmitLegacyAccountGeofenceAsync(geofenceType, geofenceSize, timeOnSite))
                    .GetAwaiter().GetResult();
                errorString = reply.Item2;
                return reply.Item1;
            }
            catch (OperationCanceledException)
            {
                errorString = "Account geofence request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = "Account geofence request failed.";
                return null;
            }
        }

        private async Task<Tuple<AccountGeofenceUpdateResponse, string>> SubmitLegacyAccountGeofenceAsync(
            string geofenceType, string geofenceSize, string timeOnSite)
        {
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            var endpoint = LegacyAccountGeofenceHost + LegacyAccountGeofencePath + query.Serialize();
            var client = _legacyAccountGeofenceClientOverride ?? LegacyAccountGeofenceClient.Value;
            using (var body = new MultipartFormDataContent())
            {
                body.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(geofenceType)), "geofence_type");
                body.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(geofenceSize)), "geofence_size");
                body.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(timeOnSite)), "geofence_time_on_site");
                using (var response = await client.PostWithTimeoutAsync(endpoint, body).ConfigureAwait(false))
                using (response.RequestMessage)
                {
                    if (response.StatusCode != HttpStatusCode.OK)
                    {
                        var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                        return Tuple.Create<AccountGeofenceUpdateResponse, string>(null,
                            "Account geofence request failed (HTTP " + status + ").");
                    }

                    var rawBody = response.Content == null ? Array.Empty<byte>() :
                        await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    return Tuple.Create(new AccountGeofenceUpdateResponse(response, rawBody), string.Empty);
                }
            }
        }
    }
}
