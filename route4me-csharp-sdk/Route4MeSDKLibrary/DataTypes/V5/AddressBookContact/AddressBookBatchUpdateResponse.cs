using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The batch update response, containing the complete updated contact JSON rows.</summary>
    [DataContract]
    public sealed class AddressBookBatchUpdateResponse
    {
        /// <summary>Updated contacts, including schedules, facilities and additional response fields.</summary>
        [DataMember(Name = "results", EmitDefaultValue = false)]
        public JObject[] Results { get; set; }
    }
}
