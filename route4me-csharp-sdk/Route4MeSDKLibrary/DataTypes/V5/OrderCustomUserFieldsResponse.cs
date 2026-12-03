using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>Field definitions returned by the V5 order custom user fields API.</summary>
    [DataContract]
    public sealed class OrderCustomUserFieldsResponse
    {
        /// <summary>Field definitions with their names, labels, types, and type information.</summary>
        [DataMember(Name = "data", EmitDefaultValue = false)]
        public JObject[] Data { get; set; }
    }
}
