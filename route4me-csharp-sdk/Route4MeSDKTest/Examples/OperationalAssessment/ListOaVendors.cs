using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists vendors using the supplied Operational Assessment API key.</summary>
        public void ListOaVendors(string oaApiKey)
        {
            var manager = new Route4MeManager(oaApiKey);
            var result = manager.GetOaVendors(out var error);
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            if (result?["data"] is JArray vendors)
                foreach (var vendor in vendors)
                    Console.WriteLine((string)vendor?["title"]);
        }
    }
}
