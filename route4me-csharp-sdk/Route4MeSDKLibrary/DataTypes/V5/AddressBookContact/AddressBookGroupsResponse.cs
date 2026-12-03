using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The results envelope returned by the V5 address book group listing.</summary>
    [DataContract]
    public sealed class AddressBookGroupsResponse
    {
        [DataMember(Name = "results", EmitDefaultValue = false)]
        public AddressBookGroupDetails[] Results { get; set; }
    }

    /// <summary>A V5 address book group and its filter rules.</summary>
    [DataContract]
    public sealed class AddressBookGroupDetails
    {
        [DataMember(Name = "group_id", EmitDefaultValue = false)]
        public string GroupId { get; set; }

        [DataMember(Name = "group_name", EmitDefaultValue = false)]
        public string GroupName { get; set; }

        [DataMember(Name = "group_color", EmitDefaultValue = false)]
        public string GroupColor { get; set; }

        [DataMember(Name = "group_icon", EmitDefaultValue = false)]
        public string GroupIcon { get; set; }

        [DataMember(Name = "member_id", EmitDefaultValue = false)]
        public long? MemberId { get; set; }

        /// <summary>The complete filter object, including nested rule groups and additional rule fields.</summary>
        [DataMember(Name = "filter", EmitDefaultValue = false)]
        public JObject Filter { get; set; }
    }
}
