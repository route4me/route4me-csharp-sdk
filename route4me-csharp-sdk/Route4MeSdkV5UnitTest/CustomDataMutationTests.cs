using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes;
using Route4MeSDK.QueryTypes.V5;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class CustomDataMutationTests
    {
        public static IEnumerable<object[]> ModelsAndSerializers()
        {
            foreach (var model in new[] { "member-request", "member-response", "team-request", "team-response" })
            {
                yield return new object[] { model, "newtonsoft" };
                // MemberParametersV4 has no DataContract attribute; exercise the SDK's existing fallback.
                yield return new object[] { model, model == "member-request" ? "sdk-default" : "data-contract" };
            }
        }

        [Theory]
        [MemberData(nameof(ModelsAndSerializers))]
        public void EditsToReturnedDictionaryPersistOnWire(string model, string serializer)
        {
            var value = Create(model);
            Set(value, new Dictionary<string, string> { ["existing"] = "before", ["removed"] = "old" });

            var data = Get(value);
            data["existing"] = "after";
            data.Add("added", "new");
            data.Add("empty", null);
            Assert.True(data.Remove("removed"));

            Assert.Same(data, Get(value));
            Assert.Equal("", data["empty"]);
            AssertCustomData(value, serializer, "{\"existing\":\"after\",\"added\":\"new\",\"empty\":\"\"}");
        }

        [Theory]
        [MemberData(nameof(ModelsAndSerializers))]
        public void AssignmentStillCopiesAndNormalizesValues(string model, string serializer)
        {
            var source = new Dictionary<string, string> { ["name"] = "original", ["empty"] = null };
            var value = Create(model);
            Set(value, source);

            Assert.NotSame(source, Get(value));
            Assert.Null(source["empty"]);
            source["name"] = "source changed";
            source.Add("source-only", "value");

            AssertCustomData(value, serializer, "{\"name\":\"original\",\"empty\":\"\"}");
            // A null added after assignment must retain the existing empty-string wire representation.
            Get(value)["later-null"] = null;
            AssertCustomData(value, serializer, "{\"name\":\"original\",\"empty\":\"\",\"later-null\":\"\"}");
        }

        [Theory]
        [MemberData(nameof(ModelsAndSerializers))]
        public void ClearAndNullPreserveExistingWireShapes(string model, string serializer)
        {
            var value = Create(model);
            Assert.Null(Get(value));
            Set(value, new Dictionary<string, string> { ["remove"] = "value" });
            Get(value).Clear();

            Assert.Empty(Get(value));
            AssertCustomData(value, serializer, "{}");
            Set(value, null);
            Assert.Null(Get(value));
            var json = JObject.Parse(Serialize(value, serializer));
            if (serializer == "data-contract")
                Assert.Null(json["custom_data"]);
            else
                Assert.Equal(JTokenType.Null, json["custom_data"].Type);
        }

        [Theory]
        [MemberData(nameof(ModelsAndSerializers))]
        public void InstancesAndReplacementAssignmentsRemainIndependent(string model, string serializer)
        {
            var source = new Dictionary<string, string> { ["shared"] = "original" };
            var first = Create(model);
            var second = Create(model);
            Set(first, source);
            Set(second, source);
            var oldData = Get(first);
            oldData["shared"] = "edited";

            Assert.NotSame(oldData, Get(second));
            Assert.Equal("original", source["shared"]);
            AssertCustomData(first, serializer, "{\"shared\":\"edited\"}");
            AssertCustomData(second, serializer, "{\"shared\":\"original\"}");

            Set(first, new Dictionary<string, string> { ["replacement"] = "new" });
            oldData.Add("detached", "old");
            Assert.NotSame(oldData, Get(first));
            AssertCustomData(first, serializer, "{\"replacement\":\"new\"}");
            AssertCustomData(second, serializer, "{\"shared\":\"original\"}");
        }

        [Theory]
        [MemberData(nameof(ModelsAndSerializers))]
        public void DeserializedDictionariesRetainSubsequentEdits(string model, string serializer)
        {
            const string json = "{\"custom_data\":{\"existing\":\"before\",\"empty\":null}}";
            var type = Create(model).GetType();
            object value;
            if (serializer == "data-contract")
            {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    value = CreateDataContractSerializer(type).ReadObject(stream);
            }
            else
            {
                value = JsonConvert.DeserializeObject(json, type, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver()
                });
            }

            var data = Get(value);
            Assert.Equal("", data["empty"]);
            data["existing"] = "after";
            data.Add("added", "new");
            AssertCustomData(value, serializer, "{\"existing\":\"after\",\"empty\":\"\",\"added\":\"new\"}");
        }

        private static object Create(string model)
        {
            switch (model)
            {
                case "member-request": return new MemberParametersV4();
                case "member-response": return new MemberResponseV4();
                case "team-request": return new TeamRequest();
                case "team-response": return new TeamResponse();
                default: throw new ArgumentOutOfRangeException(nameof(model));
            }
        }

        private static PropertyInfo CustomDataProperty(object value)
        {
            return value.GetType().GetProperty(value is MemberParametersV4 ? "custom_data" : "CustomData");
        }

        private static Dictionary<string, string> Get(object value)
        {
            return (Dictionary<string, string>)CustomDataProperty(value).GetValue(value);
        }

        private static void Set(object value, Dictionary<string, string> data)
        {
            CustomDataProperty(value).SetValue(value, data);
        }

        private static void AssertCustomData(object value, string serializer, string expected)
        {
            var json = JObject.Parse(Serialize(value, serializer));
            var data = Assert.IsType<JObject>(json["custom_data"]);
            Assert.True(JToken.DeepEquals(JObject.Parse(expected), data), data.ToString());
            Assert.Null(json["CustomData"]);
        }

        private static string Serialize(object value, string serializer)
        {
            if (serializer == "newtonsoft") return R4MeUtils.SerializeObjectToJson(value, true);
            if (serializer == "sdk-default") return R4MeUtils.SerializeObjectToJson(value);
            using (var stream = new MemoryStream())
            {
                CreateDataContractSerializer(value.GetType()).WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        private static DataContractJsonSerializer CreateDataContractSerializer(Type type)
        {
            return new DataContractJsonSerializer(type, new DataContractJsonSerializerSettings
            {
                UseSimpleDictionaryFormat = true
            });
        }
    }
}
