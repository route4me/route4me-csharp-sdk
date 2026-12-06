using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyVehicleJsonUpdateTests
    {
        private const string VehicleId = "0123456789abcdef0123456789abcdef";
        private const string ApiKey = "fixture key%/?&+#雪";

        [Fact]
        public void RetainsAllExplicitFlagsAndFieldsInRequestAndReceipt()
        {
            const string payload = "{\"hwy_only\":false,\"long_combination_vehicle\":false," +
                "\"avoid_highways\":false,\"additional\":{\"count\":9007199254740993,\"optional\":null}}";
            const string receipt = "{\"hwy_only\":false,\"avoid_highways\":false,\"vehicle_alias\":\"Fixture van\"," +
                "\"extra\":{\"time\":\"2030-01-02T03:04:05Z\",\"value\":0.1234567890123456789012345678}}";
            using (var transport = new VehicleTransport(receipt))
            {
                var changes = JObject.Parse(payload);
                var result = transport.Manager.UpdateLegacyVehicleJson(VehicleId, changes, () => transport.Client,
                    out var error);

                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(JObject.Parse(payload), changes));
                Assert.True(JToken.DeepEquals(changes, JObject.Parse(transport.Body)));
                Assert.False((bool)result["hwy_only"]);
                Assert.False((bool)result["avoid_highways"]);
                Assert.Equal("Fixture van", (string)result["vehicle_alias"]);
                Assert.Equal(JTokenType.String, result["extra"]["time"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["extra"]["value"]);
                transport.AssertPublishedRequest(VehicleId);
            }
        }

        [Fact]
        public void EncodesAWholeVehicleIdAsOneSegmentAndAddsNoDefaults()
        {
            var id = new string('x', 25) + "/?&#% +";
            using (var transport = new VehicleTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateLegacyVehicleJson(id, new JObject(), () => transport.Client,
                    out var error));
                Assert.Empty(error);
                Assert.Equal("{}", transport.Body);
                transport.AssertPublishedRequest(id);
            }
        }

        [Fact]
        public void KeepsSuppliedStringAndBooleanRepresentationsDistinct()
        {
            using (var transport = new VehicleTransport("{}"))
            {
                var payload = new JObject { ["hwy_only"] = false, ["avoid_highways"] = "NO" };
                Assert.NotNull(transport.Manager.UpdateLegacyVehicleJson(VehicleId, payload, () => transport.Client,
                    out var error));
                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(payload, JObject.Parse(transport.Body)));
                transport.AssertPublishedRequest(VehicleId);
            }
        }

        [Theory]
        [InlineData(null, "{}")]
        [InlineData("", "{}")]
        [InlineData("short-vehicle-id", "{}")]
        [InlineData(VehicleId, null)]
        public void RequiresAnExplicitVehicleAndJsonObject(string vehicleId, string payload)
        {
            using (var transport = new VehicleTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateLegacyVehicleJson(vehicleId,
                    payload == null ? null : JObject.Parse(payload), () => transport.Client, out var error));
                Assert.Equal("A 32-character vehicle ID and a JSON update object are required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresTheConfiguredKey(string key)
        {
            using (var transport = new VehicleTransport("{}", key: key))
            {
                Assert.Null(transport.Manager.UpdateLegacyVehicleJson(VehicleId, new JObject(),
                    () => transport.Client, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null, 204)]
        [InlineData("", 200)]
        [InlineData("null", 200)]
        public void RetainsEmptySuccessfulReceipts(string payload, int status)
        {
            using (var transport = new VehicleTransport(payload, status))
            {
                Assert.Null(transport.Manager.UpdateLegacyVehicleJson(VehicleId, new JObject(),
                    () => transport.Client, out var error));
                Assert.Empty(error);
                transport.AssertPublishedRequest(VehicleId);
            }
        }

        [Theory]
        [InlineData("fixture-private-response", 302, null, "request failed (HTTP 302).")]
        [InlineData("fixture-private-response", 400, null, "request failed (HTTP 400).")]
        [InlineData("fixture-private-response", 500, null, "request failed (HTTP 500).")]
        [InlineData("[\"fixture-private-response\"]", 200, null, "response was not a JSON object.")]
        [InlineData("{\"fixture-private-response\":]}", 200, null, "response was not a JSON object.")]
        [InlineData(null, 200, "network", "request failed.")]
        [InlineData(null, 200, "timeout", "request was canceled or timed out.")]
        public void ReportsFixedFailuresWithoutRepeatingTheRequest(string payload, int status, string failure,
            string expected)
        {
            using (var transport = new VehicleTransport(payload, status, failure: failure))
            {
                Assert.Null(transport.Manager.UpdateLegacyVehicleJson(VehicleId, new JObject(),
                    () => transport.Client, out var error));
                Assert.Equal("Legacy vehicle update " + expected, error);
                transport.AssertPublishedRequest(VehicleId);
            }
        }

        private sealed class VehicleTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int status;
            private readonly string failure;
            private bool disposed;
            private Uri uri;
            private HttpMethod method;
            private string contentType;
            private string accept;
            private bool hasCookie;
            private bool hasAuthorization;

            internal VehicleTransport(string payload, int status = 200, string failure = null, string key = ApiKey)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                Client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."));
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Calls { get; private set; }
            internal string Body { get; private set; }

            internal void AssertPublishedRequest(string vehicleId)
            {
                Assert.Equal(1, Calls);
                Assert.Equal(HttpMethod.Put, method);
                Assert.Equal("https://wh.route4me.com", uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal("/modules/api/vehicles/" + Uri.EscapeDataString(vehicleId), uri.AbsolutePath);
                Assert.Empty(uri.Fragment);
                var query = HttpUtility.ParseQueryString(uri.Query);
                Assert.Single(query.AllKeys);
                Assert.Equal(ApiKey, Assert.Single(query.GetValues("api_key")));
                Assert.Equal("application/json", accept);
                Assert.Equal("application/json", contentType);
                Assert.False(hasCookie);
                Assert.False(hasAuthorization);
                Assert.Equal(TimeSpan.FromMinutes(30), Client.Timeout);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                uri = request.RequestUri;
                method = request.Method;
                contentType = request.Content?.Headers.ContentType?.ToString();
                accept = request.Headers.Accept.ToString();
                hasCookie = request.Headers.Contains("Cookie");
                hasAuthorization = request.Headers.Authorization != null;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (failure == "network") throw new HttpRequestException("fixture-private-response");
                if (failure == "timeout") throw new OperationCanceledException("fixture-private-response");
                var response = new HttpResponseMessage((HttpStatusCode)status);
                if (status == 302) response.Headers.Location = new Uri("https://example.invalid/unused");
                if (payload != null) response.Content = new StringContent(payload);
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !disposed)
                {
                    disposed = true;
                    Client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
