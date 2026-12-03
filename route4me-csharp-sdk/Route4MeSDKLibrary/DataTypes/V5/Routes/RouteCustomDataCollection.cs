using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.DataTypes.V5
{
    /// <summary>Custom data returned by the bulk route lookup.</summary>
    [DataContract]
    public sealed class RouteCustomDataCollection
    {
        /// <summary>
        ///     Maps route IDs to custom data key-value pairs. Both an object and an array of
        ///     route-keyed objects in the API's data field are accepted.
        /// </summary>
        [DataMember(Name = "data", EmitDefaultValue = false)]
        [JsonConverter(typeof(RouteCustomDataDictionaryConverter))]
        public Dictionary<string, Dictionary<string, string>> Data { get; set; }
    }

    internal sealed class RouteCustomDataDictionaryConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType)
        {
            return objectType == typeof(Dictionary<string, Dictionary<string, string>>);
        }

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            var token = JToken.Load(reader);
            if (token.Type == JTokenType.Null) return null;

            var result = new Dictionary<string, Dictionary<string, string>>();
            if (token is JObject routes)
            {
                AddRoutes(routes, result, serializer);
            }
            else if (token is JArray entries)
            {
                foreach (var entry in entries)
                {
                    if (!(entry is JObject route))
                        throw new JsonSerializationException("Route custom data array entries must be objects.");
                    AddRoutes(route, result, serializer);
                }
            }
            else
            {
                throw new JsonSerializationException("Route custom data must be an object or an array of objects.");
            }

            return result;
        }

        private static void AddRoutes(JObject routes, Dictionary<string, Dictionary<string, string>> result,
            JsonSerializer serializer)
        {
            foreach (var route in routes.Properties())
            {
                if (route.Value.Type == JTokenType.Null)
                    result[route.Name] = null;
                else if (route.Value.Type == JTokenType.Object)
                    result[route.Name] = route.Value.ToObject<Dictionary<string, string>>(serializer);
                else
                    throw new JsonSerializationException("Each route's custom data must be an object or null.");
            }
        }

        public override bool CanWrite => false;

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            throw new NotSupportedException();
        }
    }
}
