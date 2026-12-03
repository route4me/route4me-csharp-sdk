using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>The response shared by the GET and POST address book clustering operations.</summary>
    [DataContract]
    public sealed class AddressBookClustersResponse
    {
        [DataMember(Name = "clusters", EmitDefaultValue = false)]
        public AddressBookCluster[] Clusters { get; set; }

        [DataMember(Name = "total", EmitDefaultValue = false)]
        public int? Total { get; set; }
    }

    /// <summary>A geographic cluster of address book contacts.</summary>
    [DataContract]
    public sealed class AddressBookCluster
    {
        [DataMember(Name = "geohash", EmitDefaultValue = false)]
        public string Geohash { get; set; }

        [DataMember(Name = "lat", EmitDefaultValue = false)]
        public double? Latitude { get; set; }

        [DataMember(Name = "lng", EmitDefaultValue = false)]
        public double? Longitude { get; set; }

        /// <summary>The bounding box coordinate arrays in the order returned by the API.</summary>
        [DataMember(Name = "bbox", EmitDefaultValue = false)]
        public double[][] BoundingBox { get; set; }

        [DataMember(Name = "address_count", EmitDefaultValue = false)]
        public double? AddressCount { get; set; }
    }
}
