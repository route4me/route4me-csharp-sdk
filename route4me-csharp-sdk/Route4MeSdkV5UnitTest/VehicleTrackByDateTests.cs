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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleTrackByDateTests
    {
        private const long NumericId = 9007199254740993L;
        private const string NumericPath = "/modules/api/v5.0/vehicles/9007199254740993/track";

        [Theory]
        [InlineData("en-US")]
        [InlineData("ar-SA")]
        [InlineData("fr-FR")]
        public void ReadsCompleteTrackWithInvariantDatesAndId(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "{\"data\":[{\"route_id\":\"fixture-route\",\"member_id\":9007199254740993," +
                    "\"lat\":\"00.000\",\"lng\":\"-74.0060\",\"altitude\":0.125,\"speed\":0.1234567890123456789012345678," +
                    "\"timestamp\":4102444800,\"custom\":{\"date\":\"2026-12-03T23:21:00Z\",\"data\":[null,false,0]}},null]," +
                    "\"cursor\":\"0001\"}";
                using (var transport = new TrackTransport(payload))
                {
                    var result = transport.Manager.GetVehicleTrackByDate(NumericId,
                        new DateTime(2024, 2, 29, 23, 59, 59, DateTimeKind.Utc),
                        new DateTime(2024, 3, 2, 0, 0, 0, DateTimeKind.Unspecified), out var error);

                    Assert.Null(error);
                    Assert.Equal("0001", result["cursor"].Value<string>());
                    var rows = Assert.IsType<JArray>(result["data"]);
                    Assert.Equal(2, rows.Count);
                    Assert.Equal(JTokenType.Null, rows[1].Type);
                    var point = Assert.IsType<JObject>(rows[0]);
                    Assert.Equal("fixture-route", point["route_id"].Value<string>());
                    Assert.Equal(9007199254740993L, point["member_id"].Value<long>());
                    Assert.Equal("00.000", point["lat"].Value<string>());
                    Assert.Equal("-74.0060", point["lng"].Value<string>());
                    Assert.Equal(0.125m, point["altitude"].Value<decimal>());
                    Assert.Equal(0.1234567890123456789012345678m, point["speed"].Value<decimal>());
                    Assert.Equal(4102444800L, point["timestamp"].Value<long>());
                    Assert.Equal(JTokenType.String, point["custom"]["date"].Type);
                    Assert.Equal(JTokenType.Null, point["custom"]["data"][0].Type);
                    Assert.False(point["custom"]["data"][1].Value<bool>());
                    Assert.Equal(0, point["custom"]["data"][2].Value<int>());
                    transport.AssertRequest(start: "2024-02-29", end: "2024-03-02");
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public void SendsOnlyTheSuppliedDates(bool useStart, bool useEnd)
        {
            var date = new DateTime(2026, 12, 1);
            using (var transport = new TrackTransport("{\"data\":[]}"))
            {
                var result = transport.Manager.GetVehicleTrackByDate(NumericId,
                    useStart ? (DateTime?)date : null, useEnd ? (DateTime?)date : null, out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["data"]));
                transport.AssertRequest(useStart ? "2026-12-01" : null, useEnd ? "2026-12-01" : null);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":null}")]
        [InlineData("null")]
        [InlineData("")]
        public void PreservesMissingEmptyAndNullResponses(string payload)
        {
            using (var transport = new TrackTransport(payload))
            {
                var result = transport.Manager.GetVehicleTrackByDate(NumericId, null, null, out var error);

                Assert.Null(error);
                if (payload == "null" || payload == "") Assert.Null(result);
                else if (payload == "{}") Assert.Empty(result);
                else Assert.Equal(JTokenType.Null, result["data"].Type);
                transport.AssertRequest();
            }
        }

        [Theory]
        [InlineData(404, "{}")]
        [InlineData(406, "{}")]
        [InlineData(500, "{}")]
        [InlineData(200, "{")]
        [InlineData(200, "[]")]
        [InlineData(200, "42")]
        [InlineData(0, "")]
        public void ReturnsExistingHttpTransportAndParsingErrors(int status, string payload)
        {
            using (var transport = new TrackTransport(payload, status))
            {
                Assert.Null(transport.Manager.GetVehicleTrackByDate(NumericId, null, null, out var error));

                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (status == 0) Assert.Contains("Fixture transport failed", message);
                else if (status != 200) Assert.Contains(status.ToString(CultureInfo.InvariantCulture), message);
                transport.AssertRequest();
            }
        }

        [Fact]
        public void ExistingStringTrackMethodKeepsItsTypedResponseAndQuery()
        {
            using (var transport = new TrackTransport("{\"data\":[{\"vehicle_id\":\"fixture-vehicle\"," +
                "\"lat\":1.5,\"lng\":-2.5,\"altitude\":10,\"speed\":3,\"timestamp\":1650000000}]}"))
            {
                var result = transport.Manager.GetVehicleTrack("legacy-id", out var error);

                Assert.Null(error);
                var point = Assert.Single(result.Data);
                Assert.Equal("fixture-vehicle", point.VehicleId);
                Assert.Equal(1.5, point.Latitude);
                Assert.Equal(3, point.Speed);
                transport.AssertRequest(path: "/modules/api/v5.0/vehicles/legacy-id/track", legacy: true);
            }
        }

        private sealed class TrackTransport : HttpMessageHandler
        {
            private readonly int status;
            private readonly HttpResponseMessage response;
            private HttpClient client;
            private Uri uri;
            private HttpMethod method;
            private string authority;
            private bool hasBody;
            private int requestCount;

            internal TrackTransport(string body, int status = 200)
            {
                this.status = status;
                if (status != 0)
                {
                    response = new HttpResponseMessage((HttpStatusCode)status)
                    {
                        Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
                    };
                }
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            internal Route4MeManagerV5 Manager { get; }

            internal void AssertRequest(string start = null, string end = null, string path = NumericPath, bool legacy = false)
            {
                Assert.Equal(1, requestCount);
                Assert.Equal("https://wh.route4me.com", authority);
                Assert.Equal(HttpMethod.Get, method);
                Assert.Equal(path, uri.AbsolutePath);
                Assert.Empty(uri.Fragment);
                Assert.False(hasBody);
                var query = HttpUtility.ParseQueryString(uri.Query);
                var expectedKeys = 1 + (start != null ? 1 : 0) + (end != null ? 1 : 0) + (legacy ? 1 : 0);
                Assert.Equal(expectedKeys, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(start, query["start"]);
                Assert.Equal(end, query["end"]);
                Assert.Equal(legacy ? "0" : null, query["with_pagination"]);
            }

            private HttpClientHolder Acquire(string requestAuthority)
            {
                authority = requestAuthority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(requestAuthority) };
                return new HttpClientHolder(client, "offline-vehicle-track.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                requestCount++;
                uri = request.RequestUri;
                method = request.Method;
                hasBody = request.Content != null;
                if (status == 0)
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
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
