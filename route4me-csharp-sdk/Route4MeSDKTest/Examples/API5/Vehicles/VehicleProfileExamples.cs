using System;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Create a vehicle profile and print its ID and name.</summary>
        public void CreateVehicleProfile(string profileName)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var profile = manager.CreateVehicleProfile(new VehicleProfile { Name = profileName }, out var error);
            PrintVehicleProfile(profile, error);
        }

        /// <summary>Read an existing vehicle profile by ID.</summary>
        public void GetVehicleProfileById(int profileId)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var profile = manager.GetVehicleProfileById(
                new VehicleProfileParameters { VehicleProfileId = profileId }, out var error);
            PrintVehicleProfile(profile, error);
        }

        /// <summary>Delete a vehicle profile by ID.</summary>
        public void DeleteVehicleProfile(int profileId)
        {
            var manager = new Route4MeManagerV5(ActualApiKey);
            var result = manager.DeleteVehicleProfile(
                new VehicleProfileParameters { VehicleProfileId = profileId }, out var error);
            if (error != null)
            {
                PrintVehicleProfile(null, error);
                return;
            }

            if (result == null)
            {
                Console.Error.WriteLine($"The API returned no deletion confirmation for vehicle profile {profileId}.");
                return;
            }

            Console.WriteLine($"Deleted vehicle profile {profileId}.");
        }

        private static void PrintVehicleProfile(VehicleProfile profile, ResultResponse error)
        {
            if (profile != null)
            {
                Console.WriteLine($"Vehicle profile {profile.VehicleProfileId} — {profile.Name}");
                return;
            }

            if (error?.Messages == null || error.Messages.Count == 0)
            {
                Console.Error.WriteLine("The API returned no vehicle profile.");
                return;
            }

            foreach (var message in error.Messages)
                Console.Error.WriteLine(string.Join(", ", message.Value));
        }
    }
}
