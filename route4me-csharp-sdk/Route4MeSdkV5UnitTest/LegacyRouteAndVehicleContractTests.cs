using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteTimeShiftContractTests
    {
        private const long RouteDay = 20000L * 86400;

        [Theory]
        [InlineData(0, -1)]
        [InlineData(43200, 0)]
        [InlineData(86399, 2)]
        public void ShiftsDateAndTimeWhilePreservingNeighboringRouteData(int seconds, int collectionSize)
        {
            var offset = TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow);
            var configuredOffset = Environment.GetEnvironmentVariable("SDK_TEST_ROUTE_SHIFT_OFFSET_SECONDS");
            if (configuredOffset != null)
                Assert.Equal(int.Parse(configuredOffset, CultureInfo.InvariantCulture), (int)offset.TotalSeconds);

            var shiftedClock = DateTimeOffset.FromUnixTimeSeconds(RouteDay + seconds).ToOffset(offset);
            var expectedDay = new DateTimeOffset(shiftedClock.Date, TimeSpan.Zero).ToUnixTimeSeconds();
            var expectedSeconds = (int)shiftedClock.TimeOfDay.TotalSeconds;

            Address[] addresses = null;
            AddressNote[] notes = null;
            Direction[] directions = null;
            DirectionPathPoint[] path = null;
            if (collectionSize == 0)
            {
                addresses = Array.Empty<Address>();
                notes = Array.Empty<AddressNote>();
                directions = Array.Empty<Direction>();
                path = Array.Empty<DirectionPathPoint>();
            }
            else if (collectionSize > 0)
            {
                addresses = new[]
                {
                    new Address { RouteDestinationId = 42, SequenceNo = 1, Alias = "First synthetic stop" },
                    new Address { RouteDestinationId = 7, SequenceNo = 2, Alias = "Second synthetic stop" }
                };
                notes = new[] { new AddressNote { NoteId = 123, Contents = "Synthetic note" } };
                directions = new[] { new Direction() };
                path = new[] { new DirectionPathPoint { Lat = 40.25, Lng = -74.5 } };
            }

            var parameters = new RouteParameters
            {
                RouteDate = RouteDay,
                RouteTime = seconds,
                RouteName = "Synthetic route",
                AvoidanceZones = new[] { "fixture-zone" }
            };
            var zones = parameters.AvoidanceZones;
            var route = new DataObjectRoute
            {
                RouteId = "fixture-route",
                Parameters = parameters,
                Addresses = addresses,
                Notes = notes,
                Directions = directions,
                Path = path
            };
            var manager = new Route4MeManager("fixture-key",
                _ => throw new InvalidOperationException("Route time shifting must not use the HTTP transport."));

            var result = manager.ShiftRouteDateTimeByTz(route);

            Assert.Same(route, result);
            Assert.Same(parameters, result.Parameters);
            Assert.Equal<long?>(expectedDay, result.Parameters.RouteDate);
            Assert.Equal<int?>(expectedSeconds, result.Parameters.RouteTime);
            Assert.Equal("fixture-route", result.RouteId);
            Assert.Equal("Synthetic route", result.Parameters.RouteName);
            Assert.Same(zones, result.Parameters.AvoidanceZones);
            Assert.Equal("fixture-zone", Assert.Single(result.Parameters.AvoidanceZones));
            Assert.Same(addresses, result.Addresses);
            Assert.Same(notes, result.Notes);
            Assert.Same(directions, result.Directions);
            Assert.Same(path, result.Path);
            if (collectionSize > 0)
            {
                Assert.Collection(result.Addresses,
                    address =>
                    {
                        Assert.Equal<int?>(42, address.RouteDestinationId);
                        Assert.Equal<int?>(1, address.SequenceNo);
                        Assert.Equal("First synthetic stop", address.Alias);
                    },
                    address =>
                    {
                        Assert.Equal<int?>(7, address.RouteDestinationId);
                        Assert.Equal<int?>(2, address.SequenceNo);
                        Assert.Equal("Second synthetic stop", address.Alias);
                    });
                Assert.Equal("Synthetic note", Assert.Single(result.Notes).Contents);
                Assert.Single(result.Directions);
                var point = Assert.Single(result.Path);
                Assert.Equal(40.25, point.Lat);
                Assert.Equal(-74.5, point.Lng);
            }
        }
    }

    public class LegacyRouteAndVehicleRequestTests
    {
        private const string Key = "fixture-key";
        private const string RouteId = "fixture route +&雪";
        private const string RouteAuthority = "https://api.route4me.com";
        private const string FleetAuthority = "https://wh.route4me.com";
        private const string ResequencePath = "/api.v3/route/reoptimize_2.php";
        private const string FleetPath = "/modules/api/v5.0/vehicles";
        private const string OrderedDestinationIds = "42,7,93";

        [Theory]
        [InlineData("1", "Distance")]
        [InlineData("0", "timeWithTraffic")]
        public void ResequenceSendsOneLegacyGetAndLeavesCallerDestinationOrderUntouched(string disableOptimization,
            string optimize)
        {
            var parameters = ResequenceParameters(disableOptimization, optimize);
            using (var transport = new OfflineGetTransport(RouteAuthority,
                "{\"status\":true,\"additional_receipt_field\":\"synthetic\"}"))
            {
                var manager = new Route4MeManager(Key, transport.Acquire);
#pragma warning disable CS0618
                Assert.True(manager.ResequenceReoptimizeRoute(parameters, out var error));
#pragma warning restore CS0618
                Assert.Empty(error);
                transport.AssertRequest(ResequencePath, new Dictionary<string, string>
                {
                    ["route_id"] = RouteId,
                    ["disable_optimization"] = disableOptimization,
                    ["optimize"] = optimize
                });
                Assert.Equal(4, parameters.Count);
                Assert.Equal(RouteId, parameters["route_id"]);
                Assert.Equal(disableOptimization, parameters["disable_optimization"]);
                Assert.Equal(optimize, parameters["optimize"]);
                Assert.Equal(OrderedDestinationIds, parameters["route_destination_ids"]);
            }
        }

        [Theory]
        [InlineData(200, "{\"status\":false}", false)]
        [InlineData(200, "null", false)]
        [InlineData(200, "", true)]
        [InlineData(503, "{\"status\":true}", true)]
        public void ResequenceReturnsFalseForUnsuccessfulOrMissingAcknowledgments(int status, string payload,
            bool expectError)
        {
            using (var transport = new OfflineGetTransport(RouteAuthority, payload, status))
            {
                var manager = new Route4MeManager(Key, transport.Acquire);
#pragma warning disable CS0618
                Assert.False(manager.ResequenceReoptimizeRoute(ResequenceParameters("1", "Distance"), out var error));
#pragma warning restore CS0618
                if (expectError)
                    Assert.False(string.IsNullOrWhiteSpace(error));
                else
                    Assert.Empty(error);
                transport.AssertRequest(ResequencePath, new Dictionary<string, string>
                {
                    ["route_id"] = RouteId,
                    ["disable_optimization"] = "1",
                    ["optimize"] = "Distance"
                });
            }
        }

        [Fact]
        public void LegacyFleetListSendsSuppliedPageAndFilterAndKeepsResponseOrder()
        {
            const string plate = "fixture plate +&雪";
            const string payload = "[{\"vehicle_id\":\"fixture-2\",\"vehicle_alias\":\"Synthetic two\"," +
                "\"vehicle_license_plate\":\"" + plate + "\",\"is_deleted\":false}," +
                "{\"vehicle_id\":\"fixture-1\",\"vehicle_alias\":\"Synthetic one\",\"is_deleted\":true}]";
            using (var transport = new OfflineGetTransport(FleetAuthority, payload))
            {
                var parameters = new VehicleParameters
                {
                    WithPagination = true,
                    Page = 2,
                    PerPage = 25,
                    VehicleLicensePlate = plate
                };
                var manager = new Route4MeManagerV5(Key, transport.Acquire);
                var vehicles = manager.GetPaginatedVehiclesList(parameters, out var error);

                Assert.Null(error);
                Assert.Collection(vehicles,
                    vehicle =>
                    {
                        Assert.Equal("fixture-2", vehicle.VehicleId);
                        Assert.Equal("Synthetic two", vehicle.VehicleAlias);
                        Assert.Equal(plate, vehicle.VehicleLicensePlate);
                        Assert.Equal<bool?>(false, vehicle.IsDeleted);
                    },
                    vehicle =>
                    {
                        Assert.Equal("fixture-1", vehicle.VehicleId);
                        Assert.Equal("Synthetic one", vehicle.VehicleAlias);
                        Assert.Equal<bool?>(true, vehicle.IsDeleted);
                    });
                transport.AssertRequest(FleetPath, new Dictionary<string, string>
                {
                    ["with_pagination"] = "1",
                    ["page"] = "2",
                    ["perPage"] = "25",
                    ["vehicle_license_plate"] = plate
                });
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LegacyFleetListPreservesDefaultAndExplicitZeroPaginationForEmptyPages(bool explicitZero)
        {
            using (var transport = new OfflineGetTransport(FleetAuthority, "[]"))
            {
                var parameters = new VehicleParameters();
                var query = new Dictionary<string, string> { ["with_pagination"] = "0" };
                if (explicitZero)
                {
                    parameters.Page = 0;
                    parameters.PerPage = 0;
                    query["page"] = "0";
                    query["perPage"] = "0";
                }
                var manager = new Route4MeManagerV5(Key, transport.Acquire);
                var vehicles = manager.GetPaginatedVehiclesList(parameters, out var error);

                Assert.Null(error);
                Assert.Empty(vehicles);
                transport.AssertRequest(FleetPath, query);
            }
        }

        [Fact]
        public void LegacyFleetListUsesItsExistingErrorChannelForHttpFailure()
        {
            using (var transport = new OfflineGetTransport(FleetAuthority, "[]", 503))
            {
                var manager = new Route4MeManagerV5(Key, transport.Acquire);
                var vehicles = manager.GetPaginatedVehiclesList(new VehicleParameters(), out var error);

                Assert.Null(vehicles);
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                transport.AssertRequest(FleetPath, new Dictionary<string, string> { ["with_pagination"] = "0" });
            }
        }

        private static Dictionary<string, string> ResequenceParameters(string disableOptimization, string optimize)
        {
            return new Dictionary<string, string>
            {
                ["route_id"] = RouteId,
                ["disable_optimization"] = disableOptimization,
                ["optimize"] = optimize,
                // The obsolete entry point only forwards its three documented inputs.
                ["route_destination_ids"] = OrderedDestinationIds
            };
        }

        private sealed class OfflineGetTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string authority;
            private readonly byte[] payload;
            private readonly HttpStatusCode status;
            private HttpResponseMessage response;
            private Uri uri;
            private HttpMethod method;
            private bool hasBody;
            private bool hasAuthorization;
            private int requests;
            private int acquisitions;

            internal OfflineGetTransport(string authority, string payload, int status = 200)
            {
                this.authority = authority;
                this.payload = Encoding.UTF8.GetBytes(payload);
                this.status = (HttpStatusCode)status;
                client = new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri(authority) };
            }

            internal HttpClientHolder Acquire(string requestedAuthority)
            {
                acquisitions++;
                Assert.Equal(authority, requestedAuthority);
                return new HttpClientHolder(client, "offline-legacy-route-fleet-contracts.invalid");
            }

            internal void AssertRequest(string path, IReadOnlyDictionary<string, string> expected)
            {
                Assert.Equal(1, acquisitions);
                Assert.Equal(1, requests);
                Assert.Equal(HttpMethod.Get, method);
                Assert.Equal(authority, uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal(path, uri.AbsolutePath);
                Assert.Empty(uri.Fragment);
                Assert.False(hasBody);
                Assert.False(hasAuthorization);
                var query = HttpUtility.ParseQueryString(uri.Query, Encoding.UTF8);
                Assert.Equal(expected.Count + 1, query.Count);
                Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
                foreach (var parameter in expected)
                    Assert.Equal(parameter.Value, Assert.Single(query.GetValues(parameter.Key)));
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                requests++;
                uri = request.RequestUri;
                method = request.Method;
                hasBody = request.Content != null;
                hasAuthorization = request.Headers.Authorization != null;
                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(payload, writable: false))
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
