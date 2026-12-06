using System;
using System.Globalization;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    /// <summary>Lists production V5 connections matching an explicitly supplied environment token.</summary>
    /// <remarks>Supply ROUTE4ME_API_KEY and ROUTE4ME_TELEMATICS_CONNECTION_TOKEN through the environment.
    /// No credential arguments are accepted. Connection fields and raw errors are never printed.</remarks>
    internal static class ProductionTelematicsConnectionExample
    {
        internal const string Command = "v5-telematics-connection";
        private const string Usage = "Usage: " + Command + " [--help]";

        internal static int Run(string[] args)
        {
            if (args.Length == 2 && args[1] == "--help")
            {
                Console.WriteLine(Usage);
                return 0;
            }
            if (args.Length != 1)
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }

            try
            {
                var apiKey = Environment.GetEnvironmentVariable("ROUTE4ME_API_KEY");
                if (string.IsNullOrWhiteSpace(apiKey))
                {
                    Console.Error.WriteLine("Set ROUTE4ME_API_KEY before running this example.");
                    return 2;
                }
                var token = Environment.GetEnvironmentVariable("ROUTE4ME_TELEMATICS_CONNECTION_TOKEN");
                if (string.IsNullOrWhiteSpace(token))
                {
                    Console.Error.WriteLine("Set ROUTE4ME_TELEMATICS_CONNECTION_TOKEN before running this example.");
                    return 2;
                }

                var manager = new Route4MeManagerV5(apiKey);
                var rows = manager.ListTelematicsConnections(new TelematicsConnectionListParameters
                {
                    ConnectionToken = token
                }, out var error);
                if (error != null || rows == null)
                {
                    Console.Error.WriteLine("Could not read the production telematics connection list.");
                    return 1;
                }

                Console.WriteLine("Telematics connections returned: " +
                    rows.Length.ToString(CultureInfo.InvariantCulture) + ".");
                return 0;
            }
            catch (Exception)
            {
                Console.Error.WriteLine("Could not read the production telematics connection list.");
                return 1;
            }
        }
    }
}
