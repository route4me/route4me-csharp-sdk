namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional body controls for reading the V5 archive of orders.</summary>
    public sealed class ArchivedOrdersOptions
    {
        /// <summary>The next_page_cursor from a previous response. Null omits the cursor; an empty string is retained.</summary>
        public string Cursor { get; set; }

        /// <summary>The requested number of orders. Null omits the value; supplied values are validated by the API.</summary>
        public long? PerPage { get; set; }

        /// <summary>Day-added dates in YYYY-MM-DD format, sent as filters.day_added. Null omits the filter.</summary>
        public string[] DayAdded { get; set; }
    }
}
