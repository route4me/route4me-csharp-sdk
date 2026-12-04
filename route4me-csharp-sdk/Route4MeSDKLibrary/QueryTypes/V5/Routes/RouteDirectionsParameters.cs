namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional pagination settings for a V5 route directions request.</summary>
    public sealed class RouteDirectionsParameters
    {
        /// <summary>Pagination cursor (offset), at least 0. Null uses the service default.</summary>
        public long? Cursor { get; set; }

        /// <summary>Maximum number of records, from 1 through 300. Null uses the service default.</summary>
        public int? Limit { get; set; }
    }
}
