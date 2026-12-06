using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists active Operational Assessment affiliates.</summary>
        public void ListOaActiveAffiliates(string oaApiKey)
        {
            var response = new Route4MeManager(oaApiKey).ListOaActiveAffiliates(out var error);
            ReportOaAccountCollectionRead(response, error);
        }

        /// <summary>Lists Operational Assessment affiliates with an optional limit.</summary>
        public void ListOaAffiliates(string oaApiKey, ulong? limit = null)
        {
            var response = new Route4MeManager(oaApiKey).ListOaAffiliates(out var error, limit);
            ReportOaAccountCollectionRead(response, error);
        }

        /// <summary>Lists non-active Operational Assessment participants.</summary>
        public void ListOaNonActiveParticipants(string oaApiKey)
        {
            var response = new Route4MeManager(oaApiKey).ListOaNonActiveParticipants(out var error);
            ReportOaAccountCollectionRead(response, error);
        }

        /// <summary>Reads the requested page of Operational Assessment telematics connections.</summary>
        public void ListOaTelematicsConnections(string oaApiKey, ulong offset, ulong limit)
        {
            var response = new Route4MeManager(oaApiKey).ListOaTelematicsConnections(offset, limit, out var error);
            ReportOaAccountCollectionRead(response, error);
        }

        /// <summary>Lists active Operational Assessment vendor accounts.</summary>
        public void ListOaActiveVendorAccounts(string oaApiKey)
        {
            var response = new Route4MeManager(oaApiKey).ListOaActiveVendorAccounts(out var error);
            ReportOaAccountCollectionRead(response, error);
        }

        /// <summary>Lists Operational Assessment vendor accounts.</summary>
        public void ListOaVendorAccounts(string oaApiKey)
        {
            var response = new Route4MeManager(oaApiKey).ListOaVendorAccounts(out var error);
            ReportOaAccountCollectionRead(response, error);
        }

        /// <summary>Lists active Operational Assessment administrators.</summary>
        public void ListOaActiveAdmins(string oaApiKey)
        {
            var response = new Route4MeManager(oaApiKey).ListOaActiveAdmins(out var error);
            ReportOaAccountCollectionRead(response, error);
        }

        /// <summary>Lists Operational Assessment administrators.</summary>
        public void ListOaAdmins(string oaApiKey)
        {
            var response = new Route4MeManager(oaApiKey).ListOaAdmins(out var error);
            ReportOaAccountCollectionRead(response, error);
        }

        private static void ReportOaAccountCollectionRead(JObject response, string error)
        {
            if (!string.IsNullOrEmpty(error))
                Console.Error.WriteLine(error);
            else
                Console.WriteLine(response == null ? "The response was empty." : "Received the account collection.");
        }
    }
}
