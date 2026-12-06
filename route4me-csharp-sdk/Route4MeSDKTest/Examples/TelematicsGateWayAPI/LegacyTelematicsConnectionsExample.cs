using System;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK.Examples
{
    /// <summary>Lists a member's legacy V4 telematics connections with that member's token.</summary>
    /// <remarks>
    /// Set R4M_TELEMATICS_API_TOKEN, then run
    /// <c>dotnet run --project route4me-csharp-sdk/Route4MeSDKTest -- legacy-telematics-connections</c>
    /// from the repository root.
    /// </remarks>
    internal static class LegacyTelematicsConnectionsExample
    {
        internal static int Run()
        {
            var apiToken = Environment.GetEnvironmentVariable("R4M_TELEMATICS_API_TOKEN");
            if (string.IsNullOrWhiteSpace(apiToken))
            {
                Console.Error.WriteLine("Set R4M_TELEMATICS_API_TOKEN to the member's telematics API token.");
                return 1;
            }

            var manager = new Route4MeManager(apiKey: null);
            var parameters = new TelematicsVendorParameters { ApiToken = apiToken };
            var connections = manager.GetTelematicsConnections(parameters, out var error);
            if (!string.IsNullOrEmpty(error) || connections == null)
            {
                Console.Error.WriteLine("Could not list legacy telematics connections.");
                return 1;
            }

            Console.WriteLine($"Telematics connections returned: {connections.Length}");
            return 0;
        }
    }
}
