using System.IO;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using Route4MeSDK;
using Address = Route4MeSDK.DataTypes.Address;
using RouteParameters = Route4MeSDK.DataTypes.V5.RouteParameters;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class ModelDefaultValueTests
    {
        private const string AddressJson = "{\"tags\":[\"liftgate\",\"fragile\"]}";
        private const string RouteJson = "{\"bundling\":{\"mode\":2,\"merge_mode\":2,\"mode_params\":[\"dock\"]}," +
                                         "\"advanced_constraints\":[{\"max_capacity\":12,\"tags\":[\"liftgate\"]}]}";

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MissingComplexMembersHaveNullDefaults(bool populateMembers)
        {
            var settings = CreateSettings(populateMembers);
            Assert.Null(JsonConvert.DeserializeObject<Address>("{}", settings).Tags);
            var route = JsonConvert.DeserializeObject<RouteParameters>("{}", settings);
            Assert.Null(route.Bundling);
            Assert.Null(route.AdvancedConstraints);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExplicitNullComplexMembersRemainNull(bool populateMembers)
        {
            var settings = CreateSettings(populateMembers);
            Assert.Null(JsonConvert.DeserializeObject<Address>("{\"tags\":null}", settings).Tags);
            var route = JsonConvert.DeserializeObject<RouteParameters>(
                "{\"bundling\":null,\"advanced_constraints\":null}", settings);
            Assert.Null(route.Bundling);
            Assert.Null(route.AdvancedConstraints);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExplicitObjectsAndArraysRetainTheirValues(bool populateMembers)
        {
            var settings = CreateSettings(populateMembers);
            Assert.Equal(new[] { "liftgate", "fragile" }, JsonConvert.DeserializeObject<Address>(AddressJson, settings).Tags);
            var route = JsonConvert.DeserializeObject<RouteParameters>(RouteJson, settings);
            Assert.Equal(2, (int)route.Bundling.Mode);
            Assert.Equal(2, (int)route.Bundling.MergeMode);
            Assert.Equal(new[] { "dock" }, route.Bundling.ModeParams);
            var constraint = Assert.Single(route.AdvancedConstraints);
            Assert.Equal(12, constraint.MaximumCapacity);
            Assert.Equal(new[] { "liftgate" }, constraint.Tags);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExplicitEmptyArraysAndObjectRemainPresent(bool populateMembers)
        {
            var settings = CreateSettings(populateMembers);
            Assert.Empty(JsonConvert.DeserializeObject<Address>("{\"tags\":[]}", settings).Tags);
            var route = JsonConvert.DeserializeObject<RouteParameters>(
                "{\"bundling\":{},\"advanced_constraints\":[]}", settings);
            Assert.NotNull(route.Bundling);
            Assert.Empty(route.AdvancedConstraints);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NormalSerializersPreserveComplexWireValues(bool useNewtonsoft)
        {
            var address = JsonConvert.DeserializeObject<Address>(AddressJson);
            var route = JsonConvert.DeserializeObject<RouteParameters>(RouteJson);
            var addressOutput = JObject.Parse(Serialize(address, useNewtonsoft));
            var routeOutput = JObject.Parse(Serialize(route, useNewtonsoft));
            Assert.True(JToken.DeepEquals(JObject.Parse(AddressJson)["tags"], addressOutput["tags"]));
            Assert.True(JToken.DeepEquals(JObject.Parse(RouteJson)["bundling"]["mode_params"], routeOutput["bundling"]["mode_params"]));
            Assert.Equal(2, (int)routeOutput["bundling"]["mode"]);
            Assert.Equal(12, (int)routeOutput["advanced_constraints"][0]["max_capacity"]);
            Assert.Equal("liftgate", (string)routeOutput["advanced_constraints"][0]["tags"][0]);
            Assert.Null(addressOutput["Tags"]);
            Assert.Null(routeOutput["Bundling"]);
            Assert.Null(routeOutput["AdvancedConstraints"]);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NormalSerializersPreserveNullEmissionPolicy(bool useNewtonsoft)
        {
            var address = JObject.Parse(Serialize(new Address(), useNewtonsoft));
            var route = JObject.Parse(Serialize(new RouteParameters(), useNewtonsoft));
            foreach (var token in new[] { address["tags"], route["bundling"], route["advanced_constraints"] })
            {
                // The SDK's Newtonsoft resolver includes defaults; DataContract honors EmitDefaultValue=false.
                if (useNewtonsoft) Assert.Equal(JTokenType.Null, token.Type);
                else Assert.Null(token);
            }
        }

        private static JsonSerializerSettings CreateSettings(bool populateMembers)
        {
            return new JsonSerializerSettings
            {
                DefaultValueHandling = DefaultValueHandling.Populate,
                ContractResolver = populateMembers ? new PopulateMembersResolver() : new DefaultContractResolver()
            };
        }

        private static string Serialize(object value, bool useNewtonsoft)
        {
            if (useNewtonsoft) return R4MeUtils.SerializeObjectToJson(value, true);
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(value.GetType()).WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        private sealed class PopulateMembersResolver : DefaultContractResolver
        {
            protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
            {
                var property = base.CreateProperty(member, memberSerialization);
                // DataMember.EmitDefaultValue=false otherwise overrides global Populate with Ignore.
                // Explicitly enable member population without replacing the model's declared default.
                property.DefaultValueHandling = DefaultValueHandling.Populate;
                return property;
            }
        }
    }
}
