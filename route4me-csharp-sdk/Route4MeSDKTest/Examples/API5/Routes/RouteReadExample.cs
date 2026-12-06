using System;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    internal static class RouteReadExample
    {
        internal static int Run(string[] args)
        {
            const string usage = "Usage: v5-route-reads page|fallback|fallback-page|datatable|fallback-datatable";
            if (args.Length == 2 && args[1] == "--help")
            {
                Console.WriteLine(usage);
                return 0;
            }
            if (args.Length != 2)
            {
                Console.Error.WriteLine(usage);
                return 2;
            }

            var mode = args[1];
            if (mode != "page" && mode != "fallback" && mode != "fallback-page" &&
                mode != "datatable" && mode != "fallback-datatable")
            {
                Console.Error.WriteLine(usage);
                return 2;
            }

            var apiKey = Environment.GetEnvironmentVariable("ROUTE4ME_API_KEY");
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                Console.Error.WriteLine("Set ROUTE4ME_API_KEY before running the route read example.");
                return 2;
            }

            var manager = new Route4MeManagerV5(apiKey);
            var page = new RouteParametersQuery { Page = 1, PerPage = 10 };
            var datatable = new RouteFilterParameters { Page = 1, PerPage = 10, Timezone = "UTC" };
            ResultResponse error;
            DataObjectRoute[] routes;
            switch (mode)
            {
                case "page":
                    routes = manager.GetAllRoutesWithPagination(page, out error);
                    break;
                case "fallback":
                    var window = new RouteParametersQuery { Offset = 0, Limit = 10 };
                    routes = manager.GetRouteListWithoutElasticSearch(window, out error);
                    break;
                case "fallback-page":
                    routes = manager.GetPaginatedRouteListWithoutElasticSearch(page, out error);
                    break;
                case "datatable":
                    routes = manager.GetRouteDatatableWithElasticSearch(datatable, out error);
                    break;
                default:
                    routes = manager.GetRouteDataTableWithoutElasticSearch(datatable, out error);
                    break;
            }

            if (error != null || routes == null)
            {
                Console.Error.WriteLine("Could not read the requested routes.");
                return 1;
            }

            Console.WriteLine($"Routes returned: {routes.Length}");
            return 0;
        }
    }
}
