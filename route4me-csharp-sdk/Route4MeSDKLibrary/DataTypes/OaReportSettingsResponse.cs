using System.Net;

namespace Route4MeSDK.DataTypes
{
    /// <summary>The successful HTTP result of an Operational Assessment report settings operation.</summary>
    public sealed class OaReportSettingsResponse
    {
        internal OaReportSettingsResponse(HttpStatusCode statusCode, string rawBody)
        {
            StatusCode = statusCode;
            RawBody = rawBody;
        }

        /// <summary>The returned HTTP success status, including 204 for a response without content.</summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>The decoded response text with the JSON formatting preserved, or an empty string when absent.</summary>
        public string RawBody { get; }
    }
}
