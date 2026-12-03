using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes.V5
{
    [DataContract]
    public sealed class RouteDestinationColumnsResource
    {
        [DataMember(Name = "categories")]
        public RouteDestinationColumnCategory[] Categories { get; set; }

        [DataMember(Name = "order")]
        public string[] Order { get; set; }

        [DataMember(Name = "default_order")]
        public string[] DefaultOrder { get; set; }
    }

    [DataContract]
    public sealed class RouteDestinationColumnCategory
    {
        [DataMember(Name = "category")]
        public string Category { get; set; }

        [DataMember(Name = "columns")]
        public RouteDestinationColumnItem[] Columns { get; set; }
    }

    [DataContract]
    public sealed class RouteDestinationColumnItem
    {
        [DataMember(Name = "id")]
        public string Id { get; set; }

        [DataMember(Name = "title")]
        public string Title { get; set; }
    }

    [DataContract]
    public sealed class RouteDestinationFieldsResponse
    {
        [DataMember(Name = "fields")]
        public RouteDestinationFieldItem[] Fields { get; set; }
    }

    [DataContract]
    public sealed class RouteDestinationFieldItem
    {
        [DataMember(Name = "label")]
        public string Label { get; set; }

        [DataMember(Name = "value")]
        public string Value { get; set; }

        [DataMember(Name = "kind")]
        public string Kind { get; set; }

        [DataMember(Name = "type")]
        public string Type { get; set; }
    }

    [DataContract]
    public sealed class EditDestinationColumnsResponse
    {
        [DataMember(Name = "order")]
        public string[] Order { get; set; }
    }
}
