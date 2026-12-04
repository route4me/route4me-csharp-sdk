using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The route statuses returned after setting routes to planned.</summary>
    [DataContract]
    public sealed class PlannedRouteStatusResponse
    {
        [DataMember(Name = "data", EmitDefaultValue = false)]
        public RouteStatusResponse[] Data { get; set; }
    }
}
