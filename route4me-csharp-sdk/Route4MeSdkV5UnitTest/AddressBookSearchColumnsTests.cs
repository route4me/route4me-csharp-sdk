using Newtonsoft.Json;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookSearchColumnsTests
    {
        [Theory]
        [InlineData("[\"first_name\",\"last_name\"]", "[\"Ada\",\"Lovelace\"]", "", "Ada")]
        [InlineData("[\"last_name\",\"first_name\"]", "[\"Lovelace\",\"Ada\"]", "", "Ada")]
        [InlineData("[\"LastName\",\"FirstName\"]", "[\"Lovelace\",\"Ada\"]", "", "Ada")]
        [InlineData("[\"last_name\",\"unknown_column\",\"first_name\"]", "[\"Lovelace\",\"other\",\"Ada\"]",
            "Some of the properties have the wrong name", "Ada")]
        [InlineData("[\"last_name\",\"last_name\",\"first_name\"]", "[\"Lovelace\",\"unused\",\"Ada\"]",
            "Some of the properties have the wrong name", "Ada")]
        [InlineData("[\"last_name\",\"first_name\"]", "[\"Lovelace\"]",
            "Address book search row has fewer values than fields", null)]
        public void MapsEachFieldFromItsResponseColumn(string fields, string row, string expectedWarning,
            string expectedFirstName)
        {
            var json = "{\"total\":1,\"fields\":" + fields + ",\"results\":[" + row + "]}";
            var response = JsonConvert.DeserializeObject<Route4MeManager.SearchAddressBookLocationResponse>(json);

            var contacts = Route4MeManager.MapAddressBookSearchContacts(response, out var warning);

            var contact = Assert.Single(contacts);
            Assert.Equal(expectedFirstName, contact.FirstName);
            Assert.Equal("Lovelace", contact.LastName);
            Assert.Equal(expectedWarning, warning);
        }
    }
}
