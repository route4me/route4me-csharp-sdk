namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional filters and pagination for the V5 activity feed.</summary>
    public sealed class ActivityFeedParameters
    {
        /// <summary>Search phrase matched against activity messages.</summary>
        public string Query { get; set; }

        /// <summary>Route associated with the activities.</summary>
        public string RouteId { get; set; }

        /// <summary>Activity type to include.</summary>
        public string ActivityType { get; set; }

        /// <summary>Member associated with the activities.</summary>
        public decimal? MemberId { get; set; }

        /// <summary>Include team activities when true. Null leaves this filter to the API.</summary>
        public bool? Team { get; set; }

        /// <summary>Start of the activity date range, in the API's numeric representation.</summary>
        public decimal? Start { get; set; }

        /// <summary>End of the activity date range, in the API's numeric representation.</summary>
        public decimal? End { get; set; }

        /// <summary>Maximum number of results. When omitted, the API defaults to 30.</summary>
        public decimal? Limit { get; set; }

        /// <summary>Offset into the matching activities. When omitted, the API defaults to zero.</summary>
        public decimal? Offset { get; set; }
    }
}
