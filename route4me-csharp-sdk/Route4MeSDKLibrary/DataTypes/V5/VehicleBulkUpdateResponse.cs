using System.Collections.Generic;
using System.Net;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The HTTP acknowledgment of a V5 bulk vehicle update.</summary>
    public sealed class VehicleBulkUpdateResponse
    {
        internal VehicleBulkUpdateResponse(HttpStatusCode statusCode,
            IReadOnlyDictionary<string, IReadOnlyList<string>> headers, string rawBody)
        {
            StatusCode = statusCode;
            Headers = headers;
            RawBody = rawBody;
        }

        /// <summary>The HTTP 202 status acknowledging the submission.</summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>A case-insensitive snapshot of the response and content headers.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>> Headers { get; }

        /// <summary>The complete decoded response body with its original JSON formatting, or an empty string.</summary>
        public string RawBody { get; }
    }
}
