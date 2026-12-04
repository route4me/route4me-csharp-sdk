using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TelematicsGatewayVehiclesTests
    {
        private const string ApiToken = "fixture-gateway-token";
        private const string ManagerKey = "fixture-manager-key";
        private const string InventoryPath = "/api/info/vehicles";
        private const string Payload = "[{\"member_id\":9007199254740993,\"vehicle_id\":\"fixture-vehicle\"," +
            "\"external_id\":\"fixture-external\",\"created_time\":2147483648,\"vehicle_alias\":103," +
            "\"vehicle_license_plate\":\"FIXTURE\",\"vehicle_make\":null,\"vehicle_model_year\":null,\"vehicle_model\":null," +
            "\"latitude\":40.123456789012345678901234567,\"longitude\":0,\"last_moved_at\":2147483649," +
            "\"last_position_received\":2147483650,\"custom_data\":{\"at\":\"2026-12-04T10:15:30+02:00\"," +
            "\"enabled\":false,\"values\":[null,0,[],{}]}},{\"vehicle_id\":\"fixture-other\",\"vehicle_alias\":null," +
            "\"last_moved_at\":\"2147483649\",\"last_position_received\":\"2026-12-04T10:15:30Z\"},null]";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesTheCompleteInventoryAndPublishedValueTypes(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new InventoryTransport(Payload))
                {
                    var rows = transport.Manager.ListTelematicsGatewayVehicles(ApiToken, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.Equal(3, rows.Length);
                    Assert.True(JToken.DeepEquals(ParseJson(Payload), new JArray(rows)));
                    Assert.Equal(9007199254740993L, (long)rows[0]["member_id"]);
                    Assert.Equal("fixture-vehicle", (string)rows[0]["vehicle_id"]);
                    Assert.Equal(2147483648L, (long)rows[0]["created_time"]);
                    Assert.Equal(103, (int)rows[0]["vehicle_alias"]);
                    Assert.Equal(JTokenType.Null, rows[0]["vehicle_make"].Type);
                    Assert.Equal(40.123456789012345678901234567m, (decimal)rows[0]["latitude"]);
                    Assert.Equal(0, (int)rows[0]["longitude"]);
                    Assert.Equal(2147483649L, (long)rows[0]["last_moved_at"]);
                    Assert.Equal(JTokenType.String, rows[1]["last_moved_at"].Type);
                    Assert.Equal(JTokenType.String, rows[1]["last_position_received"].Type);
                    Assert.Equal(JTokenType.String, rows[0]["custom_data"]["at"].Type);
                    Assert.False((bool)rows[0]["custom_data"]["enabled"]);
                    Assert.Null(rows[2]);
                    AssertRequest(transport);
                    Assert.True(transport.ResponseContent.IsDisposed);
                    Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("fixture%26token%2F")]
        public void EscapesOnlyTheExplicitGatewayToken(string apiToken)
        {
            using (var transport = new InventoryTransport("[]"))
            {
                Assert.Empty(transport.Manager.ListTelematicsGatewayVehicles(apiToken, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, apiToken: apiToken);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RejectsMissingTokensBeforeTransport(string apiToken)
        {
            using (var transport = new InventoryTransport("[]"))
            {
                Assert.Null(transport.Manager.ListTelematicsGatewayVehicles(apiToken, out var error));
                Assert.Equal("A telematics gateway API token is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("[]")]
        [InlineData("[null]")]
        [InlineData("[{}]")]
        public void PreservesEmptyAndNullResponses(string payload)
        {
            using (var transport = new InventoryTransport(payload))
            {
                var rows = transport.Manager.ListTelematicsGatewayVehicles(ApiToken, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(rows);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), new JArray(rows)));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("acquire")]
        [InlineData("read")]
        [InlineData("malformed")]
        [InlineData("object")]
        public void FailuresNeverEchoCredentialsOrRequestUris(string failure)
        {
            var payload = failure == "malformed" ? "[{\"secret\":\"" + ApiToken + "\"" :
                failure == "object" ? "{\"secret\":\"" + ApiToken + "\"}" : ApiToken + ManagerKey;
            using (var transport = new InventoryTransport(payload, failure))
            {
                Assert.Null(transport.Manager.ListTelematicsGatewayVehicles(ApiToken, out var error));
                var expected = failure == "http" ? "Legacy telematics gateway request failed (HTTP 403)." :
                    failure == "canceled" ? "Legacy telematics gateway request was canceled or timed out." :
                    failure == "malformed" || failure == "object" ? "Legacy telematics gateway returned invalid vehicle inventory JSON." :
                    "Legacy telematics gateway request failed.";
                Assert.Equal(expected, error);
                Assert.DoesNotContain(ApiToken, error);
                Assert.DoesNotContain(ManagerKey, error);
                Assert.DoesNotContain("https://", error);
                Assert.DoesNotContain("api_token=", error);
                Assert.Equal(1, transport.AcquireCount);
                if (failure == "acquire") Assert.Equal(0, transport.RequestCount);
                else AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingGatewayReadsKeepTheirPaths(bool errors)
        {
            using (var transport = new InventoryTransport(errors ? "{}" : "[]"))
            {
                if (errors)
                {
                    Assert.Empty(transport.Manager.GetTelematicsGatewayErrors(ApiToken, null, null, out var error));
                    Assert.Equal(string.Empty, error);
                    AssertRequest(transport, "/api/errors");
                }
                else
                {
                    Assert.Empty(transport.Manager.GetTelematicsGatewayVehicleLocations(ApiToken, "fixture-connection", out var error));
                    Assert.Equal(string.Empty, error);
                    AssertRequest(transport, "/api/connections/fixture-connection/vehicles/locations");
                }
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(InventoryTransport transport, string path = InventoryPath, string apiToken = ApiToken)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://production-api-telematics.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.Null(transport.Authorization);
            Assert.Equal("text/html", transport.Accept);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal(apiToken, Assert.Single(query.GetValues("api_token")));
            Assert.Null(query["api_key"]);
            Assert.Null(query["connection_token"]);
            Assert.Null(query["page"]);
            Assert.Null(query["limit"]);
        }

        private sealed class InventoryTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManager Manager { get; }
            internal HttpClient Client;
            internal string Authority;
            internal int AcquireCount;
            internal int RequestCount;
            internal Uri Uri;
            internal HttpMethod Method;
            internal bool HasBody;
            internal string Authorization;
            internal string Accept;
            internal TrackingContent ResponseContent;

            internal InventoryTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManager(ManagerKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                if (failure == "acquire") throw new InvalidOperationException(ApiToken + ManagerKey);
                Client = new HttpClient(this, false) { BaseAddress = new Uri(authority), Timeout = TimeSpan.FromMinutes(30) };
                return new HttpClientHolder(Client, "offline-telematics-gateway-vehicles.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                Authorization = request.Headers.Authorization?.ToString();
                Accept = request.Headers.Accept.ToString();
                if (failure == "transport") throw new HttpRequestException(Uri + " " + ManagerKey);
                if (failure == "canceled") throw new TaskCanceledException(Uri + " " + ManagerKey);
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
                {
                    ReasonPhrase = ApiToken + " " + ManagerKey
                };
                if (failure == "read") response.Content = new UnreadableContent(Uri.ToString());
                else response.Content = ResponseContent = new TrackingContent(payload);
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); Client?.Dispose(); }
                base.Dispose(disposing);
            }
        }

        private sealed class TrackingContent : StreamContent
        {
            internal bool IsDisposed;
            internal TrackingContent(string payload) : base(new MemoryStream(Encoding.UTF8.GetBytes(payload))) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class UnreadableContent : HttpContent
        {
            private readonly string message;
            internal UnreadableContent(string message) { this.message = message; }
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                throw new IOException(message + " " + ManagerKey);
            }
            protected override bool TryComputeLength(out long length) { length = 0; return false; }
        }
    }
}
