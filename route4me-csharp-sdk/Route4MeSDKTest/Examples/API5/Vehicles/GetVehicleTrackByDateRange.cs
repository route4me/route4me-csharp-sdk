using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads a test vehicle's track and prints the number of points returned.</summary>
        public void GetVehicleTrackByDateRange(long vehicleId, DateTime startDate, DateTime endDate)
        {
            if (vehicleId <= 0)
            {
                Console.WriteLine("Supply the numeric ID for an existing vehicle track.");
                return;
            }

            var manager = new Route4MeManagerV5(ActualApiKey);
            var track = manager.GetVehicleTrackByDate(vehicleId, startDate, endDate, out var error);
            if (error != null)
            {
                Console.Error.WriteLine("The vehicle track request failed.");
                return;
            }

            var points = track?["data"] as JArray;
            Console.WriteLine($"Track points returned: {points?.Count ?? 0}");
        }
    }
}
