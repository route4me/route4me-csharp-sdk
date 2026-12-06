using System.Collections.Generic;
using System.Net;

namespace Route4MeSDK.DataTypes
{
    /// <summary>The successful HTTP result of a depot job download.</summary>
    public sealed class DepotJobDownloadResponse
    {
        internal DepotJobDownloadResponse(HttpStatusCode statusCode,
            IReadOnlyDictionary<string, IReadOnlyList<string>> headers, byte[] rawBody)
        {
            StatusCode = statusCode;
            Headers = headers;
            RawBody = rawBody;
        }

        /// <summary>The actual HTTP success status.</summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>A case-insensitive snapshot of the response and content headers.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>> Headers { get; }

        /// <summary>The complete response bytes, or an empty array when the response has no body.</summary>
        public byte[] RawBody { get; }
    }
}
