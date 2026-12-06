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
    public class MemberTrackingHistoryExportTests
    {
        private const long MemberId = 9007199254740993L;
        private const string ExportPath = "/modules/api/v5.0/tracking-history/export";
        private const string VehicleId = " 00042 +&/雪 ";
        private const string HistoryKey = "fixture key?#%&+=雪";

        [Theory]
        [InlineData("{\"sample\":9007199254740993}\r\n", null, 200)]
        [InlineData("", null, 200)]
        [InlineData("\0fixture-private-response\r\n雪", "404", 404)]
        [InlineData("fixture-private-response", "500", 500)]
        public void DeviceHistoryPreservesTheOriginalResponse(string payload, string failure, int status)
        {
            using (var transport = new ExportTransport(payload, failure, HistoryKey))
            {
                var bytes = transport.Manager.GetDeviceTrackingHistory(VehicleId, out var error);

                Assert.Equal(Encoding.UTF8.GetBytes(payload), bytes);
                if (status == 200)
                {
                    Assert.Null(error);
                }
                else
                {
                    Assert.False(error.Status);
                    Assert.Equal(status, error.Code);
                    Assert.Equal("Device tracking history request failed (HTTP " +
                        status.ToString(CultureInfo.InvariantCulture) + ").", Assert.Single(error.Messages["Error"]));
                }
                AssertDeviceHistoryRequest(transport);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData(null, HistoryKey)]
        [InlineData("", HistoryKey)]
        [InlineData(" \t", HistoryKey)]
        [InlineData(VehicleId, null)]
        [InlineData(VehicleId, " ")]
        public void DeviceHistoryRequiresExplicitVehicleAndKey(string vehicleId, string apiKey)
        {
            using (var transport = new ExportTransport("", apiKey: apiKey))
            {
                Assert.Null(transport.Manager.GetDeviceTrackingHistory(vehicleId, out var error));
                Assert.Equal("A vehicle ID and Route4Me API key are required.", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.RequestCount);
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData("transport", "Device tracking history request failed.")]
        [InlineData("canceled", "Device tracking history request was canceled or timed out.")]
        public void DeviceHistoryKeepsTransportErrorsFixed(string failure, string expectedError)
        {
            using (var transport = new ExportTransport("", failure, HistoryKey))
            {
                Assert.Null(transport.Manager.GetDeviceTrackingHistory(VehicleId, out var error));
                Assert.Equal(expectedError, Assert.Single(error.Messages["Error"]));
                AssertDeviceHistoryRequest(transport);
            }
        }

        private static void AssertDeviceHistoryRequest(ExportTransport transport)
        {
            Assert.Equal(0, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/modules/api/v5.0/gps", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HasBody);
            Assert.Equal("application/json", transport.Accept);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(3, query.Count);
            Assert.Equal(HistoryKey, Assert.Single(query.GetValues("api_key")));
            Assert.Equal("json", Assert.Single(query.GetValues("format")));
            Assert.Equal(VehicleId, Assert.Single(query.GetValues("vehicle_id")));
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void PreservesCompleteHistoryAndPublishedValueTypes(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "{\"data\":[{\"s\":0,\"su\":\"fixture-unit\",\"lt\":\"00.0000\"," +
                    "\"m\":9007199254740993,\"lg\":\"-074.0060\",\"d\":9007199254740994,\"ts\":4102444800," +
                    "\"ts_friendly\":\"2030-01-01T10:15:30+02:00\",\"src\":\"fixture-source\"," +
                    "\"extra\":{\"enabled\":false,\"ratio\":0.1234567890123456789012345678," +
                    "\"values\":[null,0,{},[]]}},null],\"metadata\":{\"cursor\":\"0001\",\"next\":null}}";
                using (var transport = new ExportTransport(payload))
                {
                    var result = transport.Manager.ExportMemberTrackingHistory(MemberId, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                    var rows = Assert.IsType<JArray>(result["data"]);
                    Assert.Equal(2, rows.Count);
                    Assert.Equal("00.0000", (string)rows[0]["lt"]);
                    Assert.Equal("-074.0060", (string)rows[0]["lg"]);
                    Assert.Equal("fixture-unit", (string)rows[0]["su"]);
                    Assert.Equal(9007199254740993L, (long)rows[0]["m"]);
                    Assert.Equal(9007199254740994L, (long)rows[0]["d"]);
                    Assert.Equal(4102444800L, (long)rows[0]["ts"]);
                    Assert.Equal(JTokenType.String, rows[0]["ts_friendly"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)rows[0]["extra"]["ratio"]);
                    Assert.Equal(JTokenType.Null, rows[1].Type);
                    Assert.Equal("0001", (string)result["metadata"]["cursor"]);
                    AssertRequest(transport, MemberId);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(long.MinValue)]
        [InlineData(0L)]
        [InlineData(long.MaxValue)]
        public void SendsIntegerMemberIdsWithoutInventingBounds(long memberId)
        {
            using (var transport = new ExportTransport("{\"data\":[]}"))
            {
                var result = transport.Manager.ExportMemberTrackingHistory(memberId, out var error);
                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["data"]));
                AssertRequest(transport, memberId);
            }
        }

        [Theory]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null}")]
        [InlineData("{\"data\":[null]}")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesMissingEmptyAndNullResults(string payload)
        {
            using (var transport = new ExportTransport(payload))
            {
                var result = transport.Manager.ExportMemberTrackingHistory(MemberId, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertRequest(transport, MemberId);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void FailuresKeepTheExistingGetErrorConvention(string failure)
        {
            const string payload = "{\"status\":false,\"code\":406,\"exit_code\":1,\"messages\":[\"Fixture validation failure\"]}";
            using (var transport = new ExportTransport(payload, failure))
            {
                Assert.Null(transport.Manager.ExportMemberTrackingHistory(MemberId, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                else if (failure != "canceled") Assert.Contains(failure, message);
                AssertRequest(transport, MemberId);
            }
        }

        [Theory]
        [InlineData("{\"data\":]}")]
        [InlineData("[]")]
        [InlineData("42")]
        public void InvalidJsonUsesTheExistingErrorShape(string payload)
        {
            using (var transport = new ExportTransport(payload))
            {
                Assert.Null(transport.Manager.ExportMemberTrackingHistory(MemberId, out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertRequest(transport, MemberId);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingVehicleDateTrackingKeepsItsOwnEndpointAndQuery()
        {
            using (var transport = new ExportTransport("{\"data\":[]}"))
            {
                var result = transport.Manager.GetVehicleTrackByDate(42L,
                    new DateTime(2024, 2, 29), new DateTime(2024, 3, 2), out var error);
                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["data"]));
                AssertWireRequest(transport, "/modules/api/v5.0/vehicles/42/track");
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("2024-02-29", query["start"]);
                Assert.Equal("2024-03-02", query["end"]);
                Assert.Null(query["format"]);
                Assert.Null(query["member_id"]);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            }) return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(ExportTransport transport, long memberId)
        {
            AssertWireRequest(transport, ExportPath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(3, query.Count);
            Assert.Equal("json", Assert.Single(query.GetValues("format")));
            Assert.Equal(memberId.ToString(CultureInfo.InvariantCulture), Assert.Single(query.GetValues("member_id")));
            Assert.Null(query["start_date"]);
            Assert.Null(query["end_date"]);
            Assert.Null(query["time_period"]);
            Assert.Null(query["download"]);
            Assert.Null(query["device_id"]);
        }

        private static void AssertWireRequest(ExportTransport transport, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private sealed class ExportTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal HttpClient Client { get; }
            internal TrackingStream ResponseStream;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal string Accept;

            internal ExportTransport(string payload, string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.failure = failure;
                Client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", new FakeHandler(this));
                Manager = new Route4MeManagerV5(apiKey, Acquire, null, routeExportClient: Client);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(Client, "offline-member-tracking-history-export.invalid");
            }

            private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable :
                    failure == "500" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK)
                {
                    Content = new StreamContent(ResponseStream)
                };
                return Task.FromResult(response);
            }

            public void Dispose()
            {
                response?.Dispose();
                Client.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly ExportTransport owner;
                internal FakeHandler(ExportTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed;
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
