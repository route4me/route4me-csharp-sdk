using System;

namespace Route4MeSDK.Examples
{
    /// <summary>Reads one legacy V4 telematics connection by its token.</summary>
    /// <remarks>
    /// Set R4M_TELEMATICS_API_TOKEN to the member's telematics API token and
    /// R4M_TELEMATICS_CONNECTION_TOKEN to the connection token. Run
    /// <c>dotnet run --project route4me-csharp-sdk/Route4MeSDKTest -- legacy-telematics-connection</c>
    /// from the repository root.
    /// </remarks>
    internal static class LegacyTelematicsConnectionExample
    {
        internal static int Run()
        {
            var apiToken = Environment.GetEnvironmentVariable("R4M_TELEMATICS_API_TOKEN");
            var connectionToken = Environment.GetEnvironmentVariable("R4M_TELEMATICS_CONNECTION_TOKEN");
            if (string.IsNullOrWhiteSpace(apiToken) || string.IsNullOrWhiteSpace(connectionToken))
            {
                Console.Error.WriteLine("Set R4M_TELEMATICS_API_TOKEN and R4M_TELEMATICS_CONNECTION_TOKEN.");
                return 1;
            }

            var manager = new Route4MeManager(apiKey: null);
            var connection = manager.GetTelematicsConnection(apiToken, connectionToken, out var error);
            if (!string.IsNullOrEmpty(error) || connection == null)
            {
                Console.Error.WriteLine("Could not read the legacy telematics connection.");
                return 1;
            }

            Console.WriteLine("Telematics connection returned.");
            return 0;
        }
    }
}
