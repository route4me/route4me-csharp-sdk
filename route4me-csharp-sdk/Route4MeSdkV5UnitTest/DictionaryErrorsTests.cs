using System;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DictionaryErrorsTests
    {
        [Fact]
        public void ReassigningADynamicPropertyPreservesOtherFieldsAndAllowsNull()
        {
            var model = new Route4MeDynamicClass();
            dynamic fields = model;
            fields.Name = "original";
            fields.Other = "untouched";
            fields.Name = "replacement";
            Assert.Equal("replacement", (string)fields.Name);
            fields.Name = null;
            Assert.True(model.DynamicProperties.ContainsKey("Name"));
            Assert.Null(model.DynamicProperties["Name"]);
            Assert.Equal("untouched", model.DynamicProperties["Other"]);
            Assert.Equal(2, model.DynamicProperties.Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PreservesBothExceptionMessagesWhenPresent(bool hasInner)
        {
            var exception = new Exception("outer", hasInner ? new Exception("inner") : null);
            var response = Route4MeManagerV5.BuildErrorResponse(exception);
            Assert.False(response.Status);
            Assert.Equal(new[] { "outer" }, response.Messages["Error"]);
            Assert.Equal(hasInner ? 2 : 1, response.Messages.Count);
            if (hasInner) Assert.Equal(new[] { "inner" }, response.Messages["InnerException Error"]);
        }
    }
}
