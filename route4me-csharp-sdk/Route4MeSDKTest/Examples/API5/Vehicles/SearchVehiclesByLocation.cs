using System;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Searches existing vehicles from a supplied location and prints only the result count.</summary>
        public void SearchVehiclesByLocation(string[] vehicleIds, double latitude, double longitude)
        {
            if (vehicleIds == null || vehicleIds.Length == 0)
            {
                Console.WriteLine("Supply existing vehicle IDs before running this search.");
                return;
            }
            foreach (var id in vehicleIds)
                if (id == null || id.Length != 32 || !Guid.TryParseExact(id, "N", out _) ||
                    id == "00000000000000000000000000000000")
                {
                    Console.WriteLine("Replace placeholder IDs with existing 32-character hexadecimal vehicle IDs.");
                    return;
                }
            if (double.IsNaN(latitude) || double.IsInfinity(latitude) || latitude < -90 || latitude > 90 ||
                double.IsNaN(longitude) || double.IsInfinity(longitude) || longitude < -180 || longitude > 180)
            {
                Console.WriteLine("Supply a valid latitude and longitude for the search.");
                return;
            }

            var manager = new Route4MeManagerV5(ActualApiKey);
            var rows = manager.SearchVehiclesByLocation(new VehicleSearchParameters
            {
                VehicleIDs = vehicleIds, Latitude = latitude, Longitude = longitude
            }, out var error);
            if (error != null)
            {
                Console.Error.WriteLine("The vehicle search failed.");
                return;
            }
            Console.WriteLine(rows == null ? "The API returned no search result." : $"Returned vehicles: {rows.Length}");
        }
    }
}
