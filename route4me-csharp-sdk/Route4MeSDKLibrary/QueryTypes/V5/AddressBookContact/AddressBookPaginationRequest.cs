using Newtonsoft.Json.Linq;

namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional JSON body settings for POST address book pagination.</summary>
    public sealed class AddressBookPaginationRequest
    {
        /// <summary>Top-level search phrase, separate from any query inside Filter.</summary>
        public string Query { get; set; }

        /// <summary>Requested result fields. Null omits the property; an empty array is sent as an empty array.</summary>
        public string[] Fields { get; set; }

        /// <summary>
        ///     Filter values sent without alteration. Supported fields include query, selected_areas,
        ///     bounding_box, center, distance, display, assigned_member_id and is_assigned.
        /// </summary>
        public JObject Filter { get; set; }

        /// <summary>Ordered sort entries, such as ["address_1", "desc"] and ["address_alias", "asc"].</summary>
        public string[][] OrderBy { get; set; }

        /// <summary>Requested page, using the API's number type. Null leaves the server default unchanged.</summary>
        public decimal? Page { get; set; }

        /// <summary>Requested page size, using the API's number type. Null leaves the server default unchanged.</summary>
        public decimal? PerPage { get; set; }
    }
}
