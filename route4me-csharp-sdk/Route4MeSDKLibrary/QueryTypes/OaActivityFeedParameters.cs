namespace Route4MeSDK.QueryTypes
{
    /// <summary>Optional filters and pagination for the Route4Me OA activity feed.</summary>
    public sealed class OaActivityFeedParameters
    {
        /// <summary>The beginning of the requested period, in Unix seconds.</summary>
        public long? FromTimestamp { get; set; }

        /// <summary>The end of the requested period, in Unix seconds.</summary>
        public long? TrimTimestamp { get; set; }

        /// <summary>The number of records to skip.</summary>
        public long? Offset { get; set; }

        /// <summary>The maximum number of records to return.</summary>
        public long? Limit { get; set; }

        /// <summary>The event type, such as <c>route.created</c>.</summary>
        public string ActivityType { get; set; }

        /// <summary>Whether to show hidden events. Null uses the API default.</summary>
        public bool? Hidden { get; set; }
    }
}
