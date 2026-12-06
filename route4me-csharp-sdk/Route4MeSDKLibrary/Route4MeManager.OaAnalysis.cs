using System;
using System.Globalization;
using System.Net.Http;
using System.Numerics;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string OaAnalysisPath = "/api/v1/analysis";
        private static readonly Lazy<HttpClient> OaAnalysisClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(OaHost, allowAutoRedirect: false, useCookies: false));

        private readonly HttpClient _oaAnalysisClient;

        internal Route4MeManager(string apiKey, HttpClient oaAnalysisClient) : this(apiKey)
        {
            _oaAnalysisClient = oaAnalysisClient ?? throw new ArgumentNullException(nameof(oaAnalysisClient));
        }

        /// <summary>Reads an existing Operational Assessment analysis report.</summary>
        /// <param name="reportId">The opaque report ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <param name="options">Optional integer flags selecting sections of the report.</param>
        /// <returns>The complete report object, or null when unavailable.</returns>
        public JObject GetOaAnalysisReport(string reportId, out string errorString,
            OaAnalysisSummaryOptions options = null)
        {
            return ReadOaAnalysisResource("/report/", reportId, CreateOaAnalysisQuery(options), out errorString);
        }

        /// <summary>Reads one page of Operational Assessment analysis monitoring data.</summary>
        /// <param name="start">The starting record index, sent as start.</param>
        /// <param name="length">The requested page length.</param>
        /// <param name="timestampFrom">The lower timestamp bound, sent as ts_from.</param>
        /// <param name="timestampTo">The upper timestamp bound, sent as ts_to.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <returns>The complete monitoring response, including data and totals, or null when unavailable.</returns>
        public JObject GetOaAnalysisMonitoring(BigInteger start, BigInteger length, BigInteger timestampFrom,
            BigInteger timestampTo, out string errorString)
        {
            var query = new GenericParameters();
            AddOaAnalysisInteger(query, "start", start);
            AddOaAnalysisInteger(query, "length", length);
            AddOaAnalysisInteger(query, "ts_from", timestampFrom);
            AddOaAnalysisInteger(query, "ts_to", timestampTo);
            return ReadOaAnalysisJson("/monitoring", query, out errorString);
        }

        /// <summary>Reads the Operational Assessment analysis summary for a member.</summary>
        /// <param name="memberId">The numeric Route4Me member ID.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <param name="options">Optional report section flags and timestamp bounds.</param>
        /// <returns>The complete member summary object, or null when unavailable.</returns>
        public JObject GetOaAnalysisMemberSummary(BigInteger memberId, out string errorString,
            OaAnalysisSummaryRangeOptions options = null)
        {
            var query = CreateOaAnalysisRangeQuery(options);
            AddOaAnalysisInteger(query, "member_id", memberId);
            return ReadOaAnalysisJson("/summary", query, out errorString);
        }

        /// <summary>Reads the Operational Assessment analysis summary for an original route.</summary>
        /// <param name="originalRouteId">The opaque original route ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <param name="options">Optional report section flags and timestamp bounds.</param>
        /// <returns>The complete original-route summary object, or null when unavailable.</returns>
        public JObject GetOaAnalysisOriginalRouteSummary(string originalRouteId, out string errorString,
            OaAnalysisSummaryRangeOptions options = null)
        {
            return ReadOaAnalysisResource("/summary/", originalRouteId, CreateOaAnalysisRangeQuery(options),
                out errorString);
        }

        /// <summary>Reads the Operational Assessment analysis summary for an analyzed route.</summary>
        /// <param name="analyzedRouteId">The opaque analyzed route ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <param name="options">Optional integer flags selecting sections of the summary.</param>
        /// <returns>The complete analyzed-route summary object, or null when unavailable.</returns>
        public JObject GetOaAnalysisAnalyzedRouteSummary(string analyzedRouteId, out string errorString,
            OaAnalysisSummaryOptions options = null)
        {
            return ReadOaAnalysisResource("/route/", analyzedRouteId, CreateOaAnalysisQuery(options), out errorString);
        }

        private static GenericParameters CreateOaAnalysisQuery(OaAnalysisSummaryOptions options)
        {
            var query = new GenericParameters();
            AddOaAnalysisInteger(query, "show_savings", options?.ShowSavings);
            AddOaAnalysisInteger(query, "show_business_summary", options?.ShowBusinessSummary);
            AddOaAnalysisInteger(query, "show_location_analysis_summary", options?.ShowLocationAnalysisSummary);
            AddOaAnalysisInteger(query, "show_location_analysis", options?.ShowLocationAnalysis);
            AddOaAnalysisInteger(query, "show_detailed_routes_analysis", options?.ShowDetailedRoutesAnalysis);
            return query;
        }

        private static GenericParameters CreateOaAnalysisRangeQuery(OaAnalysisSummaryRangeOptions options)
        {
            var query = CreateOaAnalysisQuery(options);
            AddOaAnalysisInteger(query, "from_ts", options?.FromTimestamp);
            AddOaAnalysisInteger(query, "trim_ts", options?.TrimTimestamp);
            return query;
        }

        private static void AddOaAnalysisInteger(GenericParameters query, string field, BigInteger? value)
        {
            if (value.HasValue)
                query.ParametersCollection.Add(field, value.Value.ToString(CultureInfo.InvariantCulture));
        }

        private JObject ReadOaAnalysisResource(string path, string id, GenericParameters query, out string errorString)
        {
            if (string.IsNullOrEmpty(id) || id == "." || id == "..")
            {
                errorString = "An OA analysis ID other than a dot segment is required.";
                return null;
            }

            return ReadOaAnalysisJson(path + Uri.EscapeDataString(id), query, out errorString);
        }

        private JObject ReadOaAnalysisJson(string path, GenericParameters query, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "An Operational Assessment API key is required.";
                return null;
            }

            query.ParametersCollection.Add("api_key", _mApiKey);
            return CompleteAsyncRequest(() => ReadOaAnalysisJsonAsync(path, query), out errorString);
        }

        private async Task<Tuple<JObject, string>> ReadOaAnalysisJsonAsync(string path, GenericParameters query)
        {
            try
            {
                var endpoint = OaHost + OaAnalysisPath + path + query.Serialize();
                var client = _oaAnalysisClient ?? OaAnalysisClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Get, endpoint))
                {
                    request.Headers.Accept.ParseAdd("application/json");
                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                            return Tuple.Create((JObject)null, "OA analysis request failed (HTTP " + status + ").");
                        }

                        var json = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var result = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(result, string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create((JObject)null, "OA analysis response was not a JSON object.");
            }
            catch (Exception)
            {
                return Tuple.Create((JObject)null, "OA analysis request failed.");
            }
        }
    }
}
