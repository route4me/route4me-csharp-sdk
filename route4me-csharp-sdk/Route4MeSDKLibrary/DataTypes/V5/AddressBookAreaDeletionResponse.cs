using System.Net;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The HTTP acknowledgment of a selected-area deletion request.</summary>
    public sealed class AddressBookAreaDeletionResponse
    {
        internal AddressBookAreaDeletionResponse(HttpStatusCode statusCode, string location, string rawBody)
        {
            StatusCode = statusCode;
            Location = location;
            RawBody = rawBody;
        }

        /// <summary>The returned HTTP status. Accepted (202) means the job was queued, not completed.</summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>The Location header as returned, or null when absent. The SDK does not request this location.</summary>
        public string Location { get; }

        /// <summary>The decoded response body, without JSON parsing or whitespace normalization.</summary>
        public string RawBody { get; }
    }
}
