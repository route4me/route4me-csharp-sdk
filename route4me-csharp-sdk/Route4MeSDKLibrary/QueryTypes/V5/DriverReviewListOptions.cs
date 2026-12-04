namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional pagination and date-window controls for the raw driver-review listing.</summary>
    public sealed class DriverReviewListOptions
    {
        /// <summary>The page number. Null leaves the API default unchanged.</summary>
        public long? Page { get; set; }

        /// <summary>The number of reviews per page. Null leaves the API default unchanged.</summary>
        public long? PerPage { get; set; }

        /// <summary>The start date, normally YYYY-MM-DD. Null omits the query field.</summary>
        public string Start { get; set; }

        /// <summary>The end date, normally YYYY-MM-DD. Null omits the query field.</summary>
        public string End { get; set; }
    }
}
