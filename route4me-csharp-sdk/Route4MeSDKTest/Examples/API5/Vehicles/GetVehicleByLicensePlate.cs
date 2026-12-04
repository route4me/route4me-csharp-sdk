using System;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Looks up an existing vehicle by license plate without printing vehicle data.</summary>
        public void GetVehicleByLicensePlate(string licensePlate)
        {
            if (string.IsNullOrWhiteSpace(licensePlate) ||
                string.Equals(licensePlate, "REPLACE_WITH_LICENSE_PLATE", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Supply an existing vehicle license plate before running this lookup.");
                return;
            }

            var manager = new Route4MeManagerV5(ActualApiKey);
            var result = manager.GetVehicleByLicensePlate(new VehicleParameters
            {
                VehicleLicensePlate = licensePlate
            }, out var error);
            if (error != null)
            {
                Console.Error.WriteLine("The vehicle lookup failed.");
                return;
            }
            Console.WriteLine(result?.Data?.Vehicle == null ? "No vehicle was returned." : "A vehicle was returned.");
        }
    }
}
