namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional identifiers for the V5 order history request.</summary>
    public sealed class OrderHistoryOptions
    {
        /// <summary>The numeric order ID. Null omits the order_id query parameter.</summary>
        public long? OrderId { get; set; }

        /// <summary>The 32-character hexadecimal order UUID. Null omits the order_uuid query parameter.</summary>
        public string OrderUuid { get; set; }

        /// <summary>The order tracking number. Null omits the tracking_number query parameter.</summary>
        public string TrackingNumber { get; set; }
    }
}
