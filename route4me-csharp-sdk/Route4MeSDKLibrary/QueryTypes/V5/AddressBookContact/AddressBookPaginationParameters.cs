namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional query settings for the paginated address book endpoint.</summary>
    public sealed class AddressBookPaginationParameters
    {
        /// <summary>Requested page. When omitted, the API defaults to page 1.</summary>
        public int? Page { get; set; }

        /// <summary>Contacts per page. When omitted, the API defaults to 30.</summary>
        public int? PerPage { get; set; }

        /// <summary>Fields to include in each result. Null or empty leaves field selection to the API.</summary>
        public string[] Fields { get; set; }

        /// <summary>Contacts to show: all, routed or unrouted. When omitted, the API defaults to all.</summary>
        public string Display { get; set; }

        /// <summary>Optional routed/unrouted filters, sent as separate query values.</summary>
        public string[] DisplayList { get; set; }

        /// <summary>Search phrase for the address book contacts.</summary>
        public string Query { get; set; }
    }
}
