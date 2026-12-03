using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Contact = Route4MeSDK.DataTypes.AddressBookContact;
using ContactV5 = Route4MeSDK.DataTypes.V5.AddressBookContact;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class ContactCustomDataTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ArrayAndNullAssignmentsClearPreviousData(bool v5)
        {
            var contact = CreateContact(v5);
            var clearingValues = new object[]
            {
                null, Array.Empty<object>(), Array.Empty<string>(), new[] { "old" },
                new[] { 1 }, new int[1, 1], new JArray(), new JArray("old")
            };
            foreach (var value in clearingValues)
            {
                SetData(contact, new Dictionary<string, string> { { "stale", "value" } });
                Assert.NotNull(GetData(contact));
                SetData(contact, value);
                Assert.Null(GetData(contact));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SupportedObjectAssignmentsRemainCompatible(bool v5)
        {
            var contact = CreateContact(v5);
            var dictionary = new Dictionary<string, string> { { "door", "west" } };
            SetData(contact, dictionary);
            Assert.Same(dictionary, GetData(contact));

            // Unrecognized scalar inputs retain the existing behavior and do not erase valid data.
            SetData(contact, "not a custom-data object");
            Assert.Same(dictionary, GetData(contact));

            SetData(contact, JObject.Parse("{\"door\":\"east\",\"instructions\":null}"));
            var converted = Assert.IsType<Dictionary<string, string>>(GetData(contact));
            Assert.Equal("east", converted["door"]);
            Assert.Null(converted["instructions"]);
            Assert.Equal(2, converted.Count);

            SetData(contact, Array.Empty<object>());
            SetData(contact, dictionary);
            Assert.Same(dictionary, GetData(contact));
        }

        [Theory]
        [InlineData(false, "[]")]
        [InlineData(false, "null")]
        [InlineData(true, "[]")]
        [InlineData(true, "null")]
        public void NewtonsoftPopulationClearsStaleData(bool v5, string value)
        {
            var contact = CreateContact(v5);
            SetData(contact, new Dictionary<string, string> { { "stale", "value" } });
            JsonConvert.PopulateObject("{\"address_custom_data\":" + value + "}", contact,
                new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    ObjectCreationHandling = ObjectCreationHandling.Replace
                });

            Assert.Null(GetData(contact));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void SerializersReadArrayAndNullShapes(bool v5, bool useNewtonsoft)
        {
            foreach (var value in new[] { "[]", "null" })
            {
                var json = "{\"address_alias\":\"dock\",\"address_custom_data\":" + value + "}";
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    object contact;
                    if (useNewtonsoft)
                        contact = v5 ? (object)stream.ReadObjectNew<ContactV5>() : stream.ReadObjectNew<Contact>();
                    else
                        contact = new DataContractJsonSerializer(v5 ? typeof(ContactV5) : typeof(Contact)).ReadObject(stream);

                    Assert.Null(GetData(contact));
                    Assert.Equal("dock", v5 ? ((ContactV5)contact).AddressAlias : ((Contact)contact).AddressAlias);
                }
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NewtonsoftRetainsDictionaryWireValues(bool v5)
        {
            const string json = "{\"address_custom_data\":{\"door\":\"west\",\"service\":\"delivery\"}}";
            var contact = v5 ? (object)R4MeUtils.ReadObjectNew<ContactV5>(json) : R4MeUtils.ReadObjectNew<Contact>(json);
            var dictionary = Assert.IsType<Dictionary<string, string>>(GetData(contact));
            Assert.Equal("west", dictionary["door"]);
            Assert.Equal("delivery", dictionary["service"]);
            var output = JObject.Parse(R4MeUtils.SerializeObjectToJson(contact, true));
            Assert.True(JToken.DeepEquals(JObject.Parse(json)["address_custom_data"], output["address_custom_data"]));
            Assert.Null(output["AddressCustomData"]);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DataContractOmitsClearedCustomData(bool v5)
        {
            var contact = CreateContact(v5);
            SetData(contact, new Dictionary<string, string> { { "stale", "value" } });
            SetData(contact, Array.Empty<object>());
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(contact.GetType()).WriteObject(stream, contact);
                var output = JObject.Parse(Encoding.UTF8.GetString(stream.ToArray()));
                Assert.Null(output["address_custom_data"]);
            }
        }

        private static object CreateContact(bool v5)
        {
            return v5 ? (object)new ContactV5() : new Contact();
        }

        private static void SetData(object contact, object value)
        {
            if (contact is ContactV5 current) current.AddressCustomData = value;
            else ((Contact)contact).AddressCustomData = value;
        }

        private static object GetData(object contact)
        {
            return contact is ContactV5 current ? current.AddressCustomData : ((Contact)contact).AddressCustomData;
        }
    }
}
