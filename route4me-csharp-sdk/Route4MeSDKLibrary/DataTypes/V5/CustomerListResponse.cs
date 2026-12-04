using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The customer list response for one server page.</summary>
    [DataContract]
    public sealed class CustomerListResponse
    {
        /// <summary>Complete customer records, including nested and additional server fields.</summary>
        [DataMember(Name = "items", EmitDefaultValue = false)]
        public JObject[] Items { get; set; }
    }
}
