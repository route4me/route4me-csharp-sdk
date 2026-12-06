using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads the metadata for location export columns.</summary>
        public void GetLocationsExportColumnsV5()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var columns = manager.GetLocationsExportColumns(null, out var error);
            if (error != null || columns == null)
            {
                Console.Error.WriteLine("Could not read the location export columns.");
                return;
            }

            Console.WriteLine("Received the location export column metadata.");
        }
    }
}
