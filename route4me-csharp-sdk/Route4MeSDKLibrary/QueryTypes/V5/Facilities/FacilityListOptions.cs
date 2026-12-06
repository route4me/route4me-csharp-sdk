using System.Collections.Generic;

namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Search, pagination, filtering and sorting options for the V5 facility list.</summary>
    public sealed class FacilityListOptions
    {
        /// <summary>Text to match against facilities.</summary>
        public string SearchQuery { get; set; }

        /// <summary>Page number to request. Null uses the server default.</summary>
        public int? Page { get; set; }

        /// <summary>Number of results to request per page. Null uses the server default.</summary>
        public int? PerPage { get; set; }

        /// <summary>One status to filter on. Null omits the status filter.</summary>
        public int? Status { get; set; }

        /// <summary>Fields to sort by, with <c>asc</c> or <c>desc</c> for each field.</summary>
        public IReadOnlyDictionary<string, string> OrderBy { get; set; }
    }
}
