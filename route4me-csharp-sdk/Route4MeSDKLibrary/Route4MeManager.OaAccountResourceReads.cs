using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string OaAccountUserPath = "/api/v1/user/";

        /// <summary>Reads one affiliate from Route4Me Operational Assessment.</summary>
        /// <param name="affiliateId">The affiliate ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        public JObject GetOaAffiliate(string affiliateId, out string errorString)
        {
            return ReadOaAccountResource(() => OaAccountUserPath + "affiliates/", affiliateId, "OA affiliate",
                out errorString);
        }

        /// <summary>Reads one participant from Route4Me Operational Assessment.</summary>
        /// <param name="participantId">The participant ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        /// <remarks>The response can contain confidential account information. Avoid logging the response.</remarks>
        public JObject GetOaParticipant(string participantId, out string errorString)
        {
            return ReadOaAccountResource(() => OaAccountUserPath + "participants/", participantId, "OA participant",
                out errorString);
        }

        /// <summary>Reads one Operational Assessment telematics connection for the supplied participant.</summary>
        /// <param name="participantUserId">The participant user's ID, encoded as one path segment.</param>
        /// <param name="connectionId">The telematics connection ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        /// <remarks>The response can contain confidential connection information. Avoid logging the response.</remarks>
        public JObject GetOaParticipantTelematicsConnection(string participantUserId, string connectionId,
            out string errorString)
        {
            if (!IsOaReadableResourceId(participantUserId))
            {
                errorString = "An OA participant user ID other than a dot segment is required.";
                return null;
            }

            return ReadOaAccountResource(
                () => OaAccountUserPath + "participants/" + Uri.EscapeDataString(participantUserId) + "/telematics-connection/",
                connectionId, "OA participant telematics connection", out errorString);
        }

        /// <summary>Reads one vendor account from Route4Me Operational Assessment.</summary>
        /// <param name="vendorUserId">The vendor user's ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        public JObject GetOaVendor(string vendorUserId, out string errorString)
        {
            return ReadOaAccountResource(() => OaAccountUserPath + "vendors/", vendorUserId, "OA vendor",
                out errorString);
        }

        /// <summary>Reads one administrator from Route4Me Operational Assessment.</summary>
        /// <param name="adminId">The administrator ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        public JObject GetOaAdmin(string adminId, out string errorString)
        {
            return ReadOaAccountResource(() => OaAccountUserPath + "admins/", adminId, "OA administrator",
                out errorString);
        }

        private JObject ReadOaAccountResource(Func<string> prefix, string id, string operation, out string errorString)
        {
            if (!IsOaReadableResourceId(id))
            {
                errorString = "An " + operation + " ID other than a dot segment is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            return ReadOaJsonResponse(() => prefix() + Uri.EscapeDataString(id), query, operation, out errorString);
        }

        private static bool IsOaReadableResourceId(string id)
        {
            return !string.IsNullOrWhiteSpace(id) && id != "." && id != "..";
        }
    }
}
