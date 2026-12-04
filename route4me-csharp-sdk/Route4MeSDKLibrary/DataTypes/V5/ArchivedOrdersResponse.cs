using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>A page of archived orders, retaining each order's complete JSON fields.</summary>
    [DataContract]
    public sealed class ArchivedOrdersResponse
    {
        /// <summary>The archived order rows, including custom data and additional server fields.</summary>
        [DataMember(Name = "items", EmitDefaultValue = false)]
        public JObject[] Items { get; set; }

        /// <summary>The cursor for the next request, or null when the server supplies no next cursor.</summary>
        [DataMember(Name = "next_page_cursor", EmitDefaultValue = false)]
        public string NextPageCursor { get; set; }
    }
}
