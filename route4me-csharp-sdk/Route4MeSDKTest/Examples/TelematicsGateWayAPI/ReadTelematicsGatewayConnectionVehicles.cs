using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists the vehicles linked to a legacy telematics gateway connection.</summary>
        public void ReadTelematicsGatewayConnectionVehicles(string telematicsApiToken, string connectionToken)
        {
            var manager = new Route4MeManager(apiKey: null);
            var vehicles = manager.GetTelematicsGatewayConnectionVehicles(telematicsApiToken, connectionToken,
                out var error);
            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine($"Linked telematics vehicles: {vehicles?.Count ?? 0}");
        }
    }
}
