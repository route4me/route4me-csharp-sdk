using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OrderCustomDataTests
    {
        [Theory]
        [InlineData("data-contract")]
        [InlineData("sdk-newtonsoft")]
        [InlineData("newtonsoft")]
        public void ObjectValuesSurviveDeserializationAndRoundTrip(string serializer)
        {
            const string json = "{\"order_id\":42,\"EXT_FIELD_custom_data\":{" +
                                "\"key\":\"value\",\"empty\":\"\",\"optional\":null," +
                                "\"special\":\"quoted \\\"text\\\" and \\u00e9\"}}";
            var order = Read(json, serializer);
            Assert.Equal(42, order.OrderId);
            Assert.Equal("value", order.ExtFieldCustomData["key"]);
            Assert.Equal(string.Empty, order.ExtFieldCustomData["empty"]);
            Assert.Null(order.ExtFieldCustomData["optional"]);
            Assert.Equal("quoted \"text\" and \u00e9", order.ExtFieldCustomData["special"]);

            var dictionary = order.ExtFieldCustomData;
            order.ExtFieldCustomData["key"] = "updated";
            order.ExtFieldCustomData["added"] = "new value";
            Assert.Same(dictionary, order.ExtFieldCustomData);
            var wire = JObject.Parse(Write(order, serializer));
            Assert.Equal("updated", (string)wire["EXT_FIELD_custom_data"]["key"]);
            Assert.Equal("new value", (string)wire["EXT_FIELD_custom_data"]["added"]);
            Assert.Null(wire["ExtFieldCustomData"]);
            Assert.Null(wire["ExtFieldCustomData2"]);
            var roundTrip = Read(wire.ToString(Formatting.None), serializer);
            Assert.Equal("updated", roundTrip.ExtFieldCustomData["key"]);
            Assert.Equal("new value", roundTrip.ExtFieldCustomData["added"]);
        }

        [Theory]
        [InlineData("data-contract")]
        [InlineData("sdk-newtonsoft")]
        [InlineData("newtonsoft")]
        public void AssignedDictionaryRetainsItsIdentityAndWireName(string serializer)
        {
            var data = new Dictionary<string, string> { { "order_type", "scheduled order" } };
            var order = new Order { ExtFieldCustomData = data };
            Assert.Same(data, order.ExtFieldCustomData);
            Assert.True(order.ShouldSerializeExtFieldCustomData());
            var wire = JObject.Parse(Write(order, serializer));
            Assert.Equal("scheduled order", (string)wire["EXT_FIELD_custom_data"]["order_type"]);
            Assert.Null(wire["ExtFieldCustomData"]);
            Assert.Null(wire["ExtFieldCustomData2"]);
        }

        [Theory]
        [InlineData("data-contract", "{}")]
        [InlineData("data-contract", "{\"EXT_FIELD_custom_data\":null}")]
        [InlineData("sdk-newtonsoft", "{}")]
        [InlineData("sdk-newtonsoft", "{\"EXT_FIELD_custom_data\":null}")]
        [InlineData("newtonsoft", "{}")]
        [InlineData("newtonsoft", "{\"EXT_FIELD_custom_data\":null}")]
        public void MissingAndNullValuesRemainNull(string serializer, string json)
        {
            var order = Read(json, serializer);
            Assert.Null(order.ExtFieldCustomData);
            Assert.False(order.ShouldSerializeExtFieldCustomData());
        }

        [Theory]
        [InlineData("data-contract")]
        [InlineData("sdk-newtonsoft")]
        [InlineData("newtonsoft")]
        public void EmptyObjectsRemainEmptyDictionaries(string serializer)
        {
            var order = Read("{\"EXT_FIELD_custom_data\":{}}", serializer);
            Assert.NotNull(order.ExtFieldCustomData);
            Assert.Empty(order.ExtFieldCustomData);
            Assert.Equal(JTokenType.Object, JObject.Parse(Write(order, serializer))["EXT_FIELD_custom_data"].Type);
        }

        [Theory]
        [InlineData("data-contract")]
        [InlineData("sdk-newtonsoft")]
        [InlineData("newtonsoft")]
        public void EmptyArrayResponsesRemainReadable(string serializer)
        {
            var order = Read("{\"order_id\":42,\"EXT_FIELD_custom_data\":[]}", serializer);
            Assert.Equal(42, order.OrderId);
            // DataContract accepts an empty collection; Newtonsoft retains the
            // legacy null value for the alternate empty-array representation.
            Assert.True(order.ExtFieldCustomData == null || order.ExtFieldCustomData.Count == 0);
        }

        [Theory]
        [InlineData("[{\"key\":\"value\"}]")]
        [InlineData("\"unexpected text\"")]
        [InlineData("42")]
        [InlineData("true")]
        public void NewtonsoftRetainsTheNonDictionaryFallback(string customDataJson)
        {
            var json = "{\"EXT_FIELD_custom_data\":" + customDataJson + ",\"order_id\":42}";
            foreach (var serializer in new[] { "sdk-newtonsoft", "newtonsoft" })
            {
                var order = Read(json, serializer);
                Assert.Null(order.ExtFieldCustomData);
                Assert.Equal(42, order.OrderId);
            }
        }

        private static Order Read(string json, string serializer)
        {
            if (serializer == "sdk-newtonsoft") return R4MeUtils.ReadObjectNew<Order>(json);
            if (serializer == "newtonsoft") return JsonConvert.DeserializeObject<Order>(json);
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                return stream.ReadObject<Order>();
        }

        private static string Write(Order order, string serializer)
        {
            if (serializer == "sdk-newtonsoft") return R4MeUtils.SerializeObjectToJson(order, true);
            if (serializer == "newtonsoft") return JsonConvert.SerializeObject(order);
            using (var stream = new MemoryStream())
            {
                var writer = new DataContractJsonSerializer(typeof(Order),
                    new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
                writer.WriteObject(stream, order);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
    }
}
