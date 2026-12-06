using System;
using System.Numerics;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Downloads a member's analysis report and displays its size in bytes.</summary>
        public void DownloadOaAnalysisReport(string oaApiKey, BigInteger memberId, BigInteger fromTimestamp,
            BigInteger trimTimestamp, string format)
        {
            var manager = new Route4MeManager(oaApiKey);
            var report = manager.DownloadOaAnalysisReport(memberId, fromTimestamp, trimTimestamp, format, out var error);
            PrintOaAnalysisDownloadSize(report, error);
        }

        /// <summary>Downloads an analyzed route's comparison report and displays its size in bytes.</summary>
        public void DownloadOaAnalysisRoutesComparisonReport(string oaApiKey, string analyzedRouteId, string format)
        {
            var manager = new Route4MeManager(oaApiKey);
            var report = manager.DownloadOaAnalysisRoutesComparisonReport(analyzedRouteId, format, out var error);
            PrintOaAnalysisDownloadSize(report, error);
        }

        private static void PrintOaAnalysisDownloadSize(byte[] report, string error)
        {
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine($"Downloaded {report?.Length ?? 0} bytes.");
        }
    }
}
