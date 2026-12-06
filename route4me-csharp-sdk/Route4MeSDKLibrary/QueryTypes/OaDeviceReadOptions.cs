using System.Numerics;

namespace Route4MeSDK.QueryTypes
{
    /// <summary>Optional query controls for an OA device read. Null values are omitted.</summary>
    public class OaDeviceReadOptions
    {
        public BigInteger? Offset { get; set; }
        public BigInteger? CreatedTimeFromTs { get; set; }
        public BigInteger? CreatedTimeTrimTs { get; set; }
        public BigInteger? LastMovedAtFromTs { get; set; }
        public BigInteger? LastMovedAtTrimTs { get; set; }
        public BigInteger? LastPositionReceivedFromTs { get; set; }
        public BigInteger? LastPositionReceivedTrimTs { get; set; }
    }

    /// <summary>Additional query controls for OA member-device lists. No defaults or bounds are imposed locally.</summary>
    public sealed class OaDeviceListOptions : OaDeviceReadOptions
    {
        /// <summary>Matches vehicle_alias or external_id. Null omits the filter; an empty string is retained.</summary>
        public string Search { get; set; }
        public BigInteger? Limit { get; set; }
    }
}
