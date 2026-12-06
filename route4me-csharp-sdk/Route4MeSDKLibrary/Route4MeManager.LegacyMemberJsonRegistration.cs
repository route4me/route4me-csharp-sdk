using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Submits a legacy member signup using a caller-supplied JSON request.</summary>
        /// <param name="plan">The nonblank plan to send in the query.</param>
        /// <param name="account">
        /// The JSON account fields. Include explicit chkTerms and strPassword_2 values and set format to the string json.
        /// </param>
        /// <param name="errorString">An empty string on HTTP success, or a fixed error description.</param>
        /// <returns>The complete JSON response, or null on failure or an empty successful response.</returns>
        /// <remarks>
        /// The SDK forwards the supplied fields. Handle the input and response as confidential.
        /// Check the response status before treating the signup as complete.
        /// </remarks>
        public JObject RegisterLegacyMemberJson(string plan, JObject account, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(plan))
            {
                errorString = "A legacy member registration plan is required.";
                return null;
            }

            if (account == null || !account.ContainsKey("chkTerms") || !account.ContainsKey("strPassword_2"))
            {
                errorString = "Legacy member registration requires explicit chkTerms and strPassword_2 fields.";
                return null;
            }

            if (account["format"]?.Type != JTokenType.String || (string)account["format"] != "json")
            {
                errorString = "Legacy member registration requires the JSON format string.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("plan", plan);
            return CompleteLegacyMemberJsonPost(R4MEInfrastructureSettings.UserRegistration, query, account,
                "Legacy member registration", out errorString);
        }
    }
}
