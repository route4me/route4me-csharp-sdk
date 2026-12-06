using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists one page of facilities with a status filter and sorts them by alias.</summary>
        public void ListFacilitiesV5()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var options = new FacilityListOptions
            {
                Page = 1,
                PerPage = 10,
                Status = 1,
                OrderBy = new Dictionary<string, string> { ["facility_alias"] = "asc" }
            };
            var response = manager.GetFacilities(options, out var error);
            if (error != null || !(response?["data"] is JArray facilities))
            {
                Console.Error.WriteLine("Could not list facilities.");
                return;
            }

            foreach (var facility in facilities)
                Console.WriteLine($"{facility["facility_id"]}: {facility["facility_alias"]}");
        }
    }
}
