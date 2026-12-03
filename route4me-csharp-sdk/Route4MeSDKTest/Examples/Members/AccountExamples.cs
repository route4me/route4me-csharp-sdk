using System;
using Route4MeSDK.DataTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Read the capabilities for the configured member API key.</summary>
        public void GetMemberCapabilities()
        {
            var manager = new Route4MeManager(ActualApiKey);
            var capabilities = manager.GetMemberCapabilities(ActualApiKey, out var error);
            if (capabilities == null)
            {
                Console.Error.WriteLine(string.IsNullOrEmpty(error) ? "No member capabilities were returned." : error);
                return;
            }

            Console.WriteLine($"Commercial membership: {capabilities.Commercial}");
            foreach (var module in capabilities.LicensedModules ?? Array.Empty<string>())
                Console.WriteLine(module);
        }

        /// <summary>Read the configured account profile and print the owner ID.</summary>
        public void GetAccountProfile()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var profile = manager.GetAccountProfile(out var error);
            if (profile == null)
            {
                PrintAccountExampleError(error, "No account profile was returned.");
                return;
            }

            Console.WriteLine($"Account owner ID: {profile.RootMemberId}");
        }

        /// <summary>Read the account owner's preferred distance unit.</summary>
        public void GetAccountPreferredUnit()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var unit = manager.GetAccountPreferedUnit(out var error);
            if (string.IsNullOrEmpty(unit))
            {
                PrintAccountExampleError(error, "No preferred unit was returned.");
                return;
            }

            Console.WriteLine($"Preferred distance unit: {unit}");
        }

        private static void PrintAccountExampleError(ResultResponse error, string fallback)
        {
            if (error?.Messages == null || error.Messages.Count == 0)
            {
                Console.Error.WriteLine(fallback);
                return;
            }

            foreach (var message in error.Messages)
                Console.Error.WriteLine(string.Join(", ", message.Value));
        }
    }
}
