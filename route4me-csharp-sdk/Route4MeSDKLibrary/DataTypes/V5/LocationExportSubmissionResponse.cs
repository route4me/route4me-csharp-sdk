using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The HTTP acknowledgment of an asynchronous location export submission.</summary>
    public sealed class LocationExportSubmissionResponse
    {
        internal LocationExportSubmissionResponse(HttpResponseMessage response, byte[] rawBody)
        {
            StatusCode = response.StatusCode;
            Headers = CopyHeaders(response.Headers, response.Headers.Location?.OriginalString);
            ContentHeaders = CopyHeaders(response.Content?.Headers);
            RawBody = rawBody;
        }

        /// <summary>The HTTP status of the submission acknowledgment.</summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>Response headers, using case-insensitive names.</summary>
        public IReadOnlyDictionary<string, string[]> Headers { get; }

        /// <summary>Response content headers, using case-insensitive names.</summary>
        public IReadOnlyDictionary<string, string[]> ContentHeaders { get; }

        /// <summary>The acknowledgment body bytes, possibly empty.</summary>
        public byte[] RawBody { get; }

        private static IReadOnlyDictionary<string, string[]> CopyHeaders(HttpHeaders headers, string originalLocation = null)
        {
            var values = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            if (headers != null)
                foreach (var header in headers)
                    values.Add(header.Key, new List<string>(header.Value).ToArray());

            if (originalLocation != null && values.TryGetValue("Location", out var locations) && locations.Length == 1)
                locations[0] = originalLocation;

            return new ReadOnlyDictionary<string, string[]>(values);
        }
    }
}
