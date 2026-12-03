using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes.V5
{
    [DataContract]
    public sealed class AddressBookCustomFieldsResponse
    {
        [DataMember(Name = "custom_fields", EmitDefaultValue = false)]
        public AddressBookCustomField[] CustomFields { get; set; }
    }

    [DataContract]
    public sealed class AddressBookCustomField
    {
        [DataMember(Name = "label", EmitDefaultValue = false)]
        public string Label { get; set; }

        [DataMember(Name = "value", EmitDefaultValue = false)]
        public string Value { get; set; }

        [DataMember(Name = "kind", EmitDefaultValue = false)]
        public string Kind { get; set; }

        [DataMember(Name = "type", EmitDefaultValue = false)]
        public string Type { get; set; }

        [DataMember(Name = "operators_exclude", EmitDefaultValue = false)]
        public string[] OperatorsExclude { get; set; }
    }
}
