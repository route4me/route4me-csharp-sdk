using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>A server-selected page of address book location types.</summary>
    [DataContract]
    public sealed class LocationTypeCollection
    {
        [DataMember(Name = "data", EmitDefaultValue = false)]
        public LocationTypeResponse[] Data { get; set; }

        [DataMember(Name = "meta", EmitDefaultValue = false)]
        public LocationTypeCollectionMeta Meta { get; set; }

        [DataMember(Name = "links", EmitDefaultValue = false)]
        public LocationTypeCollectionLinks Links { get; set; }
    }

    /// <summary>Pagination metadata returned with a location type collection.</summary>
    [DataContract]
    public sealed class LocationTypeCollectionMeta
    {
        [DataMember(Name = "current_page", EmitDefaultValue = false)]
        public long? CurrentPage { get; set; }

        [DataMember(Name = "from", EmitDefaultValue = false)]
        public long? From { get; set; }

        [DataMember(Name = "last_page", EmitDefaultValue = false)]
        public long? LastPage { get; set; }

        [DataMember(Name = "path", EmitDefaultValue = false)]
        public string Path { get; set; }

        [DataMember(Name = "per_page", EmitDefaultValue = false)]
        public long? PerPage { get; set; }

        [DataMember(Name = "to", EmitDefaultValue = false)]
        public long? To { get; set; }

        [DataMember(Name = "total", EmitDefaultValue = false)]
        public long? Total { get; set; }

        [DataMember(Name = "links", EmitDefaultValue = false)]
        public LocationTypePaginationLink[] Links { get; set; }
    }

    /// <summary>A labeled page link included in location type pagination metadata.</summary>
    [DataContract]
    public sealed class LocationTypePaginationLink
    {
        [DataMember(Name = "url", EmitDefaultValue = false)]
        public string Url { get; set; }

        [DataMember(Name = "label", EmitDefaultValue = false)]
        public string Label { get; set; }

        [DataMember(Name = "active", EmitDefaultValue = false)]
        public bool? Active { get; set; }
    }

    /// <summary>Navigation links returned with a location type collection.</summary>
    [DataContract]
    public sealed class LocationTypeCollectionLinks
    {
        [DataMember(Name = "first", EmitDefaultValue = false)]
        public string First { get; set; }

        [DataMember(Name = "last", EmitDefaultValue = false)]
        public string Last { get; set; }

        [DataMember(Name = "prev", EmitDefaultValue = false)]
        public string Prev { get; set; }

        [DataMember(Name = "next", EmitDefaultValue = false)]
        public string Next { get; set; }
    }
}
