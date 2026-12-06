using System;
using System.Globalization;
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
        /// <summary>Authenticates a legacy member using the published JSON request.</summary>
        /// <param name="email">The email string to send. Null is rejected.</param>
        /// <param name="password">The password string to send. Null is rejected.</param>
        /// <param name="errorString">An empty string on HTTP success, or a fixed error description.</param>
        /// <returns>The complete JSON response, or null on failure or an empty successful response.</returns>
        /// <remarks>The response can contain a session GUID and API key. Handle it as confidential.</remarks>
        public JObject AuthenticateLegacyMemberJson(string email, string password, out string errorString)
        {
            if (email == null || password == null)
            {
                errorString = "Legacy member authentication requires non-null email and password strings.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            var body = new JObject
            {
                ["strEmail"] = email,
                ["strPassword"] = password,
                ["format"] = "json"
            };

            return CompleteLegacyMemberJsonPost(R4MEInfrastructureSettings.UserAuthentication, query, body,
                "Legacy member authentication", out errorString);
        }

        private JObject CompleteLegacyMemberJsonPost(string endpoint, LegacyEncodedQueryParameters query,
            JObject body, string operation, out string errorString)
        {
            try
            {
                var payload = body.ToString(Formatting.None);
                var reply = Task.Run(() => SubmitLegacyMemberJsonPostAsync(endpoint + query.Serialize(), payload, operation))
                    .GetAwaiter().GetResult();
                errorString = reply.Item2;
                return reply.Item1;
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

        private async Task<Tuple<JObject, string>> SubmitLegacyMemberJsonPostAsync(string endpoint, string payload,
            string operation)
        {
            var client = _legacyRouteMutationClient ?? LegacyRouteMutationClient.Value;
            using (var content = new StringContent(payload, Encoding.UTF8))
            {
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                using (var response = await client.PostWithTimeoutAsync(endpoint, content).ConfigureAwait(false))
                using (response.RequestMessage)
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                        return Tuple.Create<JObject, string>(null,
                            operation + " request failed (HTTP " + status + ").");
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
                            operation + " response was not a JSON object.");
                    }
                }
            }
        }
    }
}
