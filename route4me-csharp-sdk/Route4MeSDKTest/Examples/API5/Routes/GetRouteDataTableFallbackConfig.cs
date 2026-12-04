namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Read the fallback route datatable configuration and print its available capabilities.</summary>
        public void GetRouteDataTableFallbackConfig()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var configuration = manager.GetRouteDataTableFallbackConfig(out var error);
            PrintRouteDataTableConfiguration(configuration, error);
        }
    }
}
