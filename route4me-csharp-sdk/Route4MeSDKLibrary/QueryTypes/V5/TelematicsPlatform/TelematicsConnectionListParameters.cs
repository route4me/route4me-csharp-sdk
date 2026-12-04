namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional pagination settings for the production V5 telematics connection list.</summary>
    public sealed class TelematicsConnectionListParameters
    {
        /// <summary>Page number, at least 1. Null leaves the service default in effect.</summary>
        public long? Page { get; set; }

        /// <summary>Connections per page, from 1 through 100. Null leaves the service default in effect.</summary>
        public int? PerPage { get; set; }
    }
}
