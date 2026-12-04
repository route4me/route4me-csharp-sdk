namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>The status and event details to send for a V5 route update.</summary>
    public sealed class RouteStatusUpdateRequest
    {
        /// <summary>The requested status, such as started, paused, or completed.</summary>
        public string Status { get; set; }

        /// <summary>The event latitude in degrees.</summary>
        public double Latitude { get; set; }

        /// <summary>The event longitude in degrees.</summary>
        public double Longitude { get; set; }

        /// <summary>The event time in Unix seconds. Null is sent as JSON null.</summary>
        public long? EventTimestamp { get; set; }
    }
}
