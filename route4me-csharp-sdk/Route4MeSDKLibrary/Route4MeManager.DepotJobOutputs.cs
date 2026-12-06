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

        /// <summary>Reads the detailed view of a depot job, including locations and depots.</summary>
        /// <param name="jobId">The unescaped job ID, including any leading zeros.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete response array, or null when the response is absent or the request failed.</returns>
        public JArray ViewDepotJob(string jobId, out string errorString)
        {
            return ReadDepotJobOutput<JArray>(jobId, DepotJobViewPath, "Depot job view", ReadDepotJobViewAsync,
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

        private T ReadDepotJobOutput<T>(string jobId, string path, string operation,
            Func<HttpResponseMessage, Task<T>> readResponse, out string errorString) where T : class
        {
            if (string.IsNullOrWhiteSpace(jobId) || jobId == "." || jobId == "..")
            {
                errorString = "A depot job ID other than a dot segment is required.";
                return null;
            }

            return CompleteAsyncRequest(() => ReadDepotJobOutputAsync(jobId, path, operation, readResponse),
                out errorString);
        }

        private async Task<Tuple<T, string>> ReadDepotJobOutputAsync<T>(string jobId, string path, string operation,
            Func<HttpResponseMessage, Task<T>> readResponse) where T : class
        {
            try
            {
                var endpoint = DepotJobHost + path + Uri.EscapeDataString(jobId);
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
            catch (JsonException)
            {
                return Tuple.Create<T, string>(null, operation + " response was not a JSON array.");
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

        private static async Task<JArray> ReadDepotJobViewAsync(HttpResponseMessage response)
        {
            var json = response.Content == null ? string.Empty :
                await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            return JsonConvert.DeserializeObject<JArray>(json, new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            });
        }

        private static async Task<DepotJobDownloadResponse> ReadDepotJobDownloadAsync(HttpResponseMessage response)
        {
            var body = response.Content == null ? Array.Empty<byte>() :
                await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);

            var headers = response.Headers.AsEnumerable();
            if (response.Content != null) headers = headers.Concat(response.Content.Headers);
            var snapshot = headers
                .GroupBy(header => header.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key,
                    group => (IReadOnlyList<string>)Array.AsReadOnly(group.SelectMany(header => header.Value).ToArray()),
                    StringComparer.OrdinalIgnoreCase);
            return new DepotJobDownloadResponse(response.StatusCode,
                new ReadOnlyDictionary<string, IReadOnlyList<string>>(snapshot), body);
        }
    }
}
