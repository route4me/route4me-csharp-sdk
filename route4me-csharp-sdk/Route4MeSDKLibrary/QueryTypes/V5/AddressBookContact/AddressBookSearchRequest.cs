using Newtonsoft.Json.Linq;

namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional JSON body settings for the all-address search endpoint.</summary>
    public sealed class AddressBookSearchRequest
    {
        /// <summary>Top-level search phrase, separate from any query inside Filter.</summary>
        public string Query { get; set; }

        /// <summary>Requested result fields. Null omits the property; an empty array remains empty.</summary>
        public string[] Fields { get; set; }

        /// <summary>
        ///     Complete filter object, including geographic areas, display options, assignment and external-source filters.
        ///     Nested null, false, empty and additional values are sent without alteration.
        /// </summary>
        public JObject Filter { get; set; }

        /// <summary>Ordered sort entries, such as ["address_1", "desc"] and ["address_alias", "asc"].</summary>
        public string[][] OrderBy { get; set; }

        /// <summary>Record limit using the API's number type. Null retains the server default of 10000 (also its maximum).</summary>
        public decimal? Limit { get; set; }

        /// <summary>Record offset using the API's number type. Null leaves the server default unchanged.</summary>
        public decimal? Offset { get; set; }
    }
}
