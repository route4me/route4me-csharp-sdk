using System;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Executes the order for a test vehicle at the supplied location.</summary>
        public void ExecuteVehicleOrder(string vehicleId, double latitude, double longitude)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var parameters = new VehicleOrderParameters
            {
                VehicleId = vehicleId,
                Latitude = latitude,
                Longitude = longitude
            };
            var order = manager.ExecuteVehicleOrder(parameters, out var error);

            if (error != null || order?.OrderId == null)
            {
                Console.Error.WriteLine("The vehicle order could not be confirmed.");
                return;
            }

            Console.WriteLine("Vehicle order executed.");
        }
    }
}
