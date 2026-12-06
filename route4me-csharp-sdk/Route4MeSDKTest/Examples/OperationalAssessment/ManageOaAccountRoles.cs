using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Sets the active state for the supplied Operational Assessment vendor ID.</summary>
        public void SetOaVendorActive(string oaApiKey, string vendorId, bool isActive)
        {
            var result = new Route4MeManager(oaApiKey).SetOaVendorActive(vendorId, isActive, out var error);
            ReportOaRoleManagementResult(result, error);
        }

        /// <summary>Sets the active state for the supplied Operational Assessment administrator ID.</summary>
        public void SetOaAdminActive(string oaApiKey, string adminId, bool isActive)
        {
            var result = new Route4MeManager(oaApiKey).SetOaAdminActive(adminId, isActive, out var error);
            ReportOaRoleManagementResult(result, error);
        }

        /// <summary>Sets the active state for the supplied Operational Assessment affiliate ID.</summary>
        public void SetOaAffiliateActive(string oaApiKey, string affiliateId, bool isActive)
        {
            var result = new Route4MeManager(oaApiKey).SetOaAffiliateActive(affiliateId, isActive, out var error);
            ReportOaRoleManagementResult(result, error);
        }

        /// <summary>Sets the active state for the supplied Operational Assessment participant ID.</summary>
        public void SetOaParticipantActive(string oaApiKey, string participantId, bool isActive)
        {
            var result = new Route4MeManager(oaApiKey).SetOaParticipantActive(participantId, isActive, out var error);
            ReportOaRoleManagementResult(result, error);
        }

        /// <summary>Updates the specified administrator with the supplied changes.</summary>
        public void UpdateOaAdmin(string oaApiKey, string adminId, JObject changes)
        {
            var result = new Route4MeManager(oaApiKey).UpdateOaAdmin(adminId, changes, out var error);
            ReportOaRoleManagementResult(result, error);
        }

        /// <summary>Deletes the supplied telematics connection for the specified participant.</summary>
        public void DeleteOaParticipantTelematicsConnection(string oaApiKey, string participantUserId, string connectionId)
        {
            var result = new Route4MeManager(oaApiKey).DeleteOaParticipantTelematicsConnection(participantUserId,
                connectionId, out var error);
            ReportOaRoleManagementResult(result, error);
        }

        /// <summary>Registers a participant using details supplied by the calling application.</summary>
        public void RegisterOaParticipant(string oaApiKey, JObject registration)
        {
            var result = new Route4MeManager(oaApiKey).RegisterOaParticipant(registration, out var error);
            ReportOaRoleManagementResult(result, error);
        }

        private static void ReportOaRoleManagementResult(JObject result, string error)
        {
            if (!string.IsNullOrEmpty(error))
                Console.Error.WriteLine(error);
            else
                Console.WriteLine(result == null ? "The response was empty." : "Received the account response.");
        }
    }
}
