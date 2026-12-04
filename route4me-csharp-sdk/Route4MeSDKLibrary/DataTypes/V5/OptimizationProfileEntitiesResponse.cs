using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>An optimization profile entity collection.</summary>
    [DataContract]
    public sealed class OptimizationProfileEntitiesResponse
    {
        /// <summary>Complete entity rows, including IDs, GUIDs and each part's config and data objects.</summary>
        [DataMember(Name = "items", EmitDefaultValue = false)]
        public JObject[] Items { get; set; }
    }
}
