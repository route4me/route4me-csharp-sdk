using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists the available facility types.</summary>
        public void ListFacilityTypesV5()
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var types = manager.GetFacilityTypes(out var error);
            if (error != null || types == null)
            {
                Console.Error.WriteLine("Could not list facility types.");
                return;
            }

            Console.WriteLine($"Facility types returned: {types.Length}");
        }

        /// <summary>Gets a facility type by an ID returned by the list operation.</summary>
        public void ReadFacilityTypeV5(long facilityTypeId)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var type = manager.GetFacilityType(facilityTypeId, out var error);
            if (error != null || type == null)
            {
                Console.Error.WriteLine("Could not get the facility type.");
                return;
            }

            Console.WriteLine(type.Value<string>("facility_type_alias"));
        }
    }
}
