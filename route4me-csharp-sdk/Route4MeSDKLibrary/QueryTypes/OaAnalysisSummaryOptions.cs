using System.Numerics;

namespace Route4MeSDK.QueryTypes
{
    /// <summary>Optional integer query flags for an Operational Assessment analysis report or summary.</summary>
    public class OaAnalysisSummaryOptions
    {
        /// <summary>The show_savings value, or null to omit it.</summary>
        public BigInteger? ShowSavings { get; set; }

        /// <summary>The show_business_summary value, or null to omit it.</summary>
        public BigInteger? ShowBusinessSummary { get; set; }

        /// <summary>The show_location_analysis_summary value, or null to omit it.</summary>
        public BigInteger? ShowLocationAnalysisSummary { get; set; }

        /// <summary>The show_location_analysis value, or null to omit it.</summary>
        public BigInteger? ShowLocationAnalysis { get; set; }

        /// <summary>The show_detailed_routes_analysis value, or null to omit it.</summary>
        public BigInteger? ShowDetailedRoutesAnalysis { get; set; }
    }

    /// <summary>Optional section flags and timestamp bounds for member and original-route analysis summaries.</summary>
    public sealed class OaAnalysisSummaryRangeOptions : OaAnalysisSummaryOptions
    {
        /// <summary>The from_ts value, or null to omit it.</summary>
        public BigInteger? FromTimestamp { get; set; }

        /// <summary>The trim_ts value, or null to omit it.</summary>
        public BigInteger? TrimTimestamp { get; set; }
    }
}
