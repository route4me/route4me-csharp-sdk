using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Looks up a route by an asset query and reports whether the lookup succeeded.</summary>
        public void FindAssetRouteExample(string assetQuery)
        {
            var manager = new Route4MeManager(ActualApiKey);
            var response = manager.FindAssetRoute(assetQuery, out var error);
            if (response == null)
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine("Asset route lookup completed.");
        }
    }
}
