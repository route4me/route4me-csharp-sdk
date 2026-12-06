using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads one automatic-territories job status response.</summary>
        public void ReadAutomaticTerritoriesJobStatus(string jobId)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var status = manager.GetAutomaticTerritoriesJobStatus(jobId, out var error);
            if (error != null || status == null)
            {
                Console.Error.WriteLine("Could not read the automatic territories job status.");
                return;
            }

            Console.WriteLine($"Automatic territories job status request returned HTTP {(int)status.StatusCode}.");
        }

        /// <summary>Reads the result of an automatic-territories job by its ID.</summary>
        public void ReadAutomaticTerritoriesJobResult(string jobId)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var result = manager.GetAutomaticTerritoriesJobResult(jobId, out var error);
            if (error != null || result == null)
            {
                Console.Error.WriteLine("Could not read the automatic territories job result.");
                return;
            }

            Console.WriteLine("Received the automatic territories job result.");
        }
    }
}
