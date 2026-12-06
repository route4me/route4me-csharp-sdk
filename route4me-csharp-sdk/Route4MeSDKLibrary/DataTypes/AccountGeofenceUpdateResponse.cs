using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Net.Http;

namespace Route4MeSDK.DataTypes
{
    /// <summary>The HTTP 200 response to a legacy account geofence settings request.</summary>
    public sealed class AccountGeofenceUpdateResponse
    {
        internal AccountGeofenceUpdateResponse(HttpResponseMessage response, byte[] rawBody)
        {
            StatusCode = response.StatusCode;
            RawBody = rawBody;
            var headers = response.Headers.AsEnumerable();
            if (response.Content != null) headers = headers.Concat(response.Content.Headers);

            var snapshot = headers
                .GroupBy(header => header.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key,
                    group => (IReadOnlyList<string>)Array.AsReadOnly(group.SelectMany(header => header.Value).ToArray()),
                    StringComparer.OrdinalIgnoreCase);
            Headers = new ReadOnlyDictionary<string, IReadOnlyList<string>>(snapshot);
        }

        /// <summary>The actual HTTP response status.</summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>A case-insensitive snapshot of the response and content headers.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>> Headers { get; }

        /// <summary>The complete response bytes, or an empty array when the response has no body.</summary>
        public byte[] RawBody { get; }
    }
}
