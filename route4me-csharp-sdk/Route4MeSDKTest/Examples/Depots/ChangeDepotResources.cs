using System;
using Route4MeSDK.DataTypes;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Deletes the explicitly supplied depot job.</summary>
        public void DeleteDepotJob(string jobId)
        {
            var result = new Route4MeManager(ActualApiKey).DeleteDepotJob(jobId, out var error);
            WriteDepotMutationReceipt(result, error);
        }

        /// <summary>Updates the fuel cost of the specified depot job.</summary>
        public void UpdateDepotJobFuelCost(string jobId, string fuelCostPerGallon)
        {
            var result = new Route4MeManager(ActualApiKey).UpdateDepotJob(jobId, out var error,
                fuelCostPerGallon: fuelCostPerGallon);
            WriteDepotMutationReceipt(result, error);
        }

        /// <summary>Updates the name and optional recurring fee of the specified depot.</summary>
        public void UpdateDepotNameAndFee(string depotId, string name, string recurringFee = null)
        {
            var result = new Route4MeManager(ActualApiKey).UpdateDepot(depotId, name, out var error,
                recurringFee: recurringFee);
            WriteDepotMutationReceipt(result, error);
        }

        private static void WriteDepotMutationReceipt(DepotMutationResponse result, string error)
        {
            if (result == null)
                Console.Error.WriteLine(error);
            else
                Console.WriteLine("Depot change accepted (HTTP {0}).", (int)result.StatusCode);
        }
    }
}
