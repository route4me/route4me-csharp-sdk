using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DepotSimulationTests
    {
        private const string FixtureKey = "synthetic +/?&#雪";
        private const string DepotCsv = "id,name\r\n1,North\r\n";
        private const string LocationCsv = "id,name\r\n2,Fixture 北\r\n";
        private const string Acknowledgment = "{\"result\":{\"job\":\"0007\",\"when\":\"2030-01-02T03:04:05Z\"," +
            "\"future\":[null,0,false,{},[]]},\"metadata\":{\"total\":9007199254740993}}";

        [Fact]
        public void PostsOnlyThePublishedDottedFormAndPreservesTheWholeAcknowledgment()
        {
            var options = new DepotSimulationOptions
            {
                Fuel = "0.00300", Miles = "0009", WorkDays = "05", CostPerVehiclePerHour = "18.0",
                CostPerDriverPerHour = "09.000", LaborPeakSeason = "0.25", Hours = "08", Drivers = "2",
                AverageTime = "0", PeakSeasonStart = "05-01", PeakSeasonStop = "09-30",
                VehicleCostPerTimePeriod = "37.50", DepartureDay = "02", DepartureTime = "08:00",
                Name = "  Synthetic 北  "
            };
            var form = new Dictionary<string, string>
            {
                ["simulation.api_key"] = FixtureKey,
                ["simulation.fuel"] = "0.00300",
                ["simulation.miles"] = "0009",
                ["simulation.work_days"] = "05",
                ["simulation.cost_per_vehicle_per_hour"] = "18.0",
                ["simulation.cost_per_driver_per_hour"] = "09.000",
                ["simulation.labor_peak_season"] = "0.25",
                ["simulation.hours"] = "08",
                ["simulation.drivers"] = "2",
                ["simulation.avg_time"] = "0",
                ["simulation.peak_season_start"] = "05-01",
                ["simulation.peak_season_stop"] = "09-30",
                ["simulation.vehicle_cost_per_time_period"] = "37.50",
                ["simulation.departure_day"] = "02",
                ["simulation.departure_time"] = "08:00",
                ["simulation.name"] = "  Synthetic 北  "
            };
            using (var depots = Csv(DepotCsv, "omit"))
            using (var locations = Csv(LocationCsv, "prefix"))
            using (var transport = new SimulationTransport(Acknowledgment, 201))
            {
                transport.OnRequest = () =>
                {
                    Assert.Equal(4, depots.Position);
                    Assert.Equal(6, locations.Position);
                };
                var response = Submit(transport, depots, locations, out var error, options);

                Assert.Empty(error);
                Assert.Equal("0007", response["result"]["job"].Value<string>());
                Assert.Equal(JTokenType.String, response["result"]["when"].Type);
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,0,false,{},[]]"), response["result"]["future"]));
                Assert.Equal(9007199254740993L, response["metadata"]["total"].Value<long>());
                AssertWire(transport);
                Assert.Equal(form.Count, transport.Fields.Count);
                foreach (var field in form) Assert.Equal(field.Value, transport.Fields[field.Key]);
                AssertCsv(transport);
                Assert.Equal(4, depots.Position);
                Assert.Equal(6, locations.Position);
                Assert.True(depots.CanRead);
                Assert.True(locations.CanRead);
                Assert.Equal("omit" + DepotCsv, Encoding.UTF8.GetString(depots.ToArray()));
                Assert.Equal("prefix" + LocationCsv, Encoding.UTF8.GetString(locations.ToArray()));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LeavesUnspecifiedSettingsOutAndSendsExplicitEmptyText(bool sendEmpty)
        {
            using (var depots = Csv(DepotCsv))
            using (var locations = Csv(LocationCsv))
            using (var transport = new SimulationTransport(Acknowledgment))
            {
                var options = sendEmpty ? new DepotSimulationOptions { Name = "" } : null;
                Assert.NotNull(Submit(transport, depots, locations, out var error, options));

                Assert.Empty(error);
                AssertWire(transport);
                AssertCsv(transport);
                Assert.Equal(sendEmpty ? 2 : 1, transport.Fields.Count);
                if (sendEmpty) Assert.Equal("", transport.Fields["simulation.name"]);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("..")]
        [InlineData("dir/stops.csv")]
        [InlineData("dir\\stops.csv")]
        [InlineData("bad\".csv")]
        [InlineData("bad\r\n.csv")]
        public void RejectsInvalidFilenamesBeforeReadingOrSending(string fileName)
        {
            using (var depots = new UnreadableProbe())
            using (var locations = Csv(LocationCsv))
            using (var transport = new SimulationTransport(null))
            {
                var result = transport.Manager.CreateDepotSimulation(new DepotSimulationCsv("depots.csv", depots),
                    new DepotSimulationCsv(fileName, locations), out var error);

                Assert.Null(result);
                Assert.Equal("Both depot simulation CSV inputs require a basename and a readable, seekable stream.", error);
                Assert.Equal(0, transport.Sends);
                Assert.Equal(0, depots.ReadAttempts);
                Assert.True(locations.CanRead);
            }
        }

        [Theory]
        [InlineData("missing")]
        [InlineData("disposed")]
        [InlineData("nonseekable")]
        public void RejectsUnsupportedStreamsBeforeReadingEitherFile(string type)
        {
            using (var depots = new UnreadableProbe())
            using (var locations = type == "missing" ? null : new UnreadableProbe(seekable: type != "nonseekable"))
            using (var transport = new SimulationTransport(null))
            {
                if (type == "disposed") locations.Dispose();
                var result = Submit(transport, depots, locations, out var error);

                Assert.Null(result);
                Assert.Equal("Both depot simulation CSV inputs require a basename and a readable, seekable stream.", error);
                Assert.Equal(0, transport.Sends);
                Assert.Equal(0, depots.ReadAttempts);
                if (locations != null) Assert.Equal(0, locations.ReadAttempts);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAnApiKeyBeforeReadingEitherFile(string key)
        {
            using (var depots = new UnreadableProbe())
            using (var locations = new UnreadableProbe())
            using (var transport = new SimulationTransport(null, key: key))
            {
                Assert.Null(Submit(transport, depots, locations, out var error));

                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Sends);
                Assert.Equal(0, depots.ReadAttempts);
                Assert.Equal(0, locations.ReadAttempts);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RestoresBothStreamPositionsAndSendsNothingAfterAReadFailure(bool failFirst)
        {
            using (var broken = new UnreadableProbe())
            using (var good = Csv(DepotCsv, "prefix"))
            using (var transport = new SimulationTransport(null))
            {
                broken.Position = 1;
                Assert.Null(Submit(transport, failFirst ? broken : good, failFirst ? good : broken, out var error));

                Assert.Equal("Depot simulation request failed.", error);
                Assert.Equal(0, transport.Sends);
                Assert.Equal(1, broken.ReadAttempts);
                Assert.Equal(1, broken.Position);
                Assert.Equal(6, good.Position);
                Assert.True(broken.CanRead);
                Assert.True(good.CanRead);
            }
        }

        [Theory]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(400)]
        [InlineData(422)]
        [InlineData(500)]
        public void ReportsFixedStatusErrorsWithoutFollowingLocationsOrRepeating(int status)
        {
            using (var depots = Csv(DepotCsv))
            using (var locations = Csv(LocationCsv))
            using (var transport = new SimulationTransport("synthetic private response", status))
            {
                Assert.Null(Submit(transport, depots, locations, out var error));

                Assert.Equal("Depot simulation request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                AssertWire(transport);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("42")]
        [InlineData("{\"synthetic private response\":")]
        public void SanitizesMalformedOrNonObjectReceipts(string json)
        {
            using (var depots = Csv(DepotCsv))
            using (var locations = Csv(LocationCsv))
            using (var transport = new SimulationTransport(json, 201))
            {
                Assert.Null(Submit(transport, depots, locations, out var error));

                Assert.Equal("Depot simulation response was not a JSON object.", error);
                AssertWire(transport);
            }
        }

        [Theory]
        [InlineData("", 200)]
        [InlineData("null", 201)]
        [InlineData(null, 204)]
        public void EmptySuccessDoesNotInventAnAcknowledgment(string json, int status)
        {
            using (var depots = Csv(DepotCsv))
            using (var locations = Csv(LocationCsv))
            using (var transport = new SimulationTransport(json, status))
            {
                Assert.Null(Submit(transport, depots, locations, out var error));

                Assert.Empty(error);
                AssertWire(transport);
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ReturnsFixedTransportErrorsWithoutRepeating(string failure, string suffix)
        {
            using (var depots = Csv(DepotCsv, "one"))
            using (var locations = Csv(LocationCsv, "two"))
            using (var transport = new SimulationTransport(null, failure: failure))
            {
                Assert.Null(Submit(transport, depots, locations, out var error));

                Assert.Equal("Depot simulation request " + suffix, error);
                AssertWire(transport);
                Assert.Equal(3, depots.Position);
                Assert.Equal(3, locations.Position);
            }
        }

        private static MemoryStream Csv(string value, string prefix = "")
        {
            return new MemoryStream(Encoding.UTF8.GetBytes(prefix + value)) { Position = prefix.Length };
        }

        private static JObject Submit(SimulationTransport transport, Stream depots, Stream locations,
            out string error, DepotSimulationOptions options = null)
        {
            return transport.Manager.CreateDepotSimulation(new DepotSimulationCsv("depots.csv", depots),
                new DepotSimulationCsv("locations.csv", locations), out error, options);
        }

        private static void AssertWire(SimulationTransport transport)
        {
            Assert.Equal(1, transport.Sends);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https://apps.route4me.com/depots/api/v0.1/optimization/", transport.Uri.AbsoluteUri);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.False(transport.HasAccept);
            Assert.True(transport.HasCancellationToken);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.Equal(FixtureKey, transport.Fields["simulation.api_key"]);
            Assert.Equal("multipart/form-data", transport.MediaType);
            Assert.False(string.IsNullOrEmpty(transport.Boundary));
            Assert.Contains("--" + transport.Boundary + "--", transport.SerializedForm);
        }

        private static void AssertCsv(SimulationTransport transport)
        {
            Assert.Equal(2, transport.Files.Count);
            var depots = transport.Files["simulation.depots"];
            var locations = transport.Files["simulation.locations"];
            Assert.Equal("depots.csv", depots.Item1);
            Assert.Equal("locations.csv", locations.Item1);
            Assert.Equal(Encoding.UTF8.GetBytes(DepotCsv), depots.Item2);
            Assert.Equal(Encoding.UTF8.GetBytes(LocationCsv), locations.Item2);
        }

        private sealed class UnreadableProbe : MemoryStream
        {
            private readonly bool _seekable;
            internal UnreadableProbe(bool seekable = true) : base(new byte[3])
            {
                _seekable = seekable;
            }

            internal int ReadAttempts { get; private set; }
            public override bool CanSeek => _seekable && base.CanSeek;

            public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            {
                ReadAttempts++;
                Position++;
                return Task.FromException(new IOException("synthetic fixture read failure"));
            }
        }

        private sealed class SimulationTransport : HttpMessageHandler
        {
            private readonly string _response;
            private readonly int _status;
            private readonly string _failure;

            internal SimulationTransport(string response, int status = 200, string key = FixtureKey, string failure = null)
            {
                _response = response;
                _status = status;
                _failure = failure;
                Client = new HttpClient(this, disposeHandler: false) { Timeout = TimeSpan.FromMinutes(30) };
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: null, depotJobClientOverride: Client);
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasAccept { get; private set; }
            internal bool HasCancellationToken { get; private set; }
            internal string MediaType { get; private set; }
            internal string Boundary { get; private set; }
            internal string SerializedForm { get; private set; }
            internal Action OnRequest { get; set; }
            internal Dictionary<string, string> Fields { get; } = new Dictionary<string, string>();
            internal Dictionary<string, Tuple<string, byte[]>> Files { get; } =
                new Dictionary<string, Tuple<string, byte[]>>();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasAccept = request.Headers.Accept.Count != 0;
                HasCancellationToken = cancellationToken.CanBeCanceled;
                OnRequest?.Invoke();

                var multipart = (MultipartFormDataContent)request.Content;
                MediaType = multipart.Headers.ContentType.MediaType;
                Boundary = multipart.Headers.ContentType.Parameters.Single(p => p.Name == "boundary").Value.Trim('"');
                SerializedForm = Encoding.UTF8.GetString(await multipart.ReadAsByteArrayAsync().ConfigureAwait(false));
                foreach (var part in multipart)
                {
                    var disposition = part.Headers.ContentDisposition;
                    if (disposition.DispositionType != "form-data")
                        throw new InvalidOperationException("Unexpected multipart part.");
                    var name = disposition.Name.Trim('"');
                    if (disposition.FileName == null)
                        Fields.Add(name, await part.ReadAsStringAsync().ConfigureAwait(false));
                    else
                        Files.Add(name, Tuple.Create(disposition.FileName.Trim('"'),
                            await part.ReadAsByteArrayAsync().ConfigureAwait(false)));
                }

                if (_failure == "network") throw new HttpRequestException("synthetic private details");
                if (_failure == "timeout") throw new OperationCanceledException("synthetic private details");
                var response = new HttpResponseMessage((HttpStatusCode)_status);
                if (_response != null) response.Content = new StringContent(_response);
                if (_status == 302 || _status == 307) response.Headers.Location = new Uri("https://example.invalid/");
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) Client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
