using System;
using System.Globalization;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK.Examples
{
    internal static class LegacyTelematicsConnectionMutationExample
    {
        internal const string Command = "legacy-telematics-connection-mutation";
        private const string Usage = "Usage: " + Command +
            " create|update VENDOR_ID true|false, or " + Command + " delete --confirm";

        internal static int Run(string[] args)
        {
            if (args.Length == 2 && args[1] == "--help")
            {
                Console.WriteLine(Usage);
                return 0;
            }

            var action = args.Length > 1 ? args[1] : null;
            var isDelete = action == "delete";
            long vendorId = 0;
            var hasValidArguments = isDelete
                ? args.Length == 3 && args[2] == "--confirm"
                : TryReadWriteArguments(args, action, out vendorId);
            if (!hasValidArguments)
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }

            try
            {
                var apiToken = Environment.GetEnvironmentVariable("ROUTE4ME_TELEMATICS_API_TOKEN");
                if (string.IsNullOrWhiteSpace(apiToken))
                {
                    Console.Error.WriteLine("Set ROUTE4ME_TELEMATICS_API_TOKEN before running this example.");
                    return 2;
                }

                var connectionToken = action == "create" ? null :
                    Environment.GetEnvironmentVariable("ROUTE4ME_TELEMATICS_CONNECTION_TOKEN");
                if (action != "create" && string.IsNullOrWhiteSpace(connectionToken))
                {
                    Console.Error.WriteLine("Set ROUTE4ME_TELEMATICS_CONNECTION_TOKEN to the intended connection.");
                    return 2;
                }

                var manager = new Route4MeManager(apiKey: null);
                string error;
                if (isDelete)
                {
                    manager.DeleteLegacyTelematicsConnection(apiToken, connectionToken, out error);
                }
                else
                {
                    var options = new LegacyTelematicsConnectionJsonOptions(vendorId)
                    {
                        Name = Environment.GetEnvironmentVariable("ROUTE4ME_TELEMATICS_CONNECTION_NAME"),
                        UserName = Environment.GetEnvironmentVariable("ROUTE4ME_TELEMATICS_VENDOR_USERNAME"),
                        Password = Environment.GetEnvironmentVariable("ROUTE4ME_TELEMATICS_VENDOR_PASSWORD"),
                        ValidateRemoteCredentials = args[3]
                    };
                    if (string.IsNullOrWhiteSpace(options.Name) || string.IsNullOrWhiteSpace(options.UserName) ||
                        string.IsNullOrWhiteSpace(options.Password))
                    {
                        Console.Error.WriteLine("Set the connection name and vendor credentials in the environment.");
                        return 2;
                    }

                    if (action == "create")
                        manager.CreateLegacyTelematicsConnectionJson(apiToken, options, out error);
                    else
                        manager.UpdateLegacyTelematicsConnectionJson(apiToken, connectionToken, options, out error);
                }

                if (string.IsNullOrEmpty(error))
                {
                    Console.WriteLine("Legacy telematics connection request acknowledged.");
                    return 0;
                }
            }
            catch (Exception)
            {
                // Keep credentials, transport diagnostics and the response out of the console output.
            }

            Console.Error.WriteLine("Legacy telematics connection request failed.");
            return 1;
        }

        private static bool TryReadWriteArguments(string[] args, string action, out long vendorId)
        {
            vendorId = 0;
            return (action == "create" || action == "update") && args.Length == 4 &&
                long.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out vendorId) &&
                vendorId > 0 && (args[3] == "true" || args[3] == "false");
        }
    }
}
