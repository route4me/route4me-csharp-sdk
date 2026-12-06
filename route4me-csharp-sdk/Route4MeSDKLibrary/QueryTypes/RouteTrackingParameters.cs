namespace Route4MeSDK.QueryTypes
{
    /// <summary>Position and device fields sent by the legacy route tracking POST.</summary>
    public sealed class RouteTrackingParameters
    {
        /// <summary>The ID of the member reporting the position.</summary>
        public long? MemberId { get; set; }

        /// <summary>The ID of the route being tracked.</summary>
        public string RouteId { get; set; }

        /// <summary>The direction of travel in degrees.</summary>
        public int? Course { get; set; }

        /// <summary>The reported speed.</summary>
        public double? Speed { get; set; }

        /// <summary>The reported latitude.</summary>
        public double? Latitude { get; set; }

        /// <summary>The reported longitude.</summary>
        public double? Longitude { get; set; }

        /// <summary>The device type.</summary>
        public string DeviceType { get; set; }

        /// <summary>The device identifier.</summary>
        public string DeviceGuid { get; set; }
    }
}
