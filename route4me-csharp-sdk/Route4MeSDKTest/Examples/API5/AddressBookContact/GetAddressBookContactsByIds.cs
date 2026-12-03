using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Print existing contacts with empty or date-only schedule blacklists.</summary>
        public void GetAddressBookContactsByIds(int[] contactIds)
        {
            if (contactIds == null || contactIds.Length == 0 || Array.Exists(contactIds, id => id < 1))
            {
                Console.WriteLine("Supply at least one positive address book contact ID.");
                return;
            }

            var route4Me = new Route4MeManagerV5(ActualApiKey);
            var response = route4Me.GetAddressBookContactsByIds(contactIds, out var error);
            if (error != null)
            {
                PrintAddressBookExampleError("GetAddressBookContactsByIds", error);
                return;
            }

            if (response?.Results == null || response.Results.Length == 0)
            {
                Console.WriteLine("No contacts were returned.");
                return;
            }

            Console.WriteLine($"Total matching contacts: {response.Total}");
            foreach (var contact in response.Results)
            {
                if (contact == null) continue;
                Console.WriteLine($"{contact.AddressId}: {contact.AddressAlias}, {contact.Address1}");
                Console.WriteLine($"Latitude: {contact.CachedLat}; longitude: {contact.CachedLng}");
            }
        }
    }
}
