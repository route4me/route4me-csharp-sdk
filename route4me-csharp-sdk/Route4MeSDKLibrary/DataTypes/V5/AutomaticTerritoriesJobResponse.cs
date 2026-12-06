using System.Net;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The first HTTP response to an automatic-territories job submission.</summary>
    public sealed class AutomaticTerritoriesJobResponse
    {
        internal AutomaticTerritoriesJobResponse(HttpStatusCode statusCode, string jobId, string location,
            string rawBody)
        {
            StatusCode = statusCode;
            JobId = jobId;
            Location = location;
            RawBody = rawBody;
        }

        /// <summary>The HTTP status code returned by the service.</summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>The issued job ID, or null when it was absent.</summary>
        public string JobId { get; }

        /// <summary>The original Location header, or null when it was absent.</summary>
        public string Location { get; }

        /// <summary>The complete response body, including an empty acknowledgment.</summary>
        public string RawBody { get; }
    }
}
