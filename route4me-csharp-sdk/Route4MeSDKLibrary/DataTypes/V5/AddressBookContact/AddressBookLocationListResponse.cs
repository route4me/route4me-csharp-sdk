using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The location list and matching item count returned by the V5 API.</summary>
    [DataContract]
    public sealed class AddressBookLocationListResponse
    {
        /// <summary>Location rows with selected fields, nullable values and additional server fields.</summary>
        [DataMember(Name = "items", EmitDefaultValue = false)]
        public JObject[] Items { get; set; }

        /// <summary>Total number of matching items across pages.</summary>
        [DataMember(Name = "total_items_count", EmitDefaultValue = false)]
        public long? TotalItemsCount { get; set; }
    }
}
