using System;
using System.Net.Http;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Updates one Operational Assessment affiliate account.</summary>
        /// <param name="affiliateId">The unescaped OA affiliate account ID.</param>
        /// <param name="changes">The JSON fields to send. Only supplied fields are included.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null for an empty, JSON-null or failed response.</returns>
        public JObject UpdateOaAffiliate(string affiliateId, JObject changes, out string errorString)
        {
            if (!IsOaAccountResourceId(affiliateId))
            {
                errorString = "An OA affiliate ID other than a dot segment is required.";
                return null;
            }

            return SendOaAccountResourceUpdate(
                () => "/api/v1/user/affiliates/" + Uri.EscapeDataString(affiliateId),
                changes, "OA affiliate update", out errorString);
        }

        /// <summary>Updates one Operational Assessment participant account.</summary>
        /// <param name="participantId">The unescaped OA participant account ID.</param>
        /// <param name="changes">The JSON fields to send. Only supplied fields are included.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, including additional metadata, or null when unavailable.</returns>
        public JObject UpdateOaParticipant(string participantId, JObject changes, out string errorString)
        {
            if (!IsOaAccountResourceId(participantId))
            {
                errorString = "An OA participant ID other than a dot segment is required.";
                return null;
            }

            return SendOaAccountResourceUpdate(
                () => "/api/v1/user/participants/" + Uri.EscapeDataString(participantId),
                changes, "OA participant update", out errorString);
        }

        /// <summary>Updates only the name of an Operational Assessment participant's telematics connection.</summary>
        /// <param name="participantId">The unescaped OA participant account ID.</param>
        /// <param name="connectionId">The unescaped telematics connection ID.</param>
        /// <param name="name">The connection name. Null is rejected; an empty string is sent unchanged.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, including data and metadata, or null when unavailable.</returns>
        public JObject UpdateOaParticipantTelematicsConnectionName(string participantId, string connectionId,
            string name, out string errorString)
        {
            if (!IsOaAccountResourceId(participantId))
            {
                errorString = "An OA participant ID other than a dot segment is required.";
                return null;
            }
            if (!IsOaAccountResourceId(connectionId))
            {
                errorString = "An OA telematics connection ID other than a dot segment is required.";
                return null;
            }
            if (name == null)
            {
                errorString = "An OA telematics connection name is required.";
                return null;
            }

            return SendOaAccountResourceUpdate(
                () => "/api/v1/user/participants/" + Uri.EscapeDataString(participantId) +
                    "/telematics-connection/" + Uri.EscapeDataString(connectionId),
                new JObject { ["name"] = name }, "OA participant connection name update", out errorString);
        }

        /// <summary>Updates one Operational Assessment vendor account.</summary>
        /// <param name="vendorUserId">The unescaped OA vendor account ID, distinct from a numeric vendor_id body field.</param>
        /// <param name="changes">The JSON fields to send. Only supplied fields are included.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null for an empty, JSON-null or failed response.</returns>
        public JObject UpdateOaVendor(string vendorUserId, JObject changes, out string errorString)
        {
            if (!IsOaAccountResourceId(vendorUserId))
            {
                errorString = "An OA vendor account ID other than a dot segment is required.";
                return null;
            }

            return SendOaAccountResourceUpdate(
                () => "/api/v1/user/vendors/" + Uri.EscapeDataString(vendorUserId),
                changes, "OA vendor update", out errorString);
        }

        private static bool IsOaAccountResourceId(string id)
        {
            return !string.IsNullOrEmpty(id) && id != "." && id != "..";
        }

        private JObject SendOaAccountResourceUpdate(Func<string> path, JObject changes, string operation,
            out string errorString)
        {
            if (changes == null)
            {
                errorString = "An OA update payload is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            return ReadOaJsonResponse(path, query, operation, out errorString, HttpMethod.Put, changes);
        }
    }
}
