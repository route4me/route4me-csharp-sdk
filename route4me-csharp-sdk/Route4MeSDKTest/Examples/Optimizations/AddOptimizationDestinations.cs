using System;
using Route4MeSDK.DataTypes;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Add a stop to an existing optimization and print the returned destination IDs.</summary>
        public void AddOptimizationDestinations(string optimizationProblemId, string address,
            double latitude, double longitude)
        {
            var route4Me = new Route4MeManager(ActualApiKey);
            var destinations = new[]
            {
                new Address { AddressString = address, Latitude = latitude, Longitude = longitude }
            };

            var destinationIds = route4Me.AddOptimizationDestinations(optimizationProblemId, destinations, out var error);
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            if (destinationIds == null || destinationIds.Length == 0)
            {
                Console.WriteLine("No destination IDs were returned.");
                return;
            }

            foreach (var destinationId in destinationIds)
                Console.WriteLine(destinationId?.ToString() ?? "Destination ID unavailable.");
        }
    }
}
