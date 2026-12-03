using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleLocationResponseTests
    {
        private const string VehicleId = "B97C3EEE6997A58B70C06E60EA0E5CF9";
        private const string DocumentedPayload = "{\"data\":[{\"vehicle_id\":\"" + VehicleId +
            "\",\"activity_timestamp\":4102444800,\"lat\":37.7749,\"lng\":-122.4194}]}";

        [Fact]
        public void ReadsDocumentedFieldsIncludingA64BitTimestamp()
        {
            using (var transport = new LocationTransport(DocumentedPayload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetVehicleLocations(CreateParameters(), out var error);
                Assert.Null(error);
                var location = Assert.Single(response.Data);
                Assert.Equal(VehicleId, location.VehicleId);
                Assert.Equal(4102444800L, location.ActivityTimestamp);
                Assert.Equal(37.7749, location.Latitude);
                Assert.Equal(-122.4194, location.Longitude);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(-90.0, -180.0)]
        [InlineData(0.0, 0.0)]
        [InlineData(90.0, 180.0)]
        public void PreservesZeroTimeAndCoordinateBoundaries(double latitude, double longitude)
        {
            var payload = new JObject
            {
                ["data"] = new JArray(new JObject
                {
                    ["vehicle_id"] = "", ["activity_timestamp"] = 0, ["lat"] = latitude, ["lng"] = longitude
                })
            }.ToString();
            using (var transport = new LocationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetVehicleLocations(CreateParameters(), out var error);
                Assert.Null(error);
                var location = Assert.Single(response.Data);
                Assert.Equal("", location.VehicleId);
                Assert.Equal(0L, location.ActivityTimestamp);
                Assert.Equal(latitude, location.Latitude);
                Assert.Equal(longitude, location.Longitude);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"data\":null}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":[null,{}, {\"vehicle_id\":null,\"activity_timestamp\":null,\"lat\":null,\"lng\":null}]}")]
        public void PreservesNullArraysRowsAndMissingValues(string payload)
        {
            using (var transport = new LocationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetVehicleLocations(CreateParameters(), out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(response);
                else if (payload.Contains("[]")) Assert.Empty(response.Data);
                else if (payload.Contains("[null"))
                {
                    Assert.Equal(3, response.Data.Length);
                    Assert.Null(response.Data[0]);
                    foreach (var location in new[] { response.Data[1], response.Data[2] })
                    {
                        Assert.NotNull(location);
                        Assert.Null(location.VehicleId);
                        Assert.Null(location.ActivityTimestamp);
                        Assert.Null(location.Latitude);
                        Assert.Null(location.Longitude);
                    }
                }
                else Assert.Null(response.Data);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void RetainsThePropertyNamesReadByThePreviousPublicModel()
        {
            const string payload = "{\"data\":[{\"VehicleId\":\"older-row\",\"ActivityTimestamp\":4102444800," +
                "\"Latitude\":37.7749,\"Longitude\":-122.4194}]}";
            VehicleLocationResponse previous;
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                previous = stream.ReadObject<VehicleLocationResponse>();
            var previousLocation = Assert.Single(previous.Data);
            Assert.Equal("older-row", previousLocation.VehicleId);
            Assert.Equal(4102444800L, previousLocation.ActivityTimestamp);
            using (var transport = new LocationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetVehicleLocations(CreateParameters(), out var error);
                Assert.Null(error);
                var location = Assert.Single(response.Data);
                Assert.Equal(previousLocation.VehicleId, location.VehicleId);
                Assert.Equal(previousLocation.ActivityTimestamp, location.ActivityTimestamp);
                Assert.Equal(previousLocation.Latitude, location.Latitude);
                Assert.Equal(previousLocation.Longitude, location.Longitude);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DocumentedFieldsTakePrecedenceIncludingExplicitNull(bool legacyFirst)
        {
            const string documented = "\"vehicle_id\":null,\"activity_timestamp\":0,\"lat\":null,\"lng\":0";
            const string legacy = "\"VehicleId\":\"old\",\"ActivityTimestamp\":4102444800,\"Latitude\":12,\"Longitude\":13";
            var payload = "{\"data\":[{" + (legacyFirst ? legacy + "," + documented : documented + "," + legacy) + "}]}";
            using (var transport = new LocationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var location = Assert.Single(manager.GetVehicleLocations(CreateParameters(), out var error).Data);
                Assert.Null(error);
                Assert.Null(location.VehicleId);
                Assert.Equal(0L, location.ActivityTimestamp);
                Assert.Null(location.Latitude);
                Assert.Equal(0.0, location.Longitude);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReturnedObjectsKeepThePublicModelsStandaloneSerialization(bool useNewtonsoft)
        {
            var manuallyCreated = new VehicleLocationResponse
            {
                Data = new[] { new VehicleLocationItem
                {
                    VehicleId = VehicleId, ActivityTimestamp = 4102444800L, Latitude = 37.7749, Longitude = -122.4194
                } }
            };
            using (var transport = new LocationTransport(DocumentedPayload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetVehicleLocations(CreateParameters(), out var error);
                Assert.Null(error);
                var expected = useNewtonsoft
                    ? R4MeUtils.SerializeObjectToJson(manuallyCreated, true)
                    : R4MeUtils.SerializeObjectToJson(manuallyCreated);
                var actual = useNewtonsoft
                    ? R4MeUtils.SerializeObjectToJson(response, true)
                    : R4MeUtils.SerializeObjectToJson(response);
                Assert.True(JToken.DeepEquals(JToken.Parse(expected), JToken.Parse(actual)));
            }
        }

        [Fact]
        public void PublicModelSerializationAttributesRemainUnchanged()
        {
            Assert.Empty(typeof(VehicleLocationItem).GetCustomAttributes(typeof(DataContractAttribute), false));
            var properties = new[] { "VehicleId", "ActivityTimestamp", "Latitude", "Longitude" };
            var wireNames = new[] { "vehicle_id", "activity_timestamp", "lat", "lng" };
            for (var index = 0; index < properties.Length; index++)
            {
                var attribute = typeof(VehicleLocationItem).GetProperty(properties[index]).GetCustomAttribute<DataMemberAttribute>();
                Assert.Equal(wireNames[index], attribute.Name);
                Assert.False(attribute.EmitDefaultValue);
            }
        }

        [Fact]
        public void KeepsExistingQueryConstructionAndCallerParameters()
        {
            var parameters = new VehicleParameters
            {
                WithPagination = true, Page = 2, PerPage = 5, VehicleLicensePlate = "Plate + café & 1",
                VehicleIDs = new[] { "body-only-id" }, VehicleId = "body-only-id"
            };
            parameters.ParametersCollection.Add("ids[]", "older + value");
            parameters.ParametersCollection.Add("vehicle_ids", VehicleId);
            parameters.ParametersCollection.Add("vehicle_ids", "A97C3EEE6997A58B70C06E60EA0E5CF9");
            var before = parameters.Serialize("fixture-key");
            using (var transport = new LocationTransport("{\"data\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Empty(manager.GetVehicleLocations(parameters, out var error).Data);
                Assert.Null(error);
                AssertRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(7, query.Count);
                Assert.Equal("1", query["with_pagination"]);
                Assert.Equal("2", query["page"]);
                Assert.Equal("5", query["perPage"]);
                Assert.Equal(parameters.VehicleLicensePlate, query["vehicle_license_plate"]);
                Assert.Equal("older + value", query["ids[]"]);
                Assert.Equal(new[] { VehicleId, "A97C3EEE6997A58B70C06E60EA0E5CF9" }, query.GetValues("vehicle_ids"));
                Assert.Null(query["ids"]);
                Assert.Null(query["vehicle_id"]);
                Assert.Equal(before, parameters.Serialize("fixture-key"));
                Assert.Equal(new[] { "body-only-id" }, parameters.VehicleIDs);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("invalid-json")]
        [InlineData("invalid-timestamp")]
        [InlineData("invalid-coordinate")]
        [InlineData("invalid-legacy-timestamp")]
        public void FailuresUseTheExistingErrorResponse(string failure)
        {
            var payload = failure == "invalid-json" ? "{" :
                failure == "invalid-timestamp" ? "{\"data\":[{\"activity_timestamp\":\"invalid\"}]}" :
                failure == "invalid-coordinate" ? "{\"data\":[{\"lat\":\"invalid\"}]}" :
                failure == "invalid-legacy-timestamp" ? "{\"data\":[{\"ActivityTimestamp\":\"invalid\"}]}" : "{}";
            using (var transport = new LocationTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetVehicleLocations(CreateParameters(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        private static VehicleParameters CreateParameters()
        {
            var parameters = new VehicleParameters();
            parameters.ParametersCollection.Add("vehicle_ids", VehicleId);
            return parameters;
        }

        private static void AssertRequest(LocationTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/vehicles/location", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
            Assert.False(transport.HasBody);
        }

        private sealed class LocationTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal bool HasBody;

            internal LocationTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-vehicle-location.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
