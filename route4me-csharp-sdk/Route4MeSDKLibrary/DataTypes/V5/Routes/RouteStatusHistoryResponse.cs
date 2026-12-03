using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The status history envelope returned for a route.</summary>
    [DataContract]
    public sealed class RouteStatusHistoryResponse
    {
        [DataMember(Name = "data", EmitDefaultValue = false)]
        public RouteStatusHistoryItem[] Data { get; set; }
    }

    /// <summary>A route status transition and its optional rollback time.</summary>
    [DataContract]
    public sealed class RouteStatusHistoryItem
    {
        [DataMember(Name = "route_status_history_id", EmitDefaultValue = false)]
        public string RouteStatusHistoryId { get; set; }

        [DataMember(Name = "route_id", EmitDefaultValue = false)]
        public string RouteId { get; set; }

        [DataMember(Name = "member_id", EmitDefaultValue = false)]
        public long? MemberId { get; set; }

        /// <summary>The API status, including any additional statuses introduced by the server.</summary>
        [DataMember(Name = "status", EmitDefaultValue = false)]
        public string Status { get; set; }

        [DataMember(Name = "lat", EmitDefaultValue = false)]
        public double? Latitude { get; set; }

        [DataMember(Name = "lng", EmitDefaultValue = false)]
        public double? Longitude { get; set; }

        /// <summary>The status transition time in Unix epoch seconds.</summary>
        [DataMember(Name = "timestamp", EmitDefaultValue = false)]
        public long? Timestamp { get; set; }

        /// <summary>The rollback time in Unix epoch seconds, when supplied by the API.</summary>
        [DataMember(Name = "rollback_timestamp", EmitDefaultValue = false)]
        public long? RollbackTimestamp { get; set; }
    }
}
