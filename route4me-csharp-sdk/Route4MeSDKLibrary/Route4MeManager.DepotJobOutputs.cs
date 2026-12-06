using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK.DataTypes;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string DepotJobViewPath = "/depots/api/v0.1/job/view/";
        private const string DepotJobDownloadPath = "/depots/api/v0.1/job/download/";
        private const string DepotChannelPath = "/depots/api/v0.1/channel/";
        private const string DepotDocumentationPath = "/depots/docs/";
        private const string DepotTerritoriesPath = "/depots/territory/api/v1.0/territory/";

        /// <summary>Reads the public depot service channel information.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete channel object, or null when absent or the request failed.</returns>
        /// <example><code>var channel = new Route4MeManager(null).GetDepotChannel(out var error);</code></example>
        public JObject GetDepotChannel(out string errorString)
        {
            return CompleteAsyncRequest(() => ReadDepotOutputAsync(string.Empty, DepotChannelPath, "Depot channel",
                ReadDepotJsonAsync<JObject>, "object"), out errorString);
        }

        /// <summary>Reads the public depot service Swagger documentation.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete Swagger object, or null when absent or the request failed.</returns>
        /// <example><code>var swagger = new Route4MeManager(null).GetDepotDocumentation(out var error);</code></example>
        public JObject GetDepotDocumentation(out string errorString)
        {
            return CompleteAsyncRequest(() => ReadDepotOutputAsync(string.Empty, DepotDocumentationPath,
                "Depot documentation", ReadDepotJsonAsync<JObject>, "object"), out errorString);
        }

        /// <summary>Reads the detailed view of a depot job, including locations and depots.</summary>
        /// <param name="jobId">The unescaped job ID, including any leading zeros.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response array, or null when the response is absent or the request failed.</returns>
        public JArray ViewDepotJob(string jobId, out string errorString)
        {
            return ReadDepotJobOutput<JArray>(jobId, DepotJobViewPath, "Depot job view", ReadDepotJsonAsync<JArray>,
                out errorString);
        }

        /// <summary>Downloads the binary output of a depot job.</summary>
        /// <param name="jobId">The unescaped job ID, including any leading zeros.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The successful response status, headers and body bytes, or null on failure.</returns>
        public DepotJobDownloadResponse DownloadDepotJob(string jobId, out string errorString)
        {
            return ReadDepotJobOutput<DepotJobDownloadResponse>(jobId, DepotJobDownloadPath, "Depot job download",
                ReadDepotJobDownloadAsync, out errorString);
        }

        /// <summary>Reads one explicit page from the apps-hosted depot territory collection.</summary>
        /// <param name="page">The unsigned page number sent to the service.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The successful HTTP response status, headers and body bytes, or null on failure.</returns>
        public DepotTerritoryResponse GetDepotTerritories(ulong page, out string errorString)
        {
            if (string.IsNullOrEmpty(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("page", page.ToString(CultureInfo.InvariantCulture));
            return CompleteAsyncRequest(() => ReadDepotOutputAsync(string.Empty, DepotTerritoriesPath,
                "Depot territory", ReadDepotTerritoryAsync, null, query), out errorString);
        }

        private T ReadDepotJobOutput<T>(string jobId, string path, string operation,
            Func<HttpResponseMessage, Task<T>> readResponse, out string errorString) where T : class
        {
            if (string.IsNullOrWhiteSpace(jobId) || jobId == "." || jobId == "..")
            {
                errorString = "A depot job ID other than a dot segment is required.";
                return null;
            }

            return CompleteAsyncRequest(() => ReadDepotOutputAsync(jobId, path, operation, readResponse, "array"),
                out errorString);
        }

        private async Task<Tuple<T, string>> ReadDepotOutputAsync<T>(string pathSegment, string path, string operation,
            Func<HttpResponseMessage, Task<T>> readResponse, string jsonShape,
            LegacyEncodedQueryParameters query = null) where T : class
        {
            try
            {
                var endpoint = DepotJobHost + path + Uri.EscapeDataString(pathSegment) + query?.Serialize();
                var client = _depotJobClientOverride ?? DepotJobClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Get, endpoint))
                using (var response = await client.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create<T, string>(null, operation + " request failed (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                    var result = await readResponse(response).ConfigureAwait(false);
                    return Tuple.Create(result, string.Empty);
                }
            }
            catch (JsonException) when (jsonShape != null)
            {
                return Tuple.Create<T, string>(null, operation + " response was not a JSON " + jsonShape + ".");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<T, string>(null, operation + " request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<T, string>(null, operation + " request failed.");
            }
        }

        private static async Task<T> ReadDepotJsonAsync<T>(HttpResponseMessage response) where T : JToken
        {
            var json = response.Content == null ? string.Empty :
                await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            return JsonConvert.DeserializeObject<T>(json, new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            });
        }

        private static async Task<DepotJobDownloadResponse> ReadDepotJobDownloadAsync(HttpResponseMessage response)
        {
            var body = response.Content == null ? Array.Empty<byte>() :
                await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);

            return new DepotJobDownloadResponse(response.StatusCode, SnapshotDepotHeaders(response), body);
        }

        private static async Task<DepotTerritoryResponse> ReadDepotTerritoryAsync(HttpResponseMessage response)
        {
            var body = response.Content == null ? Array.Empty<byte>() :
                await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);

            return new DepotTerritoryResponse(response.StatusCode, SnapshotDepotHeaders(response), body);
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>> SnapshotDepotHeaders(HttpResponseMessage response)
        {
            var headers = response.Headers.AsEnumerable();
            if (response.Content != null) headers = headers.Concat(response.Content.Headers);
            var snapshot = headers
                .GroupBy(header => header.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key,
                    group => (IReadOnlyList<string>)Array.AsReadOnly(group.SelectMany(header => header.Value).ToArray()),
                    StringComparer.OrdinalIgnoreCase);
            return new ReadOnlyDictionary<string, IReadOnlyList<string>>(snapshot);
        }
    }
}
