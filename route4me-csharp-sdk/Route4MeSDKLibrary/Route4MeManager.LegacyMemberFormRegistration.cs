using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Submits a legacy member signup with caller-supplied URL-encoded form fields.</summary>
        /// <param name="plan">The nonblank plan to send in both the query and the form body.</param>
        /// <param name="fields">
        /// Form fields supplied by the caller. Null values are omitted. Supply format=json to request a JSON response.
        /// The plan and manager API key are supplied separately.
        /// </param>
        /// <param name="errorString">An empty string on HTTP success, or a fixed error description.</param>
        /// <returns>The complete JSON response, or null on failure or an empty successful response.</returns>
        /// <remarks>Handle the supplied fields and response as confidential. Check the returned status to confirm signup.</remarks>
        public JObject RegisterLegacyMemberForm(string plan, IReadOnlyDictionary<string, string> fields,
            out string errorString)
        {
            if (string.IsNullOrWhiteSpace(plan))
            {
                errorString = "A legacy member registration plan is required.";
                return null;
            }

            if (fields == null)
            {
                errorString = "Legacy member form registration requires caller-supplied fields.";
                return null;
            }

            try
            {
                var form = new List<KeyValuePair<string, string>>
                {
                    new KeyValuePair<string, string>("plan", plan)
                };
                foreach (var field in fields)
                {
                    if (field.Value == null) continue;

                    if (string.IsNullOrEmpty(field.Key) ||
                        string.Equals(field.Key, "plan", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(field.Key, "api_key", StringComparison.OrdinalIgnoreCase))
                    {
                        errorString = "Legacy member form fields require names other than plan or api_key.";
                        return null;
                    }

                    form.Add(field);
                }

                var reply = Task.Run(() => SubmitLegacyMemberFormRegistrationAsync(plan, form)).GetAwaiter().GetResult();
                errorString = reply.Item2;
                return reply.Item1;
            }
            catch (OperationCanceledException)
            {
                errorString = "Legacy member form registration request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = "Legacy member form registration request failed.";
                return null;
            }
        }

        private async Task<Tuple<JObject, string>> SubmitLegacyMemberFormRegistrationAsync(string plan,
            List<KeyValuePair<string, string>> fields)
        {
            var query = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrWhiteSpace(_mApiKey) ? null : _mApiKey
            };
            query.ParametersCollection.Add("plan", plan);
            var endpoint = R4MEInfrastructureSettings.UserRegistration + query.Serialize();
            var client = _legacyRouteMutationClient ?? LegacyRouteMutationClient.Value;

            using (var content = new FormUrlEncodedContent(fields))
            using (var response = await client.PostWithTimeoutAsync(endpoint, content).ConfigureAwait(false))
            using (response.RequestMessage)
            {
                if (!response.IsSuccessStatusCode)
                {
                    var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                    return Tuple.Create<JObject, string>(null,
                        "Legacy member form registration request failed (HTTP " + status + ").");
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
                        "Legacy member form registration response was not a JSON object.");
                }
            }
        }
    }
}
