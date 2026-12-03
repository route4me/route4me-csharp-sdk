using System.IO;
using System.Text;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class ContactScheduleJsonTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReadsEachContactScheduleWithoutRewritingOtherFields(bool useStream)
        {
            const string json = @"{
                ""total"": 5, ""results"": [
                    {""schedule"": {""mode"":""daily"", ""daily"":{""every"":2}}, ""first_name"":""A }, B""},
                    {""first_name"":""C"", ""schedule"":{""mode"":""weekly""}},
                    {""schedule"":[{""mode"":""monthly""},{""mode"":""annually""}]},
                    {""schedule"":[]},
                    {""schedule"":null}
                ]}";
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var response = useStream
                    ? stream.ReadObjectNew<Route4MeManager.GetAddressBookContactsResponse>()
                    : R4MeUtils.ReadObjectNew<Route4MeManager.GetAddressBookContactsResponse>(json);

                Assert.True(stream.CanRead);
                Assert.Equal(5u, response.Total);
                Assert.Equal(5, response.Results.Length);
                Assert.Equal("A }, B", response.Results[0].FirstName);
                Assert.Equal("daily", Assert.Single(response.Results[0].Schedule).Mode);
                Assert.Equal("C", response.Results[1].FirstName);
                Assert.Equal("weekly", Assert.Single(response.Results[1].Schedule).Mode);
                Assert.Collection(response.Results[2].Schedule,
                    value => Assert.Equal("monthly", value.Mode),
                    value => Assert.Equal("annually", value.Mode));
                Assert.Empty(response.Results[3].Schedule);
                Assert.Null(response.Results[4].Schedule);
            }
        }
    }
}
