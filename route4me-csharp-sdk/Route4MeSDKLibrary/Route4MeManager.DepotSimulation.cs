using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string DepotSimulationPath = "/depots/api/v0.1/optimization/";

        /// <summary>Submits one CSV-based depot optimization simulation.</summary>
        /// <param name="depots">The depot CSV filename and caller-owned stream.</param>
        /// <param name="locations">The location CSV filename and caller-owned stream.</param>
        /// <param name="errorString">An empty string on HTTP success, or a fixed error description.</param>
        /// <param name="options">Optional simulation form settings. Null values are omitted.</param>
        /// <returns>The complete JSON acknowledgment, or null on failure or an empty response.</returns>
        /// <remarks>
        /// Both readable, seekable streams remain open and their positions are restored before submission.
        /// Acknowledgments can include result.job. This call does not poll the job.
        /// </remarks>
        public JObject CreateDepotSimulation(DepotSimulationCsv depots, DepotSimulationCsv locations,
            out string errorString, DepotSimulationOptions options = null)
        {
            try
            {
                if (!IsDepotSimulationCsv(depots) || !IsDepotSimulationCsv(locations))
                {
                    errorString = "Both depot simulation CSV inputs require a basename and a readable, seekable stream.";
                    return null;
                }

                if (string.IsNullOrEmpty(_mApiKey))
                {
                    errorString = "A Route4Me API key is required.";
                    return null;
                }

                var reply = Task.Run(() => SubmitDepotSimulationAsync(depots, locations, options))
                    .GetAwaiter().GetResult();
                errorString = reply.Item2;
                return reply.Item1;
            }
            catch (OperationCanceledException)
            {
                errorString = "Depot simulation request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = "Depot simulation request failed.";
                return null;
            }
        }

        private static bool IsDepotSimulationCsv(DepotSimulationCsv upload)
        {
            var fileName = upload?.FileName;
            return !string.IsNullOrWhiteSpace(fileName) && fileName != "." && fileName != ".." &&
                fileName.IndexOfAny(new[] { '/', '\\', '"', '\r', '\n', '\0' }) < 0 &&
                upload.Content != null && upload.Content.CanRead && upload.Content.CanSeek;
        }

        private async Task<Tuple<JObject, string>> SubmitDepotSimulationAsync(DepotSimulationCsv depots,
            DepotSimulationCsv locations, DepotSimulationOptions options)
        {
            var client = _depotJobClientOverride ?? DepotJobClient.Value;
            using (var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
            using (var form = new MultipartFormDataContent())
            {
                AddDepotSimulationValue(form, "simulation.api_key", _mApiKey);
                if (options != null)
                {
                    AddDepotSimulationValue(form, "simulation.fuel", options.Fuel);
                    AddDepotSimulationValue(form, "simulation.miles", options.Miles);
                    AddDepotSimulationValue(form, "simulation.work_days", options.WorkDays);
                    AddDepotSimulationValue(form, "simulation.cost_per_vehicle_per_hour", options.CostPerVehiclePerHour);
                    AddDepotSimulationValue(form, "simulation.cost_per_driver_per_hour", options.CostPerDriverPerHour);
                    AddDepotSimulationValue(form, "simulation.labor_peak_season", options.LaborPeakSeason);
                    AddDepotSimulationValue(form, "simulation.hours", options.Hours);
                    AddDepotSimulationValue(form, "simulation.drivers", options.Drivers);
                    AddDepotSimulationValue(form, "simulation.avg_time", options.AverageTime);
                    AddDepotSimulationValue(form, "simulation.peak_season_start", options.PeakSeasonStart);
                    AddDepotSimulationValue(form, "simulation.peak_season_stop", options.PeakSeasonStop);
                    AddDepotSimulationValue(form, "simulation.vehicle_cost_per_time_period", options.VehicleCostPerTimePeriod);
                    AddDepotSimulationValue(form, "simulation.departure_day", options.DepartureDay);
                    AddDepotSimulationValue(form, "simulation.departure_time", options.DepartureTime);
                    AddDepotSimulationValue(form, "simulation.name", options.Name);
                }

                using (var depotContent = await BufferDepotSimulationCsvAsync(depots.Content, deadline.Token)
                    .ConfigureAwait(false))
                using (var locationContent = await BufferDepotSimulationCsvAsync(locations.Content, deadline.Token)
                    .ConfigureAwait(false))
                using (var request = new HttpRequestMessage(HttpMethod.Post, DepotJobHost + DepotSimulationPath))
                {
                    AddDepotSimulationFile(form, "simulation.depots", depots.FileName, depotContent);
                    AddDepotSimulationFile(form, "simulation.locations", locations.FileName, locationContent);
                    request.Content = form;
                    using (var response = await client.SendAsync(request, deadline.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                            return Tuple.Create<JObject, string>(null,
                                "Depot simulation request failed (HTTP " + status + ").");
                        }

                        var json = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        try
                        {
                            var result = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                            {
                                DateParseHandling = DateParseHandling.None,
                                FloatParseHandling = FloatParseHandling.Decimal
                            });
                            return Tuple.Create(result, string.Empty);
                        }
                        catch (JsonException)
                        {
                            return Tuple.Create<JObject, string>(null, "Depot simulation response was not a JSON object.");
                        }
                    }
                }
            }
        }

        private static async Task<MemoryStream> BufferDepotSimulationCsvAsync(Stream source, CancellationToken cancellationToken)
        {
            var position = source.Position;
            var buffer = new MemoryStream();
            try
            {
                try
                {
                    await source.CopyToAsync(buffer, 81920, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    source.Position = position;
                }

                buffer.Position = 0;
                return buffer;
            }
            catch
            {
                buffer.Dispose();
                throw;
            }
        }

        private static void AddDepotSimulationValue(MultipartFormDataContent form, string name, string value)
        {
            if (value != null) form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(value)), name);
        }

        private static void AddDepotSimulationFile(MultipartFormDataContent form, string name, string fileName, Stream source)
        {
            var content = new StreamContent(source);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(content, name, fileName);
        }
    }
}
