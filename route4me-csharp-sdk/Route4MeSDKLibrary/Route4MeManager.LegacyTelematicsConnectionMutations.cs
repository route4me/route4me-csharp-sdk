using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private static readonly Lazy<HttpClient> LegacyTelematicsConnectionMutationClient = new Lazy<HttpClient>(() =>
        {
            var authority = new Uri(R4MEInfrastructureSettings.TelematicsConnection).GetLeftPart(UriPartial.Authority);
            var client = HttpClientHolderManager.CreateHttpClient(authority, allowAutoRedirect: false, useCookies: false);
            client.DefaultRequestHeaders.Accept.Clear();
            return client;
        });

        private readonly HttpClient _legacyTelematicsConnectionMutationClient;

        internal Route4MeManager(HttpClient legacyTelematicsConnectionMutationClient, string apiKey)
            : this(apiKey)
        {
            _legacyTelematicsConnectionMutationClient = legacyTelematicsConnectionMutationClient ??
                throw new ArgumentNullException(nameof(legacyTelematicsConnectionMutationClient));
        }

        /// <summary>Creates a legacy telematics connection using the published JSON body.</summary>
        /// <param name="apiToken">The member's telematics API token.</param>
        /// <param name="options">The vendor ID and optional JSON fields. Null strings are omitted.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete JSON object, or null on failure or when success has no object.</returns>
        /// <remarks>The response can contain credentials. Handle it as confidential.</remarks>
        public JObject CreateLegacyTelematicsConnectionJson(string apiToken, LegacyTelematicsConnectionJsonOptions options,
            out string errorString)
        {
            return SendLegacyTelematicsConnectionMutation(HttpMethod.Post, apiToken, null, options, out errorString);
        }

        /// <summary>Updates one legacy telematics connection using the published JSON body.</summary>
        /// <param name="apiToken">The member's telematics API token.</param>
        /// <param name="connectionToken">The exact connection token to update.</param>
        /// <param name="options">The vendor ID and optional JSON fields. Null strings are omitted.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete JSON object, or null on failure or when success has no object.</returns>
        /// <remarks>The response can contain credentials. Handle it as confidential.</remarks>
        public JObject UpdateLegacyTelematicsConnectionJson(string apiToken, string connectionToken,
            LegacyTelematicsConnectionJsonOptions options, out string errorString)
        {
            return SendLegacyTelematicsConnectionMutation(HttpMethod.Put, apiToken, connectionToken, options,
                out errorString);
        }

        /// <summary>Deletes one legacy telematics connection using a bodyless request.</summary>
        /// <param name="apiToken">The member's telematics API token.</param>
        /// <param name="connectionToken">The exact connection token to delete.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete JSON object, or null on failure or when success has no object.</returns>
        /// <remarks>The response can contain credentials. Handle it as confidential.</remarks>
        public JObject DeleteLegacyTelematicsConnection(string apiToken, string connectionToken, out string errorString)
        {
            return SendLegacyTelematicsConnectionMutation(HttpMethod.Delete, apiToken, connectionToken, null,
                out errorString);
        }

        private JObject SendLegacyTelematicsConnectionMutation(HttpMethod method, string apiToken,
            string connectionToken, LegacyTelematicsConnectionJsonOptions options, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(apiToken))
            {
                errorString = "A telematics API token is required.";
                return null;
            }

            if (method != HttpMethod.Post && string.IsNullOrWhiteSpace(connectionToken))
            {
                errorString = "A telematics connection token is required.";
                return null;
            }

            if (method != HttpMethod.Delete && options == null)
            {
                errorString = "Legacy telematics connection options are required.";
                return null;
            }

            try
            {
                var result = Task.Run(() => SubmitLegacyTelematicsConnectionMutationAsync(method, apiToken,
                    connectionToken, options)).GetAwaiter().GetResult();
                errorString = result.Item2;
                return result.Item1;
            }
            catch (OperationCanceledException)
            {
                errorString = "Legacy telematics connection request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = "Legacy telematics connection request failed.";
                return null;
            }
        }

        private async Task<Tuple<JObject, string>> SubmitLegacyTelematicsConnectionMutationAsync(HttpMethod method,
            string apiToken, string connectionToken, LegacyTelematicsConnectionJsonOptions options)
        {
            var url = R4MEInfrastructureSettings.TelematicsConnection + "?api_token=" + Uri.EscapeDataString(apiToken);
            if (connectionToken != null)
                url += "&connection_token=" + Uri.EscapeDataString(connectionToken);

            var client = _legacyTelematicsConnectionMutationClient ?? LegacyTelematicsConnectionMutationClient.Value;
            using (var deadline = method == HttpMethod.Post ? new CancellationTokenSource(TimeSpan.FromMinutes(5)) : null)
            using (var request = new HttpRequestMessage(method, url))
            {
                if (options != null)
                {
                    var body = new JObject { ["vendor_id"] = options.VendorId };
                    if (options.Name != null) body["name"] = options.Name;
                    if (options.UserName != null) body["username"] = options.UserName;
                    if (options.Password != null) body["password"] = options.Password;
                    if (options.ValidateRemoteCredentials != null)
                        body["validate_remote_credentials"] = options.ValidateRemoteCredentials;

                    request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                }

                using (var response = await client.SendAsync(request, deadline?.Token ?? CancellationToken.None)
                    .ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                        return Tuple.Create<JObject, string>(null,
                            "Legacy telematics connection request failed (HTTP " + status + ").");
                    }

                    var json = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    try
                    {
                        var result = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(result, string.Empty);
                    }
                    catch (JsonException)
                    {
                        return Tuple.Create<JObject, string>(null,
                            "Legacy telematics connection response was not a JSON object.");
                    }
                }
            }
        }
    }
}
