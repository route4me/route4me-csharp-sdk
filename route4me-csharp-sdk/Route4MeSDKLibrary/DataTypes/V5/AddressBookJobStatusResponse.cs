using System.Net;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The first HTTP response from an address-book job status request.</summary>
    public sealed class AddressBookJobStatusResponse
    {
        internal AddressBookJobStatusResponse(HttpStatusCode statusCode, string location, string runningTimeHeader,
            string rawBody)
        {
            StatusCode = statusCode;
            Location = location;
            RunningTimeHeader = runningTimeHeader;
            RawBody = rawBody;
        }

        /// <summary>The returned status. HTTP 303 points to the job result.</summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>The original Location header, or null when absent.</summary>
        public string Location { get; }

        /// <summary>The job running time header in seconds, or null when absent.</summary>
        public string RunningTimeHeader { get; }

        /// <summary>The decoded response body, including whitespace and any extra fields.</summary>
        public string RawBody { get; }
    }
}
