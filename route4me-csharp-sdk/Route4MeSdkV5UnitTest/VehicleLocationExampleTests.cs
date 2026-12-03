using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleLocationExampleTests
    {
        private const string FirstVehicleId = "B97C3EEE6997A58B70C06E60EA0E5CF9";
        private const string SecondVehicleId = "A97C3EEE6997A58B70C06E60EA0E5CF9";

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExampleRequestPreservesEachVehicleIdAndReadsLocations(bool multipleVehicles)
        {
            var vehicleIds = multipleVehicles ? new[] { FirstVehicleId, SecondVehicleId } : new[] { FirstVehicleId };
            var parameters = CreateExampleParameters(vehicleIds);
            const string payload = "{\"data\":[{\"vehicle_id\":\"" + FirstVehicleId +
                "\",\"activity_timestamp\":4102444800,\"lat\":37.7749,\"lng\":-122.4194}]}";
            using (var transport = new ExampleTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetVehicleLocations(parameters, out var error);

                Assert.Null(error);
                var location = Assert.Single(response.Data);
                Assert.Equal(FirstVehicleId, location.VehicleId);
                Assert.Equal(4102444800L, location.ActivityTimestamp);
                Assert.Equal(37.7749, location.Latitude);
                Assert.Equal(-122.4194, location.Longitude);
                AssertRequest(transport, vehicleIds);
                Assert.Equal(vehicleIds, parameters.ParametersCollection.GetValues("vehicle_ids"));
            }
        }

        [Theory]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null}")]
        public void ExampleRequestHandlesNoLocations(string payload)
        {
            using (var transport = new ExampleTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetVehicleLocations(CreateExampleParameters(new[] { FirstVehicleId }), out var error);

                Assert.Null(error);
                Assert.NotNull(response);
                if (payload.Contains("[]")) Assert.Empty(response.Data);
                else Assert.Null(response.Data);
                AssertRequest(transport, new[] { FirstVehicleId });
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExampleRequestReturnsAnErrorForRequestFailures(bool transportFailure)
        {
            using (var transport = new ExampleTransport("{}", HttpStatusCode.NotAcceptable, transportFailure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetVehicleLocations(CreateExampleParameters(new[] { FirstVehicleId }), out var error);

                Assert.Null(response);
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.Contains(transportFailure ? "Fixture transport failed" : "406", message);
                AssertRequest(transport, new[] { FirstVehicleId });
            }
        }

        private static VehicleParameters CreateExampleParameters(string[] vehicleIds)
        {
            var parameters = new VehicleParameters();
            foreach (var vehicleId in vehicleIds)
                parameters.ParametersCollection.Add("vehicle_ids", vehicleId);
            return parameters;
        }

        private static void AssertRequest(ExampleTransport transport, string[] vehicleIds)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/vehicles/location", transport.RequestUri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HasBody);

            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("0", query["with_pagination"]);
            Assert.Equal(3, query.Count);
            Assert.Equal(vehicleIds, query.GetValues("vehicle_ids"));
            Assert.Equal(vehicleIds.Select(id => "vehicle_ids=" + id).ToArray(),
                transport.RequestUri.Query.TrimStart('?').Split('&').Where(value => value.StartsWith("vehicle_ids=")).ToArray());
        }

        private sealed class ExampleTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly bool transportFailure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int RequestCount;
            internal string Authority;
            internal Uri RequestUri;
            internal HttpMethod Method;
            internal bool HasBody;

            internal ExampleTransport(string payload, HttpStatusCode status = HttpStatusCode.OK, bool transportFailure = false)
            {
                this.payload = payload;
                this.status = status;
                this.transportFailure = transportFailure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-vehicle-location-example.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                if (transportFailure)
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                response = new HttpResponseMessage(status)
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
