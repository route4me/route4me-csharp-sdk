using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The results and total count from the V5 activity feed.</summary>
    [DataContract]
    public sealed class ActivityFeedPage
    {
        /// <summary>Activity JSON objects, preserving numeric IDs, nullable values and nested member details.</summary>
        [DataMember(Name = "results", EmitDefaultValue = false)]
        public JObject[] Results { get; set; }

        /// <summary>Total number of matching activities, independent of the current result count.</summary>
        [DataMember(Name = "total", EmitDefaultValue = false)]
        public long? Total { get; set; }
    }
}
