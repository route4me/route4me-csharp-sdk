namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional filters and inclusion flags for the V5 territory list.</summary>
    public sealed class TerritoryListParameters
    {
        /// <summary>Latitude of a point in the territories to list.</summary>
        public double? Latitude { get; set; }

        /// <summary>Longitude of a point in the territories to list.</summary>
        public double? Longitude { get; set; }

        /// <summary>The date used to filter address and order details.</summary>
        public string Date { get; set; }

        /// <summary>The scheduled start used to filter orders within the listed territories.</summary>
        public string ScheduledStart { get; set; }

        /// <summary>The scheduled end used to filter orders within the listed territories.</summary>
        public string ScheduledEnd { get; set; }

        /// <summary>Whether to include address IDs.</summary>
        public bool? IncludeAddresses { get; set; }

        /// <summary>Whether to include order IDs.</summary>
        public bool? IncludeOrders { get; set; }

        /// <summary>Whether to include address counts.</summary>
        public bool? IncludeAddressCount { get; set; }

        /// <summary>Whether to include order counts.</summary>
        public bool? IncludeOrderCount { get; set; }
    }
}
