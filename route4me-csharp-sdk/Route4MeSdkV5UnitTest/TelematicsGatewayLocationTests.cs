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
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TelematicsGatewayLocationTests
    {
        private const string ApiToken = "fixture-gateway-token";
        private const string ConnectionToken = "fixture-connection-token";
        private const string ManagerKey = "fixture-manager-key";
        private const string GatewayAuthority = "https://production-api-telematics.route4me.com";
        private const string GatewayPath = "/api/connections/";
        private const string Payload = "[{\"vehicle_id\":\"synthetic-vehicle\",\"EventDateTime\":\"2026-12-04 12:30:00\"," +
            "\"Speed\":0,\"Latitude\":40.123456789012345678901234567,\"Longitude\":-74.5," +
            "\"custom_data\":{\"bearing\":0,\"currentStateDuration\":\"00:16:30\",\"exceptionEvents\":[]," +
            "\"isDeviceCommunicating\":true,\"isDriving\":false,\"device\":{\"id\":\"synthetic-device\"}," +
            "\"driver\":\"UnknownDriverId\",\"groups\":[{\"children\":[],\"id\":\"synthetic-group\"}]," +
            "\"future\":{\"id\":9007199254740993,\"at\":\"2026-12-04T10:15:30+02:00\",\"value\":null}}},null]";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void PreservesGatewayFieldNamesAndCompleteRows(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new GatewayTransport(Payload))
                {
                    var rows = transport.Manager.GetTelematicsGatewayVehicleLocations(ApiToken, ConnectionToken, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.Equal(2, rows.Length);
                    Assert.Null(rows[1]);
                    Assert.True(JToken.DeepEquals(ParseJson(Payload), new JArray(rows)));
                    Assert.Equal("synthetic-vehicle", (string)rows[0]["vehicle_id"]);
                    Assert.Equal(JTokenType.String, rows[0]["EventDateTime"].Type);
                    Assert.Equal("2026-12-04 12:30:00", (string)rows[0]["EventDateTime"]);
                    Assert.Equal(0, (int)rows[0]["Speed"]);
                    Assert.Equal(40.123456789012345678901234567m, (decimal)rows[0]["Latitude"]);
                    Assert.Equal(-74.5m, (decimal)rows[0]["Longitude"]);
                    Assert.Equal(9007199254740993L, (long)rows[0]["custom_data"]["future"]["id"]);
                    Assert.Equal(JTokenType.String, rows[0]["custom_data"]["future"]["at"].Type);
                    Assert.False((bool)rows[0]["custom_data"]["isDriving"]);
                    Assert.Null(rows[0]["latitude"]);
                    AssertGatewayRequest(transport, ApiToken, ConnectionToken);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("token /?&=+# café 日本語", "connection /?&=+# café 日本語")]
        [InlineData("literal%2F%26token", "literal%2F%2Econnection")]
        public void EscapesTokensWithoutInjectingTheManagerKey(string apiToken, string connectionToken)
        {
            using (var transport = new GatewayTransport("[]"))
            {
                Assert.Empty(transport.Manager.GetTelematicsGatewayVehicleLocations(apiToken, connectionToken, out var error));
                Assert.Equal(string.Empty, error);
                AssertGatewayRequest(transport, apiToken, connectionToken);
                var segment = transport.Uri.AbsolutePath.Substring(GatewayPath.Length);
                Assert.Equal(3, segment.Split('/').Length);
            }
        }

        [Theory]
        [InlineData(null, ConnectionToken)]
        [InlineData("", ConnectionToken)]
        [InlineData(" \t\r\n", ConnectionToken)]
        [InlineData(ApiToken, null)]
        [InlineData(ApiToken, "")]
        [InlineData(ApiToken, " \t\r\n")]
        [InlineData(ApiToken, ".")]
        [InlineData(ApiToken, "..")]
        public void RejectsMissingTokensAndDotSegmentsBeforeAcquiringAClient(string apiToken, string connectionToken)
        {
            using (var transport = new GatewayTransport("[]"))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleLocations(apiToken, connectionToken, out var error));
                Assert.False(string.IsNullOrEmpty(error));
                AssertNoCredentials(error);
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
        public void KeepsEmptyAndNullResponseMeanings(string payload)
        {
            using (var transport = new GatewayTransport(payload))
            {
                var rows = transport.Manager.GetTelematicsGatewayVehicleLocations(ApiToken, ConnectionToken, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(rows);
                else if (payload == "[]") Assert.Empty(rows);
                else Assert.Null(Assert.Single(rows));
                AssertGatewayRequest(transport, ApiToken, ConnectionToken);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("{}")]
        [InlineData("42")]
        [InlineData("[{\"secret\":\"" + ApiToken + "\",\"path\":\"" + ConnectionToken + "\"")]
        public void InvalidResponsesDoNotLeakTheirContents(string payload)
        {
            using (var transport = new GatewayTransport(payload))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleLocations(ApiToken, ConnectionToken, out var error));
                Assert.Equal("Legacy telematics gateway returned invalid location JSON.", error);
                AssertNoCredentials(error);
                AssertGatewayRequest(transport, ApiToken, ConnectionToken);
                Assert.True(transport.ResponseContent.IsDisposed);
            }
        }

        [Theory]
        [InlineData(401)]
        [InlineData(403)]
        [InlineData(404)]
        [InlineData(500)]
        public void HttpErrorsExposeOnlyTheirStatusCode(int statusCode)
        {
            using (var transport = new GatewayTransport(ApiToken + " " + ConnectionToken + " " + ManagerKey,
                statusCode: statusCode))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleLocations(ApiToken, ConnectionToken, out var error));
                Assert.Equal("Legacy telematics gateway request failed (HTTP " + statusCode + ").", error);
                AssertNoCredentials(error);
                AssertGatewayRequest(transport, ApiToken, ConnectionToken);
                Assert.True(transport.ResponseContent.IsDisposed);
            }
        }

        [Theory]
        [InlineData("acquire")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("read")]
        public void ExceptionMessagesCannotExposeCredentialsOrRequestUris(string failure)
        {
            using (var transport = new GatewayTransport("[]", failure))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleLocations(ApiToken, ConnectionToken, out var error));
                Assert.Equal(failure == "canceled"
                    ? "Legacy telematics gateway request was canceled or timed out."
                    : "Legacy telematics gateway request failed.", error);
                AssertNoCredentials(error);
                Assert.Equal(1, transport.AcquireCount);
                if (failure == "acquire") Assert.Equal(0, transport.RequestCount);
                else AssertGatewayRequest(transport, ApiToken, ConnectionToken);
            }
        }

        [Theory]
        [InlineData("legacy")]
        [InlineData("gateway-mock")]
        [InlineData("v5-connections")]
        [InlineData("v5-locations")]
        public void ExistingConnectionAndLocationReadsKeepTheirContracts(string operation)
        {
            using (var transport = new GatewayTransport(operation == "v5-locations" ? "{\"data\":[]}" : "[]"))
            {
                var v5 = new Route4MeManagerV5(ManagerKey, transport.Acquire);
                string authority;
                string path;
                if (operation == "legacy")
                {
                    Assert.Empty(transport.Manager.GetTelematicsConnections(new TelematicsVendorParameters(), out var error));
                    Assert.Equal(string.Empty, error);
                    authority = "https://api.route4me.com";
                    path = "/api.v4/telematics/connections.php";
                }
                else if (operation == "gateway-mock")
                {
                    Assert.Empty(v5.GetTelematicsConnections(out var error));
                    Assert.Null(error);
                    authority = "https://virtserver.swaggerhub.com";
                    path = "/Route4Me/telematics-gateway/1.0.0/connections";
                }
                else if (operation == "v5-connections")
                {
                    Assert.Empty(v5.ListTelematicsConnections(null, out var error));
                    Assert.Null(error);
                    authority = "https://wh.route4me.com";
                    path = "/modules/api/v5.0/telematics/connections";
                }
                else
                {
                    var parameters = new Route4MeSDK.QueryTypes.V5.VehicleParameters();
                    Assert.Empty(v5.GetVehicleLocations(parameters, out var error).Data);
                    Assert.Null(error);
                    authority = "https://wh.route4me.com";
                    path = "/modules/api/v5.0/vehicles/location";
                }
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(authority, transport.Authority);
                Assert.Equal(path, transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(operation == "v5-locations" ? 2 : 1, query.Count);
                Assert.Equal(ManagerKey, query["api_key"]);
                Assert.Null(query["api_token"]);
                if (operation == "v5-locations") Assert.Equal("0", query["with_pagination"]);
            }
        }

        [Fact]
        public void DisposesTheGatewayResponseWithoutChangingTheClientTimeout()
        {
            using (var transport = new GatewayTransport("[]"))
            {
                Assert.Empty(transport.Manager.GetTelematicsGatewayVehicleLocations(ApiToken, ConnectionToken, out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
                Assert.True(transport.ResponseContent.IsDisposed);
                AssertGatewayRequest(transport, ApiToken, ConnectionToken);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("ar-SA")]
        public void GatewayErrorsKeepPaginationAndCompleteDiagnosticRows(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "{\"current_page\":2,\"per_page\":25,\"total\":9007199254740993," +
                    "\"data\":[{\"id\":91,\"http_code\":406,\"error\":\"Fixture error\",\"request\":\"Fixture request\"," +
                    "\"created_at\":\"2026-12-03T23:21:00Z\",\"connection\":{\"enabled\":false,\"details\":null}," +
                    "\"new_number\":0.1234567890123456789012345678}],\"next_page_url\":null}";
                using (var transport = new GatewayTransport(payload))
                {
                    var result = transport.Manager.GetTelematicsGatewayErrors(ApiToken, 2, 25, out var error);

                    Assert.Equal(string.Empty, error);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                    Assert.Equal(9007199254740993L, result["total"].Value<long>());
                    var row = Assert.Single(Assert.IsType<JArray>(result["data"]));
                    Assert.Equal("Fixture request", row["request"].Value<string>());
                    Assert.Equal(JTokenType.String, row["created_at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, row["new_number"].Value<decimal>());
                    Assert.False(row["connection"]["enabled"].Value<bool>());
                    Assert.True(transport.ResponseContent.IsDisposed);
                    Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
                    AssertErrorsRequest(transport, "2", "25");
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData(0, null)]
        [InlineData(null, 25)]
        public void GatewayErrorPagesSendOnlyExplicitOptions(int? page, int? limit)
        {
            using (var transport = new GatewayTransport("{\"data\":[]}"))
            {
                var result = transport.Manager.GetTelematicsGatewayErrors(ApiToken, page, limit, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Empty(Assert.IsType<JArray>(result["data"]));
                AssertErrorsRequest(transport, page?.ToString(CultureInfo.InvariantCulture),
                    limit?.ToString(CultureInfo.InvariantCulture));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void GatewayErrorsRejectMissingTokensBeforeTransport(string token)
        {
            using (var transport = new GatewayTransport("{}"))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayErrors(token, null, null, out var error));
                Assert.Equal("A telematics gateway API token is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("wrong-shape")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("acquire")]
        [InlineData("read")]
        public void GatewayErrorFailuresKeepRequestAndCredentialsOutOfErrors(string failure)
        {
            var payload = failure == "wrong-shape" ? "[" : ApiToken + ConnectionToken + ManagerKey;
            using (var transport = new GatewayTransport(payload, failure, failure == "http" ? 403 : 200))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayErrors(ApiToken, null, null, out var error));
                Assert.False(string.IsNullOrEmpty(error));
                AssertNoCredentials(error);
                if (failure == "wrong-shape") Assert.Contains("invalid error collection JSON", error);
                if (failure == "http") Assert.Contains("HTTP 403", error);
                if (failure == "acquire") Assert.Equal(0, transport.RequestCount);
                else AssertErrorsRequest(transport);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("null")]
        [InlineData("{}")]
        public void GatewayErrorsPreserveEmptyAndNullResponses(string payload)
        {
            using (var transport = new GatewayTransport(payload))
            {
                var result = transport.Manager.GetTelematicsGatewayErrors(ApiToken, null, null, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertErrorsRequest(transport);
            }
        }

        private static void AssertErrorsRequest(GatewayTransport transport, string page = null, string limit = null)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(GatewayAuthority, transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HasBody);
            Assert.Null(transport.Authorization);
            Assert.Equal("text/html", transport.Accept);
            Assert.Equal("/api/errors", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1 + (page != null ? 1 : 0) + (limit != null ? 1 : 0), query.Count);
            Assert.Equal(ApiToken, Assert.Single(query.GetValues("api_token")));
            Assert.Null(query["api_key"]);
            Assert.Equal(page, query["page"]);
            Assert.Equal(limit, query["limit"]);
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

        private static void AssertNoCredentials(string error)
        {
            Assert.DoesNotContain(ApiToken, error);
            Assert.DoesNotContain(ConnectionToken, error);
            Assert.DoesNotContain(ManagerKey, error);
            Assert.DoesNotContain("https://", error);
            Assert.DoesNotContain("api_token=", error);
        }

        private static void AssertGatewayRequest(GatewayTransport transport, string apiToken, string connectionToken)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(GatewayAuthority, transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HasBody);
            Assert.Null(transport.Authorization);
            Assert.Equal("text/html", transport.Accept);
            Assert.StartsWith(GatewayPath, transport.Uri.AbsolutePath);
            Assert.EndsWith("/vehicles/locations", transport.Uri.AbsolutePath);
            var segment = transport.Uri.AbsolutePath.Substring(GatewayPath.Length);
            segment = segment.Substring(0, segment.Length - "/vehicles/locations".Length);
            Assert.Equal(connectionToken, Uri.UnescapeDataString(segment));
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Single(query.GetValues("api_token"));
            Assert.Equal(apiToken, query["api_token"]);
            Assert.Null(query["api_key"]);
        }

        private sealed class GatewayTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly int statusCode;
            private HttpResponseMessage response;
            internal Route4MeManager Manager { get; }
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal string Authorization;
            internal string Accept;
            internal TrackingContent ResponseContent;

            internal GatewayTransport(string payload, string failure = null, int statusCode = 200)
            {
                this.payload = payload;
                this.failure = failure;
                this.statusCode = statusCode;
                Manager = new Route4MeManager(ManagerKey, Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                if (failure == "acquire") throw new InvalidOperationException(ApiToken + ConnectionToken + ManagerKey);
                Client = new HttpClient(this, false)
                {
                    BaseAddress = new Uri(authority), Timeout = TimeSpan.FromMinutes(30)
                };
                return new HttpClientHolder(Client, "offline-telematics-gateway-locations.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                Authorization = request.Headers.Authorization?.ToString();
                Accept = request.Headers.Accept.ToString();
                if (failure == "transport") throw new HttpRequestException(Uri + " " + ManagerKey);
                if (failure == "canceled") throw new TaskCanceledException(Uri + " " + ManagerKey);
                response = new HttpResponseMessage((HttpStatusCode)statusCode)
                {
                    ReasonPhrase = ApiToken + " " + ConnectionToken + " " + ManagerKey
                };
                if (failure == "read") response.Content = new UnreadableContent(Uri.ToString());
                else
                {
                    ResponseContent = new TrackingContent(payload);
                    response.Content = ResponseContent;
                }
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
