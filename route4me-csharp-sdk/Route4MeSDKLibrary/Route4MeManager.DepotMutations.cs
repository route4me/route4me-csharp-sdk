using System;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Route4MeSDK.DataTypes;
using Route4MeSDKLibrary;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string DepotJobMutationPath = "/depots/api/v0.1/job/";
        private const string DepotMutationPath = "/depots/api/v0.1/depot/";
        private const string DepotTerritoryCreateHost = "https://route4me.com";
        private const string DepotTerritoryCreatePath = "/depot.php/territory/api/v1.0/territory/";
        private static readonly Lazy<HttpClient> DepotTerritoryCreateClient = new Lazy<HttpClient>(() =>
        {
            var client = HttpClientHolderManager.CreateHttpClient(DepotTerritoryCreateHost,
                allowAutoRedirect: false, useCookies: false);
            client.DefaultRequestHeaders.Accept.Clear();
            return client;
        });

        /// <summary>Submits a depot territory creation request to the legacy depot service.</summary>
        /// <param name="vendors">The caller-supplied text for the required vendors form field.</param>
        /// <param name="errorString">An empty string on HTTP success, or a fixed error description.</param>
        /// <param name="stores">The caller-supplied text for the stores field, or null to omit the field.</param>
        /// <returns>The HTTP receipt with the original response bytes, or null on failure.</returns>
        public DepotMutationResponse CreateDepotTerritory(string vendors, out string errorString, string stores = null)
        {
            if (string.IsNullOrWhiteSpace(vendors))
            {
                errorString = "Depot territory vendors are required.";
                return null;
            }

            if (string.IsNullOrEmpty(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return CompleteAsyncRequest(() => CreateDepotTerritoryAsync(vendors, stores), out errorString);
        }

        private async Task<Tuple<DepotMutationResponse, string>> CreateDepotTerritoryAsync(string vendors, string stores)
        {
            const string operation = "Depot territory creation";
            try
            {
                var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
                var endpoint = DepotTerritoryCreateHost + DepotTerritoryCreatePath + query.Serialize();
                var client = _depotJobClientOverride ?? DepotTerritoryCreateClient.Value;
                using (var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
                using (var request = new HttpRequestMessage(HttpMethod.Post, endpoint))
                {
                    var form = new MultipartFormDataContent();
                    request.Content = form;
                    AddDepotMutationFormField(form, "vendors", vendors);
                    if (stores != null) AddDepotMutationFormField(form, "stores", stores);

                    using (var response = await client.SendAsync(request, deadline.Token).ConfigureAwait(false))
                        return await ReadDepotMutationReceiptAsync(response, operation).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<DepotMutationResponse, string>(null, operation + " request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<DepotMutationResponse, string>(null, operation + " request failed.");
            }
        }

        /// <summary>Deletes the specified depot job.</summary>
        /// <param name="jobId">The unescaped job ID, including any leading zeros.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The HTTP receipt, or null on failure.</returns>
        public DepotMutationResponse DeleteDepotJob(string jobId, out string errorString)
        {
            return SendDepotMutation(HttpMethod.Delete, DepotJobsPath, jobId, "Depot job deletion", null,
                out errorString);
        }

        /// <summary>Updates the supplied settings for the specified depot job.</summary>
        /// <param name="jobId">The unescaped job ID, including any leading zeros.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <param name="fuelCostPerGallon">Fuel cost as decimal text, or null to omit it.</param>
        /// <param name="annualInflation">Annual inflation as decimal text, or null to omit it.</param>
        /// <param name="milesPerGallon">Miles per gallon as decimal text, or null to omit it.</param>
        /// <returns>The HTTP receipt, or null on failure.</returns>
        public DepotMutationResponse UpdateDepotJob(string jobId, out string errorString,
            string fuelCostPerGallon = null, string annualInflation = null, string milesPerGallon = null)
        {
            var fields = new[]
            {
                ("fuel_cost_per_gallon", fuelCostPerGallon),
                ("annual_inflation", annualInflation),
                ("miles_per_gallon", milesPerGallon)
            };
            return SendDepotMutation(HttpMethod.Put, DepotJobMutationPath, jobId, "Depot job update", fields,
                out errorString);
        }

        /// <summary>Updates the name and supplied cost settings for the specified depot.</summary>
        /// <param name="depotId">The unescaped depot ID, including any leading zeros.</param>
        /// <param name="name">The required nonempty depot name.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <param name="costPerDriverPerHour">Driver cost as decimal text, or null to omit it.</param>
        /// <param name="costPerVehiclePerHour">Vehicle cost as decimal text, or null to omit it.</param>
        /// <param name="onetimeFee">One-time fee as decimal text, or null to omit it.</param>
        /// <param name="recurringFee">Recurring fee as decimal text, or null to omit it.</param>
        /// <returns>The HTTP receipt, or null on failure.</returns>
        public DepotMutationResponse UpdateDepot(string depotId, string name, out string errorString,
            string costPerDriverPerHour = null, string costPerVehiclePerHour = null, string onetimeFee = null,
            string recurringFee = null)
        {
            if (string.IsNullOrEmpty(name))
            {
                errorString = "A depot name is required.";
                return null;
            }

            var fields = new[]
            {
                ("name", name),
                ("cost_per_driver_per_hour", costPerDriverPerHour),
                ("cost_per_vehicle_per_hour", costPerVehiclePerHour),
                ("onetime_fee", onetimeFee),
                ("recurring_fee", recurringFee)
            };
            return SendDepotMutation(HttpMethod.Put, DepotMutationPath, depotId, "Depot update", fields,
                out errorString);
        }

        private DepotMutationResponse SendDepotMutation(HttpMethod method, string path, string id, string operation,
            (string Name, string Value)[] fields, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(id) || id == "." || id == "..")
            {
                errorString = "A depot resource ID other than a dot segment is required.";
                return null;
            }

            if (string.IsNullOrEmpty(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return CompleteAsyncRequest(() => SendDepotMutationAsync(method, path, id, operation, fields),
                out errorString);
        }

        private async Task<Tuple<DepotMutationResponse, string>> SendDepotMutationAsync(HttpMethod method, string path,
            string id, string operation, (string Name, string Value)[] fields)
        {
            try
            {
                var endpoint = DepotJobHost + path + Uri.EscapeDataString(id);
                if (method == HttpMethod.Delete)
                {
                    var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
                    endpoint += query.Serialize();
                }

                var client = _depotJobClientOverride ?? DepotJobClient.Value;
                using (var request = new HttpRequestMessage(method, endpoint))
                {
                    if (method == HttpMethod.Put)
                    {
                        var form = new MultipartFormDataContent();
                        request.Content = form;
                        AddDepotMutationFormField(form, "api_key", _mApiKey);
                        foreach (var field in fields)
                            if (field.Value != null)
                                AddDepotMutationFormField(form, field.Name, field.Value);
                    }

                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                        return await ReadDepotMutationReceiptAsync(response, operation).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<DepotMutationResponse, string>(null, operation + " request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<DepotMutationResponse, string>(null, operation + " request failed.");
            }
        }

        private static async Task<Tuple<DepotMutationResponse, string>> ReadDepotMutationReceiptAsync(
            HttpResponseMessage response, string operation)
        {
            if (!response.IsSuccessStatusCode)
                return Tuple.Create<DepotMutationResponse, string>(null, operation + " request failed (HTTP " +
                    ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

            var body = response.Content == null ? Array.Empty<byte>() :
                await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            return Tuple.Create(new DepotMutationResponse(response, body), string.Empty);
        }

        private static void AddDepotMutationFormField(MultipartFormDataContent form, string name, string value)
        {
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(value)), name);
        }
    }
}
