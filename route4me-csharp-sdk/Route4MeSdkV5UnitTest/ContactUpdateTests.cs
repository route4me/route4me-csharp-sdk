using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class ContactUpdateTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SelectedPropertiesKeepTheIdentifierAndExplicitNulls(bool selectsIdentifier)
        {
            using (var transport = new RecordingTransport())
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var contact = new AddressBookContact
                {
                    AddressId = 41, FirstName = "Updated", LastName = null,
                    Address1 = "unchanged address", AddressAlias = "unchanged alias"
                };
                var selected = new List<string> { nameof(AddressBookContact.FirstName), nameof(AddressBookContact.LastName) };
                if (selectsIdentifier) selected.Add(nameof(AddressBookContact.AddressId));
                var originalSelection = selected.ToArray();

                var result = manager.UpdateAddressBookContact(contact, selected, out var error);

                AssertResponseAndRequest(result, error, transport);
                Assert.Equal(originalSelection, selected);
                Assert.Equal("Updated", (string)transport.Body["first_name"]);
                Assert.Equal(JTokenType.Null, transport.Body["last_name"].Type);
                Assert.Null(transport.Body.Property("address_1"));
                Assert.Null(transport.Body.Property("address_alias"));
            }
        }

        [Fact]
        public void ComparedContactsKeepTheIdentifierAndOnlyModifiedFields()
        {
            using (var transport = new RecordingTransport())
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var initial = new AddressBookContact
                {
                    AddressId = 41, FirstName = "Original", LastName = "Clear me", Address1 = "unchanged address"
                };
                var modified = new AddressBookContact
                {
                    AddressId = 41, FirstName = "Updated", LastName = null, Address1 = "unchanged address"
                };

                var result = manager.UpdateAddressBookContact(modified, initial, out var error);

                AssertResponseAndRequest(result, error, transport);
                Assert.Equal("Updated", (string)transport.Body["first_name"]);
                Assert.Equal(JTokenType.Null, transport.Body["last_name"].Type);
                Assert.Null(transport.Body.Property("address_1"));
                Assert.Equal("Original", initial.FirstName);
                Assert.Equal("Clear me", initial.LastName);
            }
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void NullComparedContactsReturnTheValidationErrorWithoutRequests(bool nullModified, bool nullInitial)
        {
            using (var transport = new RecordingTransport())
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var modified = nullModified ? null : new AddressBookContact { AddressId = 41 };
                var initial = nullInitial ? null : new AddressBookContact { AddressId = 41 };
                Assert.Null(manager.UpdateAddressBookContact(modified, initial, out var error));
                Assert.Equal("The initial and modified contacts should not be null", error);
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Fact]
        public void SameContactReferenceUsesTheExistingIdentifierOnlyUpdate()
        {
            using (var transport = new RecordingTransport())
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var contact = new AddressBookContact { AddressId = 41, FirstName = "Updated" };
                var result = manager.UpdateAddressBookContact(contact, contact, out var error);
                AssertResponseAndRequest(result, error, transport);
                Assert.Single(transport.Body.Properties());
            }
        }

        [Fact]
        public void NullContactWithSelectedPropertiesReturnsValidationErrorWithoutRequests()
        {
            using (var transport = new RecordingTransport())
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateAddressBookContact(null,
                    new List<string> { nameof(AddressBookContact.FirstName) }, out var error));
                Assert.Equal("The contact should not be null", error);
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        private static void AssertResponseAndRequest(AddressBookContact result, string error, RecordingTransport transport)
        {
            Assert.True(string.IsNullOrEmpty(error), error);
            Assert.NotNull(result);
            Assert.Equal(41, result.AddressId);
            Assert.Equal("Updated", result.FirstName);
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal("/api.v4/address_book.php", transport.Uri.AbsolutePath);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
            Assert.Equal(41, (int)transport.Body["address_id"]);
            Assert.Equal("application/json", transport.ContentType);
        }

        private sealed class RecordingTransport : HttpMessageHandler
        {
            private HttpClient client;
            private HttpResponseMessage response;
            public int AcquireCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public JObject Body { get; private set; }
            public string ContentType { get; private set; }

            public HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Method = request.Method;
                Uri = request.RequestUri;
                ContentType = request.Content.Headers.ContentType.MediaType;
                Body = JObject.Parse(await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(
                        "{\"address_id\":41,\"first_name\":\"Updated\"}")))
                };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
