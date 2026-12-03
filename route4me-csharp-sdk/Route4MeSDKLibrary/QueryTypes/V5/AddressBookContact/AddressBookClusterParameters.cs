using Newtonsoft.Json.Linq;

namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional query filters for the GET address book clustering operation.</summary>
    public sealed class AddressBookClusterParameters
    {
        /// <summary>Contacts to show: all, routed or unrouted. Omitted uses the API default, all.</summary>
        public string Display { get; set; }

        /// <summary>Routed/unrouted filters, sent as separate display_list query values.</summary>
        public string[] DisplayList { get; set; }

        /// <summary>Search phrase. Omitted leaves the server's search behavior unchanged.</summary>
        public string Query { get; set; }
    }

    /// <summary>Optional JSON body settings for the POST address book clustering operation.</summary>
    public sealed class AddressBookClusterRequest
    {
        /// <summary>The top-level search phrase.</summary>
        public string Query { get; set; }

        /// <summary>Clustering precision, from 1 to 12. Omitted uses the API default, 5.</summary>
        public double? Precision { get; set; }

        /// <summary>
        ///     The filter object sent without changing its JSON values. Supported fields include query,
        ///     selected_areas, bounding_box, center, distance, display, display_list, assigned_member_id,
        ///     is_assigned, is_external, external_connection_ids, external_vendor_ids and customer_ids.
        /// </summary>
        public JObject Filter { get; set; }
    }
}
