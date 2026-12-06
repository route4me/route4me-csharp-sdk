using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads one OA depot and lists depots for a member using the supplied OA key.</summary>
        public void ReadOaDepots(string oaApiKey, string depotId, string memberId, string algorithmId = null)
        {
            var manager = new Route4MeManager(oaApiKey);
            var depot = manager.GetOaDepot(depotId, out var depotError);
            if (!string.IsNullOrEmpty(depotError))
                Console.Error.WriteLine(depotError);
            else if (depot?["data"] is JObject)
                Console.WriteLine("Depot received.");

            var list = manager.GetOaDepots(memberId, out var listError, algorithmId);
            if (!string.IsNullOrEmpty(listError))
                Console.Error.WriteLine(listError);
            else if (list?["data"] is JArray depots)
                Console.WriteLine($"Depots received: {depots.Count}");
        }
    }
}
