namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional pagination and search settings for listing vehicle capacity profiles.</summary>
    public sealed class VehicleCapacityProfileListOptions
    {
        /// <summary>Page number. Null uses the server default.</summary>
        public int? Page { get; set; }

        /// <summary>Number of profiles per page. Null uses the server default.</summary>
        public int? PerPage { get; set; }

        /// <summary>Whether the server should merge pages. Null uses the server default.</summary>
        public bool? MergePages { get; set; }

        /// <summary>Search text sent in the filters JSON object. Null omits the filters query parameter.</summary>
        public string SearchQuery { get; set; }
    }
}
