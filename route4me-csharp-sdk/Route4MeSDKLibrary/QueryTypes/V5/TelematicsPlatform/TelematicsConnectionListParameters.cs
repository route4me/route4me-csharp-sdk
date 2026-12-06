namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional filters and pagination for the production V5 telematics connection list.</summary>
    public sealed class TelematicsConnectionListParameters
    {
        /// <summary>Optional connection token. Null omits the filter; an empty string is sent explicitly.</summary>
        /// <remarks>Supply this value from a secure source and do not log it.</remarks>
        public string ConnectionToken { get; set; }

        /// <summary>Page number, at least 1. Null leaves the service default in effect.</summary>
        public long? Page { get; set; }

        /// <summary>Connections per page, from 1 through 100. Null leaves the service default in effect.</summary>
        public int? PerPage { get; set; }
    }
}
