using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Saves an existing set of geocoded addresses from temporary storage.</summary>
        public void SaveGeocodedAddressesToDatabase(string temporaryOptimizationProblemId)
        {
            if (string.IsNullOrWhiteSpace(temporaryOptimizationProblemId) ||
                temporaryOptimizationProblemId == "00000000000000000000000000000000")
            {
                Console.WriteLine("Supply an existing temporary optimization ID containing the geocoded addresses you intend to save.");
                return;
            }

            var manager = new Route4MeManager(ActualApiKey);
            var saved = manager.SaveGeocodedAddressesToDatabase(temporaryOptimizationProblemId, out var error);
            if (!string.IsNullOrEmpty(error))
            {
                Console.WriteLine("The save-geocoded request failed.");
                return;
            }

            Console.WriteLine(saved
                ? "The server confirmed that the geocoded addresses were saved."
                : "The response did not confirm that the geocoded addresses were saved.");
        }
    }
}
