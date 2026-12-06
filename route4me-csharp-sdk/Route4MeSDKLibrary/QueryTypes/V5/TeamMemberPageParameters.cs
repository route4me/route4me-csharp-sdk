namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional filters and page settings for the paginated V5 team user list.</summary>
    public sealed class TeamMemberPageParameters
    {
        /// <summary>Search phrase. Null omits the query parameter.</summary>
        public string Query { get; set; }

        /// <summary>Driver-only filter. Null omits the parameter, and false is sent explicitly.</summary>
        public bool? DriversOnly { get; set; }

        /// <summary>Optimization problem ID. Null omits the filter.</summary>
        public string OptimizationProblemId { get; set; }

        /// <summary>The requested page number. Null uses the API default.</summary>
        public long? Page { get; set; }

        /// <summary>The requested number of users per page. Null uses the API default.</summary>
        public long? PerPage { get; set; }
    }
}
