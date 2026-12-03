using System.Runtime.Serialization;

namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>The JSON body for creating an address book location type.</summary>
    [DataContract]
    public sealed class LocationTypeCreateRequest
    {
        /// <summary>Required name, up to 128 characters.</summary>
        [DataMember(Name = "name", EmitDefaultValue = false)]
        public string Name { get; set; }

        /// <summary>Optional description, up to 255 characters. Null omits the field.</summary>
        [DataMember(Name = "description", EmitDefaultValue = false)]
        public string Description { get; set; }

        /// <summary>Required parent-type flag. Both true and false are sent.</summary>
        [DataMember(Name = "is_parent_type", EmitDefaultValue = true)]
        public bool IsParentType { get; set; }

        /// <summary>Required child-type flag. Both true and false are sent.</summary>
        [DataMember(Name = "is_child_type", EmitDefaultValue = true)]
        public bool IsChildType { get; set; }
    }
}
