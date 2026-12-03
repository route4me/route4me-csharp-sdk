using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The response envelope from the paginated address book endpoint.</summary>
    [DataContract]
    public sealed class AddressBookContactsPage
    {
        /// <summary>
        ///     Contact JSON objects, including requested, newly added and unknown fields.
        ///     JSON rows retain mixed schedule blacklist date strings/ranges without changing the existing contact model.
        /// </summary>
        [DataMember(Name = "results", EmitDefaultValue = false)]
        public JObject[] Results { get; set; }

        /// <summary>Total number of matching contacts.</summary>
        [DataMember(Name = "total", EmitDefaultValue = false)]
        public int? Total { get; set; }

        /// <summary>Current page reported by the API.</summary>
        [DataMember(Name = "current_page", EmitDefaultValue = false)]
        public int? CurrentPage { get; set; }

        /// <summary>Last available page reported by the API.</summary>
        [DataMember(Name = "last_page", EmitDefaultValue = false)]
        public int? LastPage { get; set; }

        /// <summary>Page size reported by the API.</summary>
        [DataMember(Name = "per_page", EmitDefaultValue = false)]
        public int? PerPage { get; set; }

        /// <summary>Field names returned by the API.</summary>
        [DataMember(Name = "fields", EmitDefaultValue = false)]
        public string[] Fields { get; set; }
    }
}
