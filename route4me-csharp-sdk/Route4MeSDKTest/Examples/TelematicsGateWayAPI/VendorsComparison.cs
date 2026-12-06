using System;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>
        /// Compares the features and countries of selected telematics vendors.
        /// </summary>
        public void VendorsComparison()
        {
            // Create the manager with the api key
            var route4Me = new Route4MeManager(ActualApiKey);

            var vendorParameters = new TelematicsVendorParameters()
            {
                Vendors = "55,56,57"
            };

            // Run the query
            var comparison = route4Me.SearchTelematicsVendors(vendorParameters, out string errorString);
            if (comparison?.Vendors == null)
            {
                PrintExampleTelematicsVendor(null, errorString);
                return;
            }

            foreach (var vendor in comparison.Vendors)
            {
                if (vendor == null) continue;
                Console.WriteLine(vendor.Name);

                if (vendor.Features != null)
                    foreach (var feature in vendor.Features)
                        if (feature != null) Console.WriteLine($"  {feature.Name} ({feature.FeatureGroup})");

                if (vendor.Countries != null)
                    foreach (var country in vendor.Countries)
                        if (country != null) Console.WriteLine($"  {country.CountryName} ({country.CountryCode})");
            }
        }
    }
}
