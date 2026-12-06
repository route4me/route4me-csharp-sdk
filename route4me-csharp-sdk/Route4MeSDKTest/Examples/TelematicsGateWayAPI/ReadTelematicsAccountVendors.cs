using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads the member's account vendor list and prints only the number of rows.</summary>
        public void ReadTelematicsAccountVendors(string telematicsApiToken)
        {
            var manager = new Route4MeManager(ActualApiKey);
            var vendors = manager.GetTelematicsAccountVendors(telematicsApiToken, out var error);
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine($"Account vendors returned: {vendors?.Count ?? 0}");
        }
    }
}
