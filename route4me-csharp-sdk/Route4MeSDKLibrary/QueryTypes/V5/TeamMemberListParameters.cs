namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional scalar filters for the V5 team user list.</summary>
    public sealed class TeamMemberListParameters
    {
        /// <summary>Search phrase. Null omits the query parameter; an empty string is sent.</summary>
        public string Query { get; set; }

        /// <summary>Driver-only filter. Null omits the parameter; both true and false are sent explicitly.</summary>
        public bool? DriversOnly { get; set; }

        /// <summary>Optimization problem ID. Null omits the parameter; an empty string is sent.</summary>
        public string OptimizationProblemId { get; set; }
    }
}
