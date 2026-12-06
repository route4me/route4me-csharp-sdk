using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Submits a location export using the supplied JSON filters and export options.</summary>
        public void SubmitLocationExportV5(string requestJson)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var acknowledgment = manager.ExportLocations(JObject.Parse(requestJson), out var error);
            if (acknowledgment == null || error != null)
            {
                Console.Error.WriteLine("Could not submit the location export request.");
                return;
            }

            Console.WriteLine("Location export acknowledgment received (HTTP {0}, {1} body bytes).",
                (int)acknowledgment.StatusCode, acknowledgment.RawBody.Length);
        }
    }
}
