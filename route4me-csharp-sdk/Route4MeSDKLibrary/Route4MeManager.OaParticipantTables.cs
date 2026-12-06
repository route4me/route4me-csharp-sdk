using System.Globalization;
using System.Net.Http;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string OaParticipantListingPath = "/api/v1/user/participants/plain";
        private const string OaConnectionTablePath = "/api/v1/user/telematics-connections";

        /// <summary>Reads a list of Operational Assessment participants.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <param name="offset">The optional number of entries to skip.</param>
        /// <param name="limit">The optional number of entries to request.</param>
        /// <returns>The complete response object, or null when unavailable.</returns>
        /// <remarks>The response can contain confidential account information. Avoid logging the response.</remarks>
        public JObject ListOaParticipants(out string errorString, ulong? offset = null, ulong? limit = null)
        {
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            if (offset.HasValue) query.ParametersCollection.Add("offset", offset.Value.ToString(CultureInfo.InvariantCulture));
            if (limit.HasValue) query.ParametersCollection.Add("limit", limit.Value.ToString(CultureInfo.InvariantCulture));
            return ReadOaJsonResponse(() => OaParticipantListingPath, query, "OA participants", out errorString);
        }

        /// <summary>Reads one table result for Operational Assessment participants.</summary>
        /// <param name="draw">The application's DataTables draw counter.</param>
        /// <param name="start">The starting index in the participant results.</param>
        /// <param name="length">The requested table length.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete table object with data, totals and draw, or null when unavailable.</returns>
        /// <remarks>The response can contain confidential account information. Avoid logging the response.</remarks>
        public JObject GetOaParticipantsTable(long draw, long start, long length, out string errorString)
        {
            return ReadOaMultipartTable(OaParticipantListingPath, "OA participant table", draw, start, length,
                out errorString);
        }

        /// <summary>Reads one table result for Operational Assessment telematics connections.</summary>
        /// <param name="draw">The application's DataTables draw counter.</param>
        /// <param name="start">The starting index in the connection results.</param>
        /// <param name="length">The requested table length.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete table object with data, totals and draw, or null when unavailable.</returns>
        /// <remarks>The response can contain confidential connection information. Avoid logging the response.</remarks>
        public JObject GetOaTelematicsConnectionsTable(long draw, long start, long length, out string errorString)
        {
            return ReadOaMultipartTable(OaConnectionTablePath, "OA telematics connection table", draw, start, length,
                out errorString);
        }

        private JObject ReadOaMultipartTable(string path, string operation, long draw, long start, long length,
            out string errorString)
        {
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            return ReadOaJsonResponse(() => path, query, operation, out errorString, HttpMethod.Post,
                createContent: () => CreateOaMultipartTableForm(draw, start, length));
        }

        private static MultipartFormDataContent CreateOaMultipartTableForm(long draw, long start, long length)
        {
            var form = new MultipartFormDataContent();
            try
            {
                AddOaMultipartTableField(form, "start", start);
                AddOaMultipartTableField(form, "length", length);
                AddOaMultipartTableField(form, "draw", draw);
                return form;
            }
            catch
            {
                form.Dispose();
                throw;
            }
        }

        private static void AddOaMultipartTableField(MultipartFormDataContent form, string name, long value)
        {
            var text = value.ToString(CultureInfo.InvariantCulture);
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(text)), name);
        }
    }
}
