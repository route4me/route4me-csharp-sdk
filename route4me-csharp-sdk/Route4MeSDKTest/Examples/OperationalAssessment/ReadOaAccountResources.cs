using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads an affiliate using the supplied Operational Assessment API key and affiliate ID.</summary>
        public void ReadOaAffiliate(string oaApiKey, string affiliateId)
        {
            var result = new Route4MeManager(oaApiKey).GetOaAffiliate(affiliateId, out var error);
            ReportOaAccountResourceRead(result, error);
        }

        /// <summary>Reads a participant by ID.</summary>
        public void ReadOaParticipant(string oaApiKey, string participantId)
        {
            var result = new Route4MeManager(oaApiKey).GetOaParticipant(participantId, out var error);
            ReportOaAccountResourceRead(result, error);
        }

        /// <summary>Reads one telematics connection for the supplied participant.</summary>
        public void ReadOaParticipantTelematicsConnection(string oaApiKey, string participantUserId,
            string connectionId)
        {
            var result = new Route4MeManager(oaApiKey).GetOaParticipantTelematicsConnection(participantUserId,
                connectionId, out var error);
            ReportOaAccountResourceRead(result, error);
        }

        /// <summary>Reads an Operational Assessment vendor account by the vendor user's ID.</summary>
        public void ReadOaVendor(string oaApiKey, string vendorUserId)
        {
            var result = new Route4MeManager(oaApiKey).GetOaVendor(vendorUserId, out var error);
            ReportOaAccountResourceRead(result, error);
        }

        /// <summary>Reads an Operational Assessment administrator by ID.</summary>
        public void ReadOaAdmin(string oaApiKey, string adminId)
        {
            var result = new Route4MeManager(oaApiKey).GetOaAdmin(adminId, out var error);
            ReportOaAccountResourceRead(result, error);
        }

        private static void ReportOaAccountResourceRead(JObject result, string error)
        {
            if (!string.IsNullOrEmpty(error))
                Console.Error.WriteLine(error);
            else
                Console.WriteLine(result == null ? "The response was empty." : "Received the account resource.");
        }
    }
}
