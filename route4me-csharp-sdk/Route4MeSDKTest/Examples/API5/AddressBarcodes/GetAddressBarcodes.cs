using System;
using Route4MeSDK.QueryTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Print one page of barcode scans for an existing route destination.</summary>
        public void GetAddressBarcodes(string routeId, int routeDestinationId, string cursor)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeDestinationId < 1)
            {
                Console.WriteLine("Supply an existing route ID and a positive route destination ID.");
                return;
            }

            var manager = new Route4MeManagerV5(ActualApiKey);
            var parameters = new GetAddressBarcodesParameters
            {
                RouteId = routeId,
                RouteDestinationId = routeDestinationId,
                Limit = 10,
                Cursor = string.IsNullOrEmpty(cursor) ? null : cursor
            };
            var response = manager.GetAddressBarcodes(parameters, out var error);
            if (error != null)
            {
                if (error.Messages == null || error.Messages.Count == 0)
                    Console.Error.WriteLine("The barcode request failed.");
                else
                    foreach (var message in error.Messages)
                        Console.Error.WriteLine(string.Join(", ", message.Value));
                return;
            }

            if (response == null)
            {
                Console.WriteLine("The API returned no barcode response.");
                return;
            }

            Console.WriteLine($"Status: {response.Status}");
            if (response.Data == null || response.Data.Length == 0)
                Console.WriteLine("No barcode scans were returned.");
            else
                foreach (var scan in response.Data)
                    if (scan != null)
                        Console.WriteLine($"Barcode: {scan.Barcode}; type: {scan.ScanType}; scanned at: {scan.ScannedAt}");

            Console.WriteLine(string.IsNullOrEmpty(response.NextPageData)
                ? "No next-page cursor was returned."
                : $"Next-page cursor: {response.NextPageData}");
        }
    }
}
