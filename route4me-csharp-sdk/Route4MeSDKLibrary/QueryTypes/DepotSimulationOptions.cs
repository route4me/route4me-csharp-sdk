using System.IO;

namespace Route4MeSDK.QueryTypes
{
    /// <summary>A caller-owned CSV stream and an explicit upload filename.</summary>
    public sealed class DepotSimulationCsv
    {
        public DepotSimulationCsv(string fileName, Stream content)
        {
            FileName = fileName;
            Content = content;
        }

        /// <summary>The basename to send with the upload.</summary>
        public string FileName { get; }

        /// <summary>A readable, seekable CSV stream. Reading starts at its current position.</summary>
        public Stream Content { get; }
    }

    /// <summary>Optional CSV-based depot simulation settings. Null values are omitted and text is sent unchanged.</summary>
    public sealed class DepotSimulationOptions
    {
        public string Fuel { get; set; }
        public string Miles { get; set; }
        public string WorkDays { get; set; }
        public string CostPerVehiclePerHour { get; set; }
        public string CostPerDriverPerHour { get; set; }
        public string LaborPeakSeason { get; set; }
        public string Hours { get; set; }
        public string Drivers { get; set; }
        public string AverageTime { get; set; }
        public string PeakSeasonStart { get; set; }
        public string PeakSeasonStop { get; set; }
        public string VehicleCostPerTimePeriod { get; set; }
        public string DepartureDay { get; set; }
        public string DepartureTime { get; set; }
        public string Name { get; set; }
    }
}
