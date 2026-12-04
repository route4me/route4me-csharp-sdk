using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The default optimization profile list response.</summary>
    [DataContract]
    public sealed class OptimizationProfileListResponse
    {
        /// <summary>Profile rows, including nested settings, nullable values and additional server fields.</summary>
        [DataMember(Name = "items", EmitDefaultValue = false)]
        public JObject[] Items { get; set; }
    }
}
