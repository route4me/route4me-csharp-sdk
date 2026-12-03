using System.Runtime.Serialization;

namespace Route4MeSDK.QueryTypes.V5
{
    [DataContract]
    public sealed class EditDestinationColumnsRequest : GenericParameters
    {
        [DataMember(Name = "columns_configurator_key")]
        public string ColumnsConfiguratorKey { get; set; }

        [DataMember(Name = "order")]
        public string[] Order { get; set; }
    }
}
