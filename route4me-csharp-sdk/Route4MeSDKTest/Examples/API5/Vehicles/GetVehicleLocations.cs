using System;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Print the latest known locations of existing vehicles.</summary>
        public void GetVehicleLocations(string[] vehicleIds)
        {
            if (vehicleIds == null || vehicleIds.Length == 0 ||
                Array.Exists(vehicleIds, string.IsNullOrWhiteSpace))
            {
                Console.WriteLine("Supply at least one nonempty vehicle ID.");
                return;
            }

            var route4Me = new Route4MeManagerV5(ActualApiKey);
            var parameters = new VehicleParameters();
            // The documented array query uses one vehicle_ids key per vehicle.
            foreach (var vehicleId in vehicleIds)
                parameters.ParametersCollection.Add("vehicle_ids", vehicleId);

            var locations = route4Me.GetVehicleLocations(parameters, out var error);
            if (error != null)
            {
                Console.WriteLine("GetVehicleLocations failed.");
                if (error.Messages != null)
                    foreach (var message in error.Messages)
                        Console.WriteLine($"{message.Key}: {string.Join(", ", message.Value ?? Array.Empty<string>())}");
                return;
            }

            if (locations?.Data == null || locations.Data.Length == 0)
            {
                Console.WriteLine("No vehicle locations were returned.");
                return;
            }

            foreach (var location in locations.Data)
            {
                if (location == null) continue;
                Console.WriteLine($"Vehicle: {location.VehicleId}");
                Console.WriteLine($"Latitude: {location.Latitude}; longitude: {location.Longitude}");
                Console.WriteLine($"Activity timestamp (Unix seconds): {location.ActivityTimestamp}");
            }
        }
    }
}
