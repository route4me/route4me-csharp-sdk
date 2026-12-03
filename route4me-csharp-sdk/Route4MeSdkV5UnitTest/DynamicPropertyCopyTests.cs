using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using Route4MeSDK.DataTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DynamicPropertyCopyTests
    {
        [Fact]
        public void SkipsUnannotatedAndMissingPropertiesAndContinuesCopying()
        {
            var target = new Route4MeDynamicClass();
            target.CopyPropertiesFromClass(new CopySource { Plain = "plain", Named = "value" },
                new List<string> { "Plain", "Missing", "Named" }, out var error);

            Assert.Equal("", error);
            Assert.Single(target.DynamicProperties);
            Assert.Equal("value", target.DynamicProperties["wire_name"]);
        }

        [Fact]
        public void UsesDataMemberNamesWithMixedAttributesAndNamedArguments()
        {
            var target = new Route4MeDynamicClass();
            target.CopyPropertiesFromClass(new CopySource { Mixed = "mixed", Reordered = "reordered" },
                new List<string> { "Unrelated", "Ignored", "Mixed", "Reordered" }, out var error);

            Assert.Equal("", error);
            Assert.Equal(2, target.DynamicProperties.Count);
            Assert.Equal("mixed", target.DynamicProperties["mixed_wire"]);
            Assert.Equal("reordered", target.DynamicProperties["reordered_wire"]);
        }

        [Fact]
        public void KeepsExistingValuesAndCopiesExplicitNullValues()
        {
            var target = new Route4MeDynamicClass();
            target.DynamicProperties["wire_name"] = "existing";
            target.CopyPropertiesFromClass(new CopySource { Named = "replacement", Mixed = null },
                new List<string> { "Named", "Named", "Mixed" }, out var error);

            Assert.Equal("", error);
            Assert.Equal(2, target.DynamicProperties.Count);
            Assert.Equal("existing", target.DynamicProperties["wire_name"]);
            Assert.True(target.DynamicProperties.ContainsKey("mixed_wire"));
            Assert.Null(target.DynamicProperties["mixed_wire"]);
        }

        private sealed class CopySource
        {
            public string Plain { get; set; }

            [DataMember(Name = "wire_name")]
            public string Named { get; set; }

            [Unrelated(Name = "not_a_wire_name")]
            public string Unrelated { get; set; }

            [IgnoreDataMember]
            public string Ignored { get; set; }

            [Unrelated(Name = "not_a_wire_name")]
            [DataMember(Name = "mixed_wire", EmitDefaultValue = false)]
            public string Mixed { get; set; }

            [DataMember(Order = 1, Name = "reordered_wire")]
            [Unrelated(Name = "also_not_a_wire_name")]
            public string Reordered { get; set; }
        }

        [AttributeUsage(AttributeTargets.Property)]
        private sealed class UnrelatedAttribute : Attribute
        {
            public string Name { get; set; }
        }
    }
}
