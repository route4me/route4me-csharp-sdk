using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleOrderExampleTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SendsThePublishedBodyAndReadsTheOrder(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new OrderTransport(HttpStatusCode.OK))
                {
                    var order = transport.Manager.ExecuteVehicleOrder(GetParameters(37.25, -122.5), out var error);

                    Assert.Null(error);
                    Assert.Equal((int?)42, order.OrderId);
                    Assert.Equal("fixture-vehicle", order.VehicleId);
                    AssertRequest(transport, 37.25, -122.5);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void KeepsExplicitZeroCoordinates()
        {
            using (var transport = new OrderTransport(HttpStatusCode.OK))
            {
                Assert.NotNull(transport.Manager.ExecuteVehicleOrder(GetParameters(0, 0), out var error));
                Assert.Null(error);
                AssertRequest(transport, 0, 0);
            }
        }

        [Fact]
        public void ContinuesToReadLegacyResponsePropertyNames()
        {
            using (var transport = new OrderTransport(HttpStatusCode.OK, "{\"VehicleId\":\"fixture-vehicle\",\"OrderId\":43}"))
            {
                var order = transport.Manager.ExecuteVehicleOrder(GetParameters(37.25, -122.5), out var error);
                Assert.Null(error);
                Assert.Equal("fixture-vehicle", order.VehicleId);
                Assert.Equal((int?)43, order.OrderId);
                AssertRequest(transport, 37.25, -122.5);
            }
        }

        [Theory]
        [InlineData(404)]
        [InlineData(406)]
        [InlineData(500)]
        public void ReportsAnUnsuccessfulOrderRequest(int status)
        {
            using (var transport = new OrderTransport((HttpStatusCode)status))
            {
                Assert.Null(transport.Manager.ExecuteVehicleOrder(GetParameters(37.25, -122.5), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertRequest(transport, 37.25, -122.5);
            }
        }

        private static VehicleOrderParameters GetParameters(double latitude, double longitude)
        {
            return new VehicleOrderParameters
            {
                VehicleId = "fixture-vehicle",
                Latitude = latitude,
                Longitude = longitude
            };
        }

        private static void AssertRequest(OrderTransport transport, double latitude, double longitude)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("wh.route4me.com", transport.RequestUri.Host);
            Assert.Equal("/modules/api/v5.0/vehicles/execute", transport.RequestUri.AbsolutePath);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("application/json", transport.ContentType);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            var data = JObject.Parse(transport.Body);
            Assert.Equal(3, data.Count);
            Assert.Equal("fixture-vehicle", data["vehicle_id"].Value<string>());
            Assert.Equal(latitude, data["lat"].Value<double>());
            Assert.Equal(longitude, data["lng"].Value<double>());
        }

        private sealed class OrderTransport : HttpMessageHandler
        {
            private readonly HttpStatusCode status;
            private readonly string responseBody;
            private readonly HttpClient client;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string ContentType { get; private set; }
            internal string Body { get; private set; }

            internal OrderTransport(HttpStatusCode status, string responseBody = null)
            {
                this.status = status;
                this.responseBody = responseBody ??
                    (status == HttpStatusCode.OK ? "{\"vehicle_id\":\"fixture-vehicle\",\"order_id\":42}" : "{}");
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline-vehicle-order-example.invalid"));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);

                return new HttpResponseMessage(status)
                {
                    Content = status == HttpStatusCode.OK
                        ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(responseBody)))
                        : new StringContent(responseBody, Encoding.UTF8, "application/json")
                };
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
