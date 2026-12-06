using System;
using System.IO;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Submits the supplied depot and location CSV streams for one simulation.</summary>
        public void SubmitDepotSimulation(Stream depotCsv, string depotFileName, Stream locationCsv,
            string locationFileName, DepotSimulationOptions options = null)
        {
            var depots = new DepotSimulationCsv(depotFileName, depotCsv);
            var locations = new DepotSimulationCsv(locationFileName, locationCsv);
            var acknowledgment = new Route4MeManager(ActualApiKey).CreateDepotSimulation(depots, locations,
                out var error, options);
            if (!string.IsNullOrEmpty(error))
                Console.Error.WriteLine(error);
            else
                Console.WriteLine(acknowledgment == null ? "The response was empty." : "Received the simulation acknowledgment.");
        }
    }
}
