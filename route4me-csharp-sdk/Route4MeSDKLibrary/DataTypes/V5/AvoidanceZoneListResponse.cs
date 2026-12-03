using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The V5 avoidance zone list response.</summary>
    [DataContract]
    public sealed class AvoidanceZoneListResponse
    {
        /// <summary>The returned avoidance zones.</summary>
        [DataMember(Name = "results", EmitDefaultValue = false)]
        public AvoidanceZoneListItem[] Results { get; set; }
    }

    /// <summary>An avoidance zone returned by the V5 list operation.</summary>
    [DataContract]
    public sealed class AvoidanceZoneListItem
    {
        /// <summary>The avoidance zone's territory ID.</summary>
        [DataMember(Name = "territory_id", EmitDefaultValue = false)]
        public string TerritoryId { get; set; }

        /// <summary>The territory name.</summary>
        [DataMember(Name = "territory_name", EmitDefaultValue = false)]
        public string TerritoryName { get; set; }

        /// <summary>The territory color.</summary>
        [DataMember(Name = "territory_color", EmitDefaultValue = false)]
        public string TerritoryColor { get; set; }

        /// <summary>The member ID, when present.</summary>
        [DataMember(Name = "member_id", EmitDefaultValue = false)]
        public long? MemberId { get; set; }

        /// <summary>The shape type and coordinate or radius strings.</summary>
        [DataMember(Name = "territory", EmitDefaultValue = false)]
        public Territory Territory { get; set; }
    }
}
