namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional JSON page controls for the V5 customer list endpoint.</summary>
    public sealed class CustomerListParameters
    {
        /// <summary>Page number, starting at 1. Null leaves the page selection to the service.</summary>
        public long? Page { get; set; }

        /// <summary>Customers per page, from 1 through 500. Null leaves the page size to the service.</summary>
        public int? PerPage { get; set; }
    }
}
