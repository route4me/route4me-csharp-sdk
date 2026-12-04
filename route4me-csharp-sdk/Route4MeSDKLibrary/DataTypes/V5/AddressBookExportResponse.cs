using System.Net;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The HTTP acknowledgment of an address book export request.</summary>
    public sealed class AddressBookExportResponse
    {
        internal AddressBookExportResponse(HttpStatusCode statusCode, string location, string rawBody)
        {
            StatusCode = statusCode;
            Location = location;
            RawBody = rawBody;
        }

        /// <summary>The actual HTTP status. Accepted (202) acknowledges a queued export, not a completed file.</summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>The original Location header, or null when absent.
        /// For a queued (202) acknowledgment, the SDK does not request this location.</summary>
        public string Location { get; }

        /// <summary>The decoded response body without JSON parsing or whitespace normalization.</summary>
        public string RawBody { get; }
    }
}
