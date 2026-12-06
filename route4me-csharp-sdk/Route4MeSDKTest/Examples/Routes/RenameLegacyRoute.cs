using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Renames an existing route using the legacy route action.</summary>
        public void RenameLegacyRoute(string routeId, string newName)
        {
            var manager = new Route4MeManager(ActualApiKey);
            var result = manager.RenameRoute(routeId, newName, out var error);

            if (!string.IsNullOrEmpty(error))
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine((bool?)result?["success"] == true
                ? "Route renamed."
                : "The API did not confirm the rename.");
        }
    }
}
