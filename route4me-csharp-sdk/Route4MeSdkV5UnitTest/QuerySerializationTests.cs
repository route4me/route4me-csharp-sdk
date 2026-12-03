using System.Web;
using Route4MeSDK.QueryTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class QuerySerializationTests
    {
        [Fact]
        public void OmitsEqualBoxedAndStringDefaults()
        {
            var parameters = new DefaultParameters { Text = new string(new[] { 's', 'a', 'm', 'e' }) };
            Assert.Equal("?required=0", parameters.Serialize());
        }

        [Fact]
        public void EmitsNondefaultValuesAndKeepsBooleanConversion()
        {
            var parameters = new DefaultParameters
            {
                Limit = 31, Enabled = true, OptionalEnabled = false, Ratio = 2.5, Text = "other"
            };
            var query = HttpUtility.ParseQueryString(parameters.Serialize("fixture-key"));
            Assert.Equal("31", query["limit"]);
            Assert.Equal("1", query["enabled"]);
            Assert.Equal("0", query["optional"]);
            Assert.Equal(2.5.ToString(), query["ratio"]);
            Assert.Equal("other", query["text"]);
            Assert.Equal("0", query["required"]);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        [Theory]
        [InlineData(null, "?test=one%26two")]
        [InlineData("", "?test=one%26two")]
        [InlineData("fixture-key", "?api_key=fixture-key&test=one%26two")]
        public void JoinsExplicitParametersWithoutAnEmptyLeadingParameter(string apiKey, string expected)
        {
            var parameters = new GenericParameters();
            parameters.ParametersCollection.Add("test", "one&two");
            Assert.Equal(expected, parameters.Serialize(apiKey));
            Assert.Equal("one&two", HttpUtility.ParseQueryString(parameters.Serialize(apiKey))["test"]);
        }

        [Theory]
        [InlineData(null, "?")]
        [InlineData("", "?")]
        [InlineData("fixture-key", "?api_key=fixture-key")]
        public void PreservesEmptyQueryAndApiKeyOnlyResults(string apiKey, string expected)
        {
            Assert.Equal(expected, new GenericParameters().Serialize(apiKey));
        }

        private sealed class DefaultParameters : GenericParameters
        {
            [HttpQueryMember(Name = "limit", EmitDefaultValue = false, DefaultValue = 30)]
            public int Limit { get; set; } = 30;

            [HttpQueryMember(Name = "enabled", EmitDefaultValue = false, DefaultValue = false)]
            public bool Enabled { get; set; }

            [HttpQueryMember(Name = "optional", EmitDefaultValue = false, DefaultValue = true)]
            public bool? OptionalEnabled { get; set; } = true;

            [HttpQueryMember(Name = "ratio", EmitDefaultValue = false, DefaultValue = 1.5)]
            public double Ratio { get; set; } = 1.5;

            [HttpQueryMember(Name = "text", EmitDefaultValue = false, DefaultValue = "same")]
            public string Text { get; set; } = "same";

            [HttpQueryMember(Name = "absent", EmitDefaultValue = false)]
            public string Absent { get; set; }

            [HttpQueryMember(Name = "required", EmitDefaultValue = true, DefaultValue = 0)]
            public int Required { get; set; }
        }
    }
}
