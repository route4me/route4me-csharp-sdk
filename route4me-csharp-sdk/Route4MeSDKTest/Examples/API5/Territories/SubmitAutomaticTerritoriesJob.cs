using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Submits address points to the automatic-territories service.</summary>
        public void SubmitAutomaticTerritoriesJob(string addressesJson)
        {
            var addresses = JArray.Parse(addressesJson);
            var manager = new Route4MeManagerV5(ActualApiKey);
            var job = manager.CreateAutomaticTerritoriesJob(addresses, out var error);
            if (job == null || error != null)
            {
                Console.Error.WriteLine("Could not submit the automatic territories job.");
                return;
            }

            Console.WriteLine($"Automatic territories job submission returned HTTP {(int)job.StatusCode}.");
        }
    }
}
