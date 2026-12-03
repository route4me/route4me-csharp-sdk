using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>An address book location type returned by the API.</summary>
    [DataContract]
    public sealed class LocationTypeResponse
    {
        [DataMember(Name = "location_type_id", EmitDefaultValue = false)]
        public string LocationTypeId { get; set; }

        [DataMember(Name = "name", EmitDefaultValue = false)]
        public string Name { get; set; }

        [DataMember(Name = "description", EmitDefaultValue = false)]
        public string Description { get; set; }

        [DataMember(Name = "is_parent_type", EmitDefaultValue = false)]
        public bool? IsParentType { get; set; }

        [DataMember(Name = "is_child_type", EmitDefaultValue = false)]
        public bool? IsChildType { get; set; }

        [DataMember(Name = "root_member_id", EmitDefaultValue = false)]
        public int? RootMemberId { get; set; }
    }
}
