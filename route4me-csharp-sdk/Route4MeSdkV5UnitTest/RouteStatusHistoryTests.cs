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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteStatusHistoryTests
    {
        private const string FullPayload = "{\"data\":[{\"route_status_history_id\":\"history-2\",\"route_id\":\"route-123\"," +
            "\"member_id\":9007199254740993,\"status\":\"started\",\"lat\":34.5,\"lng\":45.25," +
            "\"timestamp\":4102444800,\"rollback_timestamp\":0},{\"route_status_history_id\":\"history-1\"," +
            "\"route_id\":\"route-123\",\"member_id\":null,\"status\":\"future-server-status\",\"lat\":0,\"lng\":0," +
            "\"timestamp\":0,\"rollback_timestamp\":null}]}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void ReadsHistoryInServerOrderWithoutCultureOrIntegerLoss(string culture)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new HistoryTransport(FullPayload))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var history = manager.GetRouteStatusHistory("route-123", out var error);

                    Assert.Null(error);
                    Assert.Equal(2, history.Data.Length);
                    var first = history.Data[0];
                    Assert.Equal("history-2", first.RouteStatusHistoryId);
                    Assert.Equal("route-123", first.RouteId);
                    Assert.Equal(9007199254740993L, first.MemberId);
                    Assert.Equal("started", first.Status);
                    Assert.Equal(34.5, first.Latitude);
                    Assert.Equal(45.25, first.Longitude);
                    Assert.Equal(4102444800L, first.Timestamp);
                    Assert.Equal(0L, first.RollbackTimestamp);
                    var second = history.Data[1];
                    Assert.Equal("history-1", second.RouteStatusHistoryId);
                    Assert.Equal("route-123", second.RouteId);
                    Assert.Null(second.MemberId);
                    Assert.Equal("future-server-status", second.Status);
                    Assert.Equal(0.0, second.Latitude);
                    Assert.Equal(0.0, second.Longitude);
                    Assert.Equal(0L, second.Timestamp);
                    Assert.Null(second.RollbackTimestamp);
                    AssertRequest(transport, "route-123");
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"data\":null}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":[null,{}, {\"route_status_history_id\":null,\"route_id\":null,\"member_id\":null," +
            "\"status\":null,\"lat\":null,\"lng\":null,\"timestamp\":null,\"rollback_timestamp\":null}]}")]
        public void PreservesEmptyMissingAndNullValues(string payload)
        {
            using (var transport = new HistoryTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var history = manager.GetRouteStatusHistory("route-123", out var error);

                Assert.Null(error);
                if (payload == "null") Assert.Null(history);
                else if (payload.Contains("[]")) Assert.Empty(history.Data);
                else if (payload.Contains("[null"))
                {
                    Assert.Equal(3, history.Data.Length);
                    Assert.Null(history.Data[0]);
                    foreach (var item in new[] { history.Data[1], history.Data[2] })
                    {
                        Assert.NotNull(item);
                        Assert.Null(item.RouteStatusHistoryId);
                        Assert.Null(item.RouteId);
                        Assert.Null(item.MemberId);
                        Assert.Null(item.Status);
                        Assert.Null(item.Latitude);
                        Assert.Null(item.Longitude);
                        Assert.Null(item.Timestamp);
                        Assert.Null(item.RollbackTimestamp);
                    }
                }
                else Assert.Null(history.Data);
                AssertRequest(transport, "route-123");
            }
        }

        [Fact]
        public void EncodesRouteIdAsOnePathSegmentWithoutOptionalFilters()
        {
            using (var transport = new HistoryTransport("{\"data\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Empty(manager.GetRouteStatusHistory("route /?#+%&=\u65e5\u672c\u8a9e", out var error).Data);
                Assert.Null(error);
                AssertRequest(transport, "route%20%2F%3F%23%2B%25%26%3D%E6%97%A5%E6%9C%AC%E8%AA%9E");
                Assert.Equal(string.Empty, transport.Uri.Fragment);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void UsesTheCurrentStatusRouteIdValidation(string routeId)
        {
            using (var transport = new HistoryTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetRouteStatusHistory(routeId, out var historyError));
                Assert.Null(manager.GetRouteStatus(routeId, out var statusError));
                Assert.NotNull(historyError);
                Assert.False(historyError.Status);
                Assert.Equal(Assert.Single(statusError.Messages["Error"]), Assert.Single(historyError.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("invalid-json")]
        [InlineData("wrong-shape")]
        [InlineData("invalid-timestamp")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "invalid-json" ? "{" : failure == "wrong-shape" ? "[]" :
                failure == "invalid-timestamp" ? "{\"data\":[{\"timestamp\":\"invalid\"}]}" : "{}";
            using (var transport = new HistoryTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetRouteStatusHistory("route-123", out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("404", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, "route-123");
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HistoryRoundTripsWithBothSdkSerializers(bool useNewtonsoft)
        {
            var history = new RouteStatusHistoryResponse
            {
                Data = new[] { new RouteStatusHistoryItem
                {
                    RouteStatusHistoryId = "history-1", RouteId = "route-123", MemberId = 9007199254740993L,
                    Status = "future-server-status", Latitude = 0, Longitude = -45.25,
                    Timestamp = 4102444800L, RollbackTimestamp = 0
                }, null }
            };
            var json = useNewtonsoft
                ? R4MeUtils.SerializeObjectToJson(history, true)
                : R4MeUtils.SerializeObjectToJson(history);
            var wire = JObject.Parse(json);
            Assert.Equal(9007199254740993L, (long)wire["data"][0]["member_id"]);
            Assert.Equal(4102444800L, (long)wire["data"][0]["timestamp"]);
            Assert.Equal(0L, (long)wire["data"][0]["rollback_timestamp"]);
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var copy = useNewtonsoft
                    ? stream.ReadObjectNew<RouteStatusHistoryResponse>()
                    : stream.ReadObject<RouteStatusHistoryResponse>();
                Assert.Equal(2, copy.Data.Length);
                Assert.Null(copy.Data[1]);
                Assert.Equal(history.Data[0].RouteStatusHistoryId, copy.Data[0].RouteStatusHistoryId);
                Assert.Equal(history.Data[0].RouteId, copy.Data[0].RouteId);
                Assert.Equal(history.Data[0].MemberId, copy.Data[0].MemberId);
                Assert.Equal(history.Data[0].Status, copy.Data[0].Status);
                Assert.Equal(history.Data[0].Latitude, copy.Data[0].Latitude);
                Assert.Equal(history.Data[0].Longitude, copy.Data[0].Longitude);
                Assert.Equal(history.Data[0].Timestamp, copy.Data[0].Timestamp);
                Assert.Equal(history.Data[0].RollbackTimestamp, copy.Data[0].RollbackTimestamp);
            }
        }

        private static void AssertRequest(HistoryTransport transport, string encodedRouteId)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/route-status/" + encodedRouteId + "/history", transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.False(transport.HasBody);
        }

        private sealed class HistoryTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int AcquireCount { get; private set; }
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public bool HasBody { get; private set; }

            public HistoryTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            public HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.NotFound : HttpStatusCode.OK)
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
