using Newtonsoft.Json.Linq;

namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Group rules and optional settings for filtering address book contacts.</summary>
    public sealed class AddressBookGroupFilterRequest
    {
        /// <summary>Required group rules object, including nested rule groups and additional rule values.</summary>
        public JObject Rules { get; set; }

        /// <summary>Query filter: all, routed or unrouted. Null retains the server default, all.</summary>
        public string Display { get; set; }

        /// <summary>Optional bounding box object with numeric top, left, bottom and right properties.</summary>
        public JObject BoundingBox { get; set; }

        /// <summary>Requested contact fields. Null omits the property; an empty array remains empty.</summary>
        public string[] Fields { get; set; }

        /// <summary>Ordered sort entries, for example [["address_1", "desc"], ["address_alias", "asc"]].</summary>
        public JArray OrderBy { get; set; }

        /// <summary>Record limit using the API's number type. Null retains the server default of 10000 (also its maximum).</summary>
        public decimal? Limit { get; set; }

        /// <summary>Record offset using the API's number type. Null retains the server default of zero.</summary>
        public decimal? Offset { get; set; }
    }
}
