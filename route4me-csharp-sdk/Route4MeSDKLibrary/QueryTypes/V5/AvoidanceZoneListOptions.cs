namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional area filters for the V5 avoidance zone list.</summary>
    public sealed class AvoidanceZoneListOptions
    {
        /// <summary>Latitude of the area center.</summary>
        public decimal? PositionLatitude { get; set; }

        /// <summary>Longitude of the area center.</summary>
        public decimal? PositionLongitude { get; set; }

        /// <summary>Area radius. Null leaves the API's default distance unchanged.</summary>
        public decimal? Distance { get; set; }
    }
}
