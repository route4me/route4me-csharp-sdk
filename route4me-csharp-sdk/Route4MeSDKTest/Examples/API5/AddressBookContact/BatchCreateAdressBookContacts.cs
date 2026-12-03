using System;
using Route4MeSDK.DataTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Create two address book contacts using the V5 batch operation.</summary>
        public void BatchCreateAdressBookContacts()
        {
            var route4Me = new Route4MeManagerV5(ActualApiKey);
            // Replace these contacts with the addresses and coordinates you want to save.
            var request = new Route4MeManagerV5.BatchCreatingAddressBookContactsRequest
            {
                Data = new[]
                {
                    new AddressBookContact
                    {
                        AddressAlias = "Batch example one", Address1 = "717 5th Ave, New York, NY",
                        CachedLat = 40.7669692, CachedLng = -73.9693864,
                        CurbsideLat = 40.7669692, CurbsideLng = -73.9693864, AddressStopType = "DELIVERY"
                    },
                    new AddressBookContact
                    {
                        AddressAlias = "Batch example two", Address1 = "350 5th Ave, New York, NY",
                        CachedLat = 40.7484, CachedLng = -73.9857,
                        CurbsideLat = 40.7484, CurbsideLng = -73.9857, AddressStopType = "DELIVERY"
                    }
                }
            };

            var response = route4Me.BatchCreateAdressBookContacts(request, null, out var error);
            if (error != null)
            {
                PrintAddressBookExampleError("BatchCreateAdressBookContacts", error);
                return;
            }

            Console.WriteLine(response?.status == true
                ? "The contacts were created. The batch response does not contain their IDs."
                : "The response did not confirm that the contacts were created.");
        }

        private static void PrintAddressBookExampleError(string operation, ResultResponse error)
        {
            Console.WriteLine($"{operation} failed.");
            if (error.Messages == null) return;
            foreach (var message in error.Messages)
                Console.WriteLine($"{message.Key}: {string.Join(", ", message.Value ?? Array.Empty<string>())}");
        }
    }
}
