using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists system algorithms using the supplied Operational Assessment API key.</summary>
        public void ListOaSystemAlgorithms(string oaApiKey)
        {
            var manager = new Route4MeManager(oaApiKey);
            var result = manager.GetOaSystemAlgorithms(out var error);
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            if (result?["data"] is JArray algorithms)
                foreach (var algorithm in algorithms)
                    Console.WriteLine((string)algorithm?["algo_name"]);
        }
    }
}
