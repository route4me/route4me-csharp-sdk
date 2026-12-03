using Newtonsoft.Json.Linq;

namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional body for the V5 address book location list.</summary>
    public sealed class AddressBookLocationListRequest
    {
        /// <summary>Location filters, including nested criteria.</summary>
        public JObject Filters { get; set; }

        /// <summary>Ordered field and direction pairs.</summary>
        public string[][] OrderBy { get; set; }

        /// <summary>One-based page number.</summary>
        public int? Page { get; set; }

        /// <summary>Number of items to return per page, from 1 to 500.</summary>
        public int? PerPage { get; set; }

        /// <summary>Grouping field. The API currently supports customer grouping.</summary>
        public string GroupBy { get; set; }

        /// <summary>Location fields to include in the response.</summary>
        public string[] SelectedFields { get; set; }
    }
}
