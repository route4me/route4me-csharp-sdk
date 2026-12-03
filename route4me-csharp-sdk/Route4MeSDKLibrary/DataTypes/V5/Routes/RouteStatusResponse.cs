using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The current status and transition times of a route.</summary>
    [DataContract]
    public sealed class RouteStatusResponse
    {
        [DataMember(Name = "route_id", EmitDefaultValue = false)]
        public string RouteId { get; set; }

        [DataMember(Name = "optimization_problem_id", EmitDefaultValue = false)]
        public string OptimizationProblemId { get; set; }

        /// <summary>The API status, including planned, started, paused, or completed.</summary>
        [DataMember(Name = "status", EmitDefaultValue = false)]
        public string Status { get; set; }

        /// <summary>Latitude in degrees, when supplied by the API.</summary>
        [DataMember(Name = "lat", EmitDefaultValue = false)]
        public double? Latitude { get; set; }

        /// <summary>Longitude in degrees, when supplied by the API.</summary>
        [DataMember(Name = "lng", EmitDefaultValue = false)]
        public double? Longitude { get; set; }

        /// <summary>Planned time as Unix epoch seconds, when supplied by the API.</summary>
        [DataMember(Name = "planned_at", EmitDefaultValue = false)]
        public long? PlannedAt { get; set; }

        /// <summary>Start time as Unix epoch seconds, when supplied by the API.</summary>
        [DataMember(Name = "started_at", EmitDefaultValue = false)]
        public long? StartedAt { get; set; }

        /// <summary>Pause time as Unix epoch seconds, when supplied by the API.</summary>
        [DataMember(Name = "paused_at", EmitDefaultValue = false)]
        public long? PausedAt { get; set; }

        /// <summary>Completion time as Unix epoch seconds, when supplied by the API.</summary>
        [DataMember(Name = "completed_at", EmitDefaultValue = false)]
        public long? CompletedAt { get; set; }
    }
}
