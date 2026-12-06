using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string OaAccountCollectionUserPath = "/api/v1/user/";

        /// <summary>Lists active Operational Assessment affiliates.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete collection response, or null when unavailable.</returns>
        public JObject ListOaActiveAffiliates(out string errorString)
        {
            return ReadOaAccountCollection("affiliates/active", "OA active affiliates", out errorString);
        }

        /// <summary>Lists Operational Assessment affiliates with an optional page size.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <param name="limit">The optional request limit. Null uses the service default.</param>
        /// <returns>The complete collection response, or null when unavailable.</returns>
        public JObject ListOaAffiliates(out string errorString, ulong? limit = null)
        {
            return ReadOaAccountCollection("affiliates", "OA affiliates", out errorString, limit: limit);
        }

        /// <summary>Lists non-active Operational Assessment participants.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete collection response, or null when unavailable.</returns>
        /// <remarks>The response can contain confidential account information. Avoid logging the response.</remarks>
        public JObject ListOaNonActiveParticipants(out string errorString)
        {
            return ReadOaAccountCollection("participants/non-active", "OA non-active participants", out errorString);
        }

        /// <summary>Reads one requested page of Operational Assessment telematics connections.</summary>
        /// <param name="offset">The number of records to skip.</param>
        /// <param name="limit">The requested page size.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete collection response, including its metadata, or null when unavailable.</returns>
        /// <remarks>The response can contain confidential connection information. Avoid logging the response.</remarks>
        public JObject ListOaTelematicsConnections(ulong offset, ulong limit, out string errorString)
        {
            return ReadOaAccountCollection("telematics-connections", "OA telematics connections", out errorString,
                offset, limit);
        }

        /// <summary>Lists active Operational Assessment vendor accounts.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete collection response, or null when unavailable.</returns>
        public JObject ListOaActiveVendorAccounts(out string errorString)
        {
            return ReadOaAccountCollection("vendors/active", "OA active vendor accounts", out errorString);
        }

        /// <summary>Lists Operational Assessment vendor accounts.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete collection response, or null when unavailable.</returns>
        public JObject ListOaVendorAccounts(out string errorString)
        {
            return ReadOaAccountCollection("vendors", "OA vendor accounts", out errorString);
        }

        /// <summary>Lists active Operational Assessment administrators.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete collection response, or null when unavailable.</returns>
        public JObject ListOaActiveAdmins(out string errorString)
        {
            return ReadOaAccountCollection("admins/active", "OA active administrators", out errorString);
        }

        /// <summary>Lists Operational Assessment administrators.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete collection response, or null when unavailable.</returns>
        public JObject ListOaAdmins(out string errorString)
        {
            return ReadOaAccountCollection("admins", "OA administrators", out errorString);
        }

        private JObject ReadOaAccountCollection(string path, string operation, out string errorString,
            ulong? offset = null, ulong? limit = null)
        {
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            if (offset.HasValue)
                query.ParametersCollection.Add("offset", offset.Value.ToString(CultureInfo.InvariantCulture));
            if (limit.HasValue)
                query.ParametersCollection.Add("limit", limit.Value.ToString(CultureInfo.InvariantCulture));

            return ReadOaJsonResponse(() => OaAccountCollectionUserPath + path, query, operation, out errorString);
        }
    }
}
