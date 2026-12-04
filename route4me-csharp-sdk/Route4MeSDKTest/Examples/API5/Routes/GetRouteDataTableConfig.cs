using System;
using Route4MeSDK.DataTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Read the route datatable configuration and print its available capabilities.</summary>
        public void GetRouteDataTableConfig()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var configuration = manager.GetRouteDataTableConfig(out var error);
            PrintRouteDataTableConfiguration(configuration, error);
        }

        private static void PrintRouteDataTableConfiguration(RouteDataTableConfigResponse configuration,
            ResultResponse error)
        {
            if (error != null)
            {
                Console.Error.WriteLine("Could not read the route datatable configuration.");
                return;
            }

            if (configuration == null)
            {
                Console.WriteLine("No route datatable configuration was returned.");
                return;
            }

            var capabilities = configuration.ApiCapabilities;
            Console.WriteLine($"Sortable fields returned: {capabilities?.SortableFields?.Length ?? 0}");
            Console.WriteLine($"Filterable fields returned: {capabilities?.FilterableFields?.Length ?? 0}");
            Console.WriteLine($"Multi-sorting enabled: {capabilities?.MultiSortingEnabled?.ToString() ?? "not provided"}");
            Console.WriteLine($"Search enabled: {capabilities?.Search?.ToString() ?? "not provided"}");
            Console.WriteLine($"Simple pagination: {configuration.ApiPreferences?.SimplePagination?.ToString() ?? "not provided"}");
        }
    }
}
