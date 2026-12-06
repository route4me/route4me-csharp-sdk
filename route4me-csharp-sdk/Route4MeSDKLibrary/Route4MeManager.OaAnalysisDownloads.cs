using System;
using System.Globalization;
using System.Net.Http;
using System.Numerics;
using System.Threading.Tasks;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string OaSpreadsheetAccept =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        /// <summary>Downloads an existing Operational Assessment analysis report.</summary>
        /// <param name="memberId">The numeric Route4Me member ID.</param>
        /// <param name="fromTimestamp">The start timestamp, sent as from_ts.</param>
        /// <param name="trimTimestamp">The end timestamp, sent as trim_ts.</param>
        /// <param name="format">The export format sent unchanged. An empty string is sent explicitly.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <returns>The original report bytes, or null on failure.</returns>
        public byte[] DownloadOaAnalysisReport(BigInteger memberId, BigInteger fromTimestamp, BigInteger trimTimestamp,
            string format, out string errorString)
        {
            if (format == null)
            {
                errorString = "An OA analysis report format is required.";
                return null;
            }

            var query = new GenericParameters();
            AddOaAnalysisInteger(query, "member_id", memberId);
            AddOaAnalysisInteger(query, "from_ts", fromTimestamp);
            AddOaAnalysisInteger(query, "trim_ts", trimTimestamp);
            query.ParametersCollection.Add("format", format);
            return DownloadOaAnalysisBytes(() => "/download/report", query, out errorString);
        }

        /// <summary>Downloads an Operational Assessment comparison report for an analyzed route.</summary>
        /// <param name="analyzedRouteId">The opaque analyzed route ID sent in both the path and query.</param>
        /// <param name="format">The export format sent unchanged. An empty string is sent explicitly.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <returns>The original comparison report bytes, or null on failure.</returns>
        public byte[] DownloadOaAnalysisRoutesComparisonReport(string analyzedRouteId, string format,
            out string errorString)
        {
            if (string.IsNullOrEmpty(analyzedRouteId) || analyzedRouteId == "." || analyzedRouteId == "..")
            {
                errorString = "An analyzed route ID other than a dot segment is required.";
                return null;
            }

            if (format == null)
            {
                errorString = "An OA analysis report format is required.";
                return null;
            }

            var query = new GenericParameters();
            query.ParametersCollection.Add("analyzed_route_id", analyzedRouteId);
            query.ParametersCollection.Add("format", format);
            return DownloadOaAnalysisBytes(
                () => "/routes_comparison/" + Uri.EscapeDataString(analyzedRouteId) + "/download/report",
                query, out errorString);
        }

        private byte[] DownloadOaAnalysisBytes(Func<string> path, GenericParameters query, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "An Operational Assessment API key is required.";
                return null;
            }

            query.ParametersCollection.Add("api_key", _mApiKey);
            return CompleteAsyncRequest(() => DownloadOaAnalysisBytesAsync(path, query), out errorString);
        }

        private async Task<Tuple<byte[], string>> DownloadOaAnalysisBytesAsync(Func<string> path, GenericParameters query)
        {
            try
            {
                var endpoint = OaHost + OaAnalysisPath + path() + query.Serialize();
                var client = _oaAnalysisClient ?? OaAnalysisClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Get, endpoint))
                {
                    request.Headers.Accept.ParseAdd(OaSpreadsheetAccept);
                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                            return Tuple.Create((byte[])null, "OA analysis download failed (HTTP " + status + ").");
                        }

                        var bytes = response.Content == null ? Array.Empty<byte>() :
                            await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        return Tuple.Create(bytes, string.Empty);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create((byte[])null, "OA analysis download was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create((byte[])null, "OA analysis download failed.");
            }
        }
    }
}
