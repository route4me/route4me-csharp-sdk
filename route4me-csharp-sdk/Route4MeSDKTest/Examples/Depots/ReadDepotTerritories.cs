using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads the requested page of depot territories.</summary>
        public void ReadDepotTerritories(ulong page)
        {
            var manager = new Route4MeManager(ActualApiKey);
            var response = manager.GetDepotTerritories(page, out var error);
            if (response == null)
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine("Depot territories received (HTTP {0}, {1} bytes).",
                (int)response.StatusCode, response.RawBody.Length);
        }
    }
}
