using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>A custom note type returned by the V5 API.</summary>
    [DataContract]
    public sealed class CustomNoteTypeResponse
    {
        /// <summary>The custom note type ID, when present.</summary>
        [DataMember(Name = "note_custom_type_id", EmitDefaultValue = false)]
        public long? NoteCustomTypeId { get; set; }

        /// <summary>The custom note type name.</summary>
        [DataMember(Name = "note_custom_type", EmitDefaultValue = false)]
        public string NoteCustomType { get; set; }

        /// <summary>The root owner's member ID, when present.</summary>
        [DataMember(Name = "root_owner_member_id", EmitDefaultValue = false)]
        public long? RootOwnerMemberId { get; set; }

        /// <summary>The allowed custom note values.</summary>
        [DataMember(Name = "note_custom_type_values", EmitDefaultValue = false)]
        public string[] NoteCustomTypeValues { get; set; }
    }
}
