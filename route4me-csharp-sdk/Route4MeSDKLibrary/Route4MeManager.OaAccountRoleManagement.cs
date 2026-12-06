using System;
using System.Net.Http;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string OaRoleManagementUserPath = "/api/v1/user/";
        private static readonly HttpMethod OaVendorActivationMethod = new HttpMethod("PATCH");

        /// <summary>Sets the active state of one Operational Assessment vendor account.</summary>
        /// <param name="vendorId">The vendor ID, encoded as one path segment.</param>
        /// <param name="isActive">The explicit new active state.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        public JObject SetOaVendorActive(string vendorId, bool isActive, out string errorString)
        {
            if (!IsOaReadableResourceId(vendorId))
            {
                errorString = "An OA vendor ID other than a dot segment is required.";
                return null;
            }

            return SendOaRoleManagementRequest(
                () => OaRoleManagementUserPath + "vendors/" + Uri.EscapeDataString(vendorId),
                OaVendorActivationMethod, "OA vendor activation", out errorString, new JObject { ["is_active"] = isActive });
        }

        /// <summary>Updates the supplied fields of an Operational Assessment administrator.</summary>
        /// <param name="adminId">The administrator ID, encoded as one path segment.</param>
        /// <param name="changes">The complete JSON changes supplied by the caller.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        public JObject UpdateOaAdmin(string adminId, JObject changes, out string errorString)
        {
            if (!IsOaReadableResourceId(adminId))
            {
                errorString = "An OA administrator ID other than a dot segment is required.";
                return null;
            }

            if (changes == null)
            {
                errorString = "An OA administrator update payload is required.";
                return null;
            }

            return SendOaRoleManagementRequest(
                () => OaRoleManagementUserPath + "admins/" + Uri.EscapeDataString(adminId),
                HttpMethod.Put, "OA administrator update", out errorString, changes);
        }

        /// <summary>Deletes the specified participant's Operational Assessment telematics connection.</summary>
        /// <param name="participantUserId">The participant user's ID, encoded as one path segment.</param>
        /// <param name="connectionId">The telematics connection ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        public JObject DeleteOaParticipantTelematicsConnection(string participantUserId, string connectionId,
            out string errorString)
        {
            if (!IsOaReadableResourceId(participantUserId))
            {
                errorString = "An OA participant user ID other than a dot segment is required.";
                return null;
            }

            if (!IsOaReadableResourceId(connectionId))
            {
                errorString = "An OA telematics connection ID other than a dot segment is required.";
                return null;
            }

            return SendOaRoleManagementRequest(
                () => OaRoleManagementUserPath + "participants/" + Uri.EscapeDataString(participantUserId) +
                    "/telematics-connection/" + Uri.EscapeDataString(connectionId),
                HttpMethod.Delete, "OA telematics connection deletion", out errorString);
        }

        /// <summary>Registers a participant with the supplied Operational Assessment account details.</summary>
        /// <param name="registration">The complete registration JSON supplied by the caller.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        /// <remarks>The request and response can contain confidential account information. Avoid logging them.</remarks>
        public JObject RegisterOaParticipant(JObject registration, out string errorString)
        {
            if (registration == null)
            {
                errorString = "An OA participant registration payload is required.";
                return null;
            }

            return SendOaRoleManagementRequest(() => OaRoleManagementUserPath + "participants/register",
                HttpMethod.Post, "OA participant registration", out errorString, registration);
        }

        private JObject SendOaRoleManagementRequest(Func<string> path, HttpMethod method, string operation,
            out string errorString, JObject body = null)
        {
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            return ReadOaJsonResponse(path, query, operation, out errorString, method, body);
        }
    }
}
