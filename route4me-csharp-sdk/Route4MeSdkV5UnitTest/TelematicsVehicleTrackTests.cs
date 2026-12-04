using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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
    public class TelematicsVehicleTrackTests
    {
        private const string ApiToken = "fixture-token+/&?= #日本語";
        private const string ManagerKey = "fixture-manager-key";
        private const string VehicleId = "fixture-vehicle";
        private const string InfoPath = "/api/info/vehicle/";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void RetainsFullTrackingRows(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "[{\"timestamp\":4102444800,\"latitude\":0," +
                    "\"longitude\":-74.12345678901234567890123456,\"speed\":56," +
                    "\"extra\":{\"at\":\"2030-01-01T10:15:30+02:00\",\"enabled\":false," +
                    "\"ratio\":0.1234567890123456789012345678,\"values\":[null,0,{},[]]}}," +
                    "{\"timestamp\":0,\"latitude\":null,\"longitude\":0,\"speed\":0},null]";
                using (var transport = new TrackTransport(payload))
                {
                    var rows = transport.Manager.GetTelematicsGatewayVehicleTrack(ApiToken, VehicleId, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.Equal(3, rows.Length);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), new JArray(rows)));
                    Assert.Equal(4102444800L, (long)rows[0]["timestamp"]);
                    Assert.Equal(0, (int)rows[0]["latitude"]);
                    Assert.Equal(-74.12345678901234567890123456m, (decimal)rows[0]["longitude"]);
                    Assert.Equal(56, (int)rows[0]["speed"]);
                    Assert.Equal(JTokenType.String, rows[0]["extra"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)rows[0]["extra"]["ratio"]);
                    Assert.Equal(JTokenType.Null, rows[1]["latitude"].Type);
                    Assert.Equal(0, (int)rows[1]["speed"]);
                    Assert.Null(rows[2]);
                    AssertTrackRequest(transport);
                    Assert.True(transport.Content.IsDisposed);
                    Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("fixture-vehicle")]
        [InlineData("vehicle /?#+ café 日本語")]
        [InlineData("vehicle%2Fpart")]
        public void EscapesTheIdAndGatewayToken(string vehicleId)
        {
            using (var transport = new TrackTransport("[]"))
            {
                Assert.Empty(transport.Manager.GetTelematicsGatewayVehicleTrack(ApiToken, vehicleId, out var error));
                Assert.Equal(string.Empty, error);
                AssertTrackRequest(transport, vehicleId);
                var segment = transport.Uri.AbsolutePath.Substring(InfoPath.Length);
                segment = segment.Substring(0, segment.Length - "/track".Length);
                Assert.DoesNotContain("/", segment);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RejectsMissingTokensBeforeTransport(string apiToken)
        {
            using (var transport = new TrackTransport("[]"))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleTrack(apiToken, VehicleId, out var error));
                Assert.Equal("A telematics gateway API token is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentIdsBeforeTransport(string vehicleId)
        {
            using (var transport = new TrackTransport("[]"))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleTrack(ApiToken, vehicleId, out var error));
                Assert.Equal("A telematics vehicle ID other than a dot segment is required.", error);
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
            using (var transport = new TrackTransport(payload))
            {
                var rows = transport.Manager.GetTelematicsGatewayVehicleTrack(ApiToken, VehicleId, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(rows);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), new JArray(rows)));
                AssertTrackRequest(transport);
                Assert.True(transport.Content.IsDisposed);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("[42]")]
        [InlineData("false")]
        [InlineData("[{\"secret\":\"" + ApiToken + "\",\"invalid\":]}]")]
        public void InvalidJsonNeverExposesResponseValues(string payload)
        {
            using (var transport = new TrackTransport(payload))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleTrack(ApiToken, VehicleId, out var error));
                Assert.Equal("Legacy telematics gateway returned invalid vehicle tracking JSON.", error);
                AssertNoCredentials(error);
                AssertTrackRequest(transport);
                Assert.True(transport.Content.IsDisposed);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("acquire")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("read")]
        public void FailuresNeverExposeCredentialsOrRequestUris(string failure)
        {
            using (var transport = new TrackTransport(CredentialText(), failure))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayVehicleTrack(ApiToken, VehicleId, out var error));
                var expected = failure == "http" ? "Legacy telematics gateway request failed (HTTP 403)." :
                    failure == "canceled" ? "Legacy telematics gateway request was canceled or timed out." :
                    "Legacy telematics gateway request failed.";
                Assert.Equal(expected, error);
                AssertNoCredentials(error);
                Assert.Equal(1, transport.AcquireCount);
                if (failure == "acquire") Assert.Equal(0, transport.RequestCount);
                else AssertTrackRequest(transport);
            }
        }

        [Fact]
        public void ExistingGatewayVehicleInfoKeepsItsObjectResponse()
        {
            using (var transport = new TrackTransport("{\"vehicle_id\":\"fixture-vehicle\"}"))
            {
                var result = transport.Manager.GetTelematicsGatewayVehicleInfo(ApiToken, VehicleId, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(VehicleId, (string)result["vehicle_id"]);
                AssertGatewayRequest(transport, InfoPath + VehicleId);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingV5DateTrackingKeepsItsDistinctContract(bool dates)
        {
            using (var transport = new TrackTransport("{\"data\":[],\"cursor\":\"fixture-cursor\"}"))
            {
                var manager = new Route4MeManagerV5(ManagerKey, transport.Acquire);
                var result = manager.GetVehicleTrackByDate(9007199254740993L,
                    dates ? (DateTime?)new DateTime(2024, 2, 29, 23, 59, 59) : null,
                    dates ? (DateTime?)new DateTime(2024, 3, 2) : null, out var error);
                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["data"]));
                Assert.Equal("fixture-cursor", (string)result["cursor"]);
                AssertV5Request(transport, "/modules/api/v5.0/vehicles/9007199254740993/track");
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(dates ? 3 : 1, query.Count);
                Assert.Equal(dates ? "2024-02-29" : null, query["start"]);
                Assert.Equal(dates ? "2024-03-02" : null, query["end"]);
                Assert.Null(query["with_pagination"]);
            }
        }

        [Fact]
        public void ExistingTypedV5TrackingKeepsItsQueryAndModel()
        {
            using (var transport = new TrackTransport("{\"data\":[]}"))
            {
                var manager = new Route4MeManagerV5(ManagerKey, transport.Acquire);
                Assert.Empty(manager.GetVehicleTrack(VehicleId, out var error).Data);
                Assert.Null(error);
                AssertV5Request(transport, "/modules/api/v5.0/vehicles/" + VehicleId + "/track");
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("0", query["with_pagination"]);
                Assert.Null(query["start"]);
                Assert.Null(query["end"]);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            }) return JToken.ReadFrom(reader);
        }

        private static string CredentialText() => ApiToken + " " + ManagerKey + " " + VehicleId +
            " https://production-api-telematics.route4me.com" + InfoPath + VehicleId +
            "/track?api_token=" + Uri.EscapeDataString(ApiToken);

        private static void AssertNoCredentials(string error)
        {
            Assert.DoesNotContain(ApiToken, error);
            Assert.DoesNotContain(Uri.EscapeDataString(ApiToken), error);
            Assert.DoesNotContain(ManagerKey, error);
            Assert.DoesNotContain(VehicleId, error);
            Assert.DoesNotContain("https://", error);
            Assert.DoesNotContain("api_token=", error);
        }

        private static void AssertTrackRequest(TrackTransport transport, string vehicleId = VehicleId) =>
            AssertGatewayRequest(transport, InfoPath + Uri.EscapeDataString(vehicleId) + "/track");

        private static void AssertGatewayRequest(TrackTransport transport, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://production-api-telematics.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.Equal("text/html", transport.Accept);
            Assert.Null(transport.Authorization);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal(ApiToken, Assert.Single(query.GetValues("api_token")));
            Assert.Null(query["api_key"]);
            Assert.Null(query["start"]);
            Assert.Null(query["end"]);
        }

        private static void AssertV5Request(TrackTransport transport, string path)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(ManagerKey, query["api_key"]);
            Assert.Null(query["api_token"]);
        }

        private sealed class TrackTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManager Manager { get; }
            internal HttpClient Client;
            internal TrackedContent Content;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal string Accept;
            internal string Authorization;

            internal TrackTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManager(ManagerKey, Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                if (failure == "acquire") throw new InvalidOperationException(CredentialText());
                Client = new HttpClient(this, false) { BaseAddress = new Uri(authority), Timeout = TimeSpan.FromMinutes(30) };
                Client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                return new HttpClientHolder(Client, "offline-telematics-vehicle-track.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                Authorization = request.Headers.Authorization?.ToString();
                if (failure == "transport") throw new HttpRequestException(CredentialText());
                if (failure == "canceled") throw new OperationCanceledException(CredentialText());
                Content = new TrackedContent(payload);
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
                {
                    Content = failure == "read" ? (HttpContent)new UnreadableContent() : Content
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); Content?.Dispose(); Client?.Dispose(); }
                base.Dispose(disposing);
            }
        }

        private sealed class TrackedContent : StreamContent
        {
            internal TrackedContent(string value) : base(new MemoryStream(Encoding.UTF8.GetBytes(value))) { }
            internal bool IsDisposed;
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class UnreadableContent : HttpContent
        {
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context) =>
                Task.FromException(new IOException(CredentialText()));
            protected override bool TryComputeLength(out long length) { length = 0; return false; }
        }
    }
}
