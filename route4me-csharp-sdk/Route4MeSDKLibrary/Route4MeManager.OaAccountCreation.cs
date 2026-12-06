using System;
using System.Net.Http;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string OaAccountCreationUserPath = "/api/v1/user/";

        /// <summary>Creates an Operational Assessment administrator using the supplied JSON fields.</summary>
        /// <param name="account">The non-null, caller-supplied account payload. The service validates individual fields.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, including data, or null when unavailable.</returns>
        /// <remarks>The payload and response can contain confidential account information. Do not log or print them.</remarks>
        public JObject CreateOaAdmin(JObject account, out string errorString)
        {
            return SendOaAccountCreation(() => OaAccountCreationUserPath + "admins", account,
                "OA administrator creation", out errorString);
        }

        /// <summary>Creates an Operational Assessment participant using the supplied JSON fields.</summary>
        /// <param name="account">The non-null, caller-supplied account payload. It is sent without a payload envelope.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, including data, or null when unavailable.</returns>
        /// <remarks>
        /// This uses the participants collection, separately from RegisterOaParticipant.
        /// The payload and response can contain confidential account information. Do not log or print them.
        /// </remarks>
        public JObject CreateOaParticipant(JObject account, out string errorString)
        {
            return SendOaAccountCreation(() => OaAccountCreationUserPath + "participants", account,
                "OA participant creation", out errorString);
        }

        /// <summary>Creates one telematics connection for the explicitly selected Operational Assessment participant.</summary>
        /// <param name="participantUserId">The unescaped participant ID used in the request path.</param>
        /// <param name="connection">The non-null JSON payload. Supplied fields, including any body identifier, are unchanged.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, including data and metadata, or null when unavailable.</returns>
        /// <remarks>
        /// Supply the intended participant and connection settings explicitly.
        /// The payload and response can contain confidential connection information. Do not log or print them.
        /// </remarks>
        public JObject CreateOaParticipantTelematicsConnection(string participantUserId, JObject connection,
            out string errorString)
        {
            if (string.IsNullOrWhiteSpace(participantUserId) || participantUserId == "." || participantUserId == "..")
            {
                errorString = "An OA participant ID other than a dot segment is required.";
                return null;
            }
            return SendOaAccountCreation(() => OaAccountCreationUserPath + "participants/" +
                Uri.EscapeDataString(participantUserId) + "/telematics-connection", connection,
                "OA participant connection creation", out errorString);
        }

        /// <summary>Creates an Operational Assessment vendor account using the supplied JSON fields.</summary>
        /// <param name="account">The non-null, caller-supplied payload, including vendor_id when supplied.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, including data, or null when unavailable.</returns>
        /// <remarks>The payload and response can contain confidential account information. Do not log or print them.</remarks>
        public JObject CreateOaVendor(JObject account, out string errorString)
        {
            return SendOaAccountCreation(() => OaAccountCreationUserPath + "vendors", account,
                "OA vendor creation", out errorString);
        }

        private JObject SendOaAccountCreation(Func<string> path, JObject body, string operation,
            out string errorString)
        {
            if (body == null)
            {
                errorString = "An OA creation payload is required.";
                return null;
            }
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            return ReadOaJsonResponse(path, query, operation, out errorString, HttpMethod.Post, body);
        }
    }
}
