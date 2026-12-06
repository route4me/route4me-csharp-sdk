using System;
using System.Globalization;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK.Examples
{
    /// <summary>Explicitly registers the supplied test-account member for legacy telematics.</summary>
    /// <remarks>
    /// Supply ROUTE4ME_API_KEY through the environment and pass the intended member ID as the only argument.
    /// Although the published endpoint uses GET, this command performs registration.
    /// The returned token and raw SDK errors are never printed.
    /// </remarks>
    internal static class LegacyTelematicsRegistrationExample
    {
        internal static int Run(string[] args)
        {
            const string usage = "Usage: legacy-telematics-register-member MEMBER_ID";
            if (args.Length == 2 && args[1] == "--help")
            {
                Console.WriteLine(usage);
                return 0;
            }
            if (args.Length != 2 ||
                !uint.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var memberId) ||
                memberId == 0)
            {
                Console.Error.WriteLine(usage);
                return 2;
            }

            try
            {
                var apiKey = Environment.GetEnvironmentVariable("ROUTE4ME_API_KEY");
                if (string.IsNullOrWhiteSpace(apiKey))
                {
                    Console.Error.WriteLine("Set ROUTE4ME_API_KEY before running the registration example.");
                    return 2;
                }

                var manager = new Route4MeManager(apiKey: null);
                var parameters = new TelematicsVendorParameters { ApiKey = apiKey, MemberID = memberId };
                var response = manager.RegisterTelematicsMember(parameters, out var error);
                if (!string.IsNullOrEmpty(error) || response == null || string.IsNullOrWhiteSpace(response.ApiToken))
                {
                    Console.Error.WriteLine("Could not register the telematics member.");
                    return 1;
                }

                Console.WriteLine("Telematics registration response received.");
                return 0;
            }
            catch (Exception)
            {
                Console.Error.WriteLine("Could not register the telematics member.");
                return 1;
            }
        }
    }
}
