using System;
using System.Globalization;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Saves one barcode scan to an existing test route destination.</summary>
        public void SaveAddressBarcodes(string routeId, int routeDestinationId, string barcode,
            double latitude, double longitude)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeDestinationId < 1 || string.IsNullOrWhiteSpace(barcode))
            {
                Console.WriteLine("Supply an existing test route ID, a positive destination ID from that route, and a barcode.");
                return;
            }

            if (double.IsNaN(latitude) || double.IsInfinity(latitude) || latitude < -90 || latitude > 90 ||
                double.IsNaN(longitude) || double.IsInfinity(longitude) || longitude < -180 || longitude > 180)
            {
                Console.WriteLine("Supply finite coordinates: latitude from -90 to 90 and longitude from -180 to 180.");
                return;
            }

            if (latitude == 0 || longitude == 0)
            {
                Console.WriteLine("This example requires nonzero coordinates because the SDK omits zero-valued coordinate fields.");
                return;
            }

            var scanTime = DateTimeOffset.UtcNow;
            var unixSeconds = scanTime.ToUnixTimeSeconds();
            var parameters = new SaveAddressBarcodesParameters
            {
                RouteId = routeId,
                RouteDestinationId = routeDestinationId,
                Barcodes = new[]
                {
                    new BarcodeDataRequest
                    {
                        Barcode = barcode,
                        ScanType = "QR-code",
                        Latitude = latitude,
                        Longitude = longitude,
                        TimestampDate = unixSeconds,
                        TimestampUtc = unixSeconds,
                        ScannedAt = scanTime.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    }
                }
            };
            var manager = new Route4MeManagerV5(ActualApiKey);
            var response = manager.SaveAddressBarcodes(parameters, out var error);
            if (error != null)
            {
                if (error.Messages == null || error.Messages.Count == 0)
                    Console.Error.WriteLine("The barcode save request failed.");
                else
                    foreach (var message in error.Messages)
                        Console.Error.WriteLine(message.Value == null
                            ? "The barcode save request failed."
                            : string.Join(", ", message.Value));
                return;
            }

            if (response == null)
            {
                Console.WriteLine("The API returned no barcode save response.");
                return;
            }

            Console.WriteLine(response.status
                ? "The API confirmed that the barcode was saved."
                : "The API returned status=false; the barcode save was not confirmed.");
        }
    }
}
