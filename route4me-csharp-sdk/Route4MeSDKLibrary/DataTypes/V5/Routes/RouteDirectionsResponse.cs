using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>A V5 route directions page with complete JSON rows.</summary>
    [DataContract]
    public sealed class RouteDirectionsResponse
    {
        /// <summary>Direction rows in server order, retaining all server-provided row fields.</summary>
        [DataMember(Name = "data", EmitDefaultValue = false)]
        public JObject[] Data { get; set; }

        /// <summary>The nullable pagination cursor returned by the API.</summary>
        [DataMember(Name = "cursor", EmitDefaultValue = false)]
        public long? Cursor { get; set; }
    }
}
