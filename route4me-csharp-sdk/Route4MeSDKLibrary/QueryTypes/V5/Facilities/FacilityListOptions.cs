namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Search and pagination options for the V5 facility list.</summary>
    public sealed class FacilityListOptions
    {
        /// <summary>Text to match against facilities.</summary>
        public string SearchQuery { get; set; }

        /// <summary>Page number to request. Null uses the server default.</summary>
        public int? Page { get; set; }

        /// <summary>Number of results to request per page. Null uses the server default.</summary>
        public int? PerPage { get; set; }
    }
}
