using System;
using System.Numerics;
using Newtonsoft.Json.Linq;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads an existing analysis report and prints the number of returned sections.</summary>
        public void ReadOaAnalysisReport(string oaApiKey, string reportId)
        {
            var manager = new Route4MeManager(oaApiKey);
            var response = manager.GetOaAnalysisReport(reportId, out var error,
                new OaAnalysisSummaryOptions { ShowSavings = 1 });
            PrintOaAnalysisSections(response, error);
        }

        /// <summary>Reads one monitoring page for the supplied timestamp bounds.</summary>
        public void ReadOaAnalysisMonitoring(string oaApiKey, BigInteger timestampFrom, BigInteger timestampTo)
        {
            var manager = new Route4MeManager(oaApiKey);
            var response = manager.GetOaAnalysisMonitoring(0, 25, timestampFrom, timestampTo, out var error);
            PrintOaAnalysisSections(response, error);
        }

        /// <summary>Reads an analysis summary for a member and optional timestamp bounds.</summary>
        public void ReadOaAnalysisMemberSummary(string oaApiKey, BigInteger memberId, BigInteger? from, BigInteger? trim)
        {
            var manager = new Route4MeManager(oaApiKey);
            var response = manager.GetOaAnalysisMemberSummary(memberId, out var error,
                new OaAnalysisSummaryRangeOptions { FromTimestamp = from, TrimTimestamp = trim });
            PrintOaAnalysisSections(response, error);
        }

        /// <summary>Reads an analysis summary by its original route ID.</summary>
        public void ReadOaAnalysisOriginalRouteSummary(string oaApiKey, string originalRouteId)
        {
            var manager = new Route4MeManager(oaApiKey);
            var response = manager.GetOaAnalysisOriginalRouteSummary(originalRouteId, out var error);
            PrintOaAnalysisSections(response, error);
        }

        /// <summary>Reads an analysis summary by its analyzed route ID.</summary>
        public void ReadOaAnalysisAnalyzedRouteSummary(string oaApiKey, string analyzedRouteId)
        {
            var manager = new Route4MeManager(oaApiKey);
            var response = manager.GetOaAnalysisAnalyzedRouteSummary(analyzedRouteId, out var error);
            PrintOaAnalysisSections(response, error);
        }

        private static void PrintOaAnalysisSections(JObject response, string error)
        {
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine($"Analysis response sections: {response?.Count ?? 0}");
        }
    }
}
