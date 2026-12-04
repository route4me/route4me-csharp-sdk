namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional fields for retrieving one page of proof-of-delivery workflows.</summary>
    public sealed class PodWorkflowListOptions
    {
        /// <summary>Number of workflows per page. Null leaves the page size to the server.</summary>
        public int? PerPage { get; set; }

        /// <summary>Opaque cursor for the requested page; no subsequent pages are fetched automatically.</summary>
        public string Cursor { get; set; }

        /// <summary>Text used to search workflows. Null omits the query field.</summary>
        public string SearchQuery { get; set; }

        /// <summary>
        /// Field/direction pairs in precedence order, for example
        /// new[] { new[] { "title", "asc" }, new[] { "last_updated_timestamp", "desc" } }.
        /// Each pair must contain two non-null strings. Null or an empty array omits sorting.
        /// </summary>
        public string[][] OrderBy { get; set; }
    }
}
