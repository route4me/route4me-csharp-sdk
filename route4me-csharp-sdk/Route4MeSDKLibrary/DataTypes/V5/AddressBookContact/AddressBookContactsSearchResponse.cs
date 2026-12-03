using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The all-address search envelope, retaining complete contact JSON without page metadata.</summary>
    [DataContract]
    public sealed class AddressBookContactsSearchResponse
    {
        /// <summary>Contact rows, including mixed schedule blacklist entries, custom fields and additional fields.</summary>
        [DataMember(Name = "results", EmitDefaultValue = false)]
        public JObject[] Results { get; set; }

        /// <summary>Total number of matching contacts.</summary>
        [DataMember(Name = "total", EmitDefaultValue = false)]
        public long? Total { get; set; }

        /// <summary>Field names returned by the API.</summary>
        [DataMember(Name = "fields", EmitDefaultValue = false)]
        public string[] Fields { get; set; }
    }
}
