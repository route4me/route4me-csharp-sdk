using System.Net;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The first HTTP response from an automatic-territories job status request.</summary>
    public sealed class AutomaticTerritoriesJobStatusResponse
    {
        internal AutomaticTerritoriesJobStatusResponse(HttpStatusCode statusCode, string location, string status,
            string rawBody)
        {
            StatusCode = statusCode;
            Location = location;
            Status = status;
            RawBody = rawBody;
        }

        /// <summary>The HTTP status code returned by the service.</summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>The original Location header, or null when absent.</summary>
        public string Location { get; }

        /// <summary>The job status reported in a 200 response, or null when absent or redirected.</summary>
        public string Status { get; }

        /// <summary>The complete response body, including any extra fields.</summary>
        public string RawBody { get; }
    }
}
