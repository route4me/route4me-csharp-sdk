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
    public class RouteDirectionsTests
    {
        private const string RouteId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData(RouteId, "en-US", 0L, 1)]
        [InlineData("0123456789abcdef0123456789abcdef", "fr-FR", 2147483648L, 300)]
        public void PreservesAllDirectionFieldsAndFormatsPaginationInvariantly(string id, string culture, long cursor, int limit)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var parameters = new RouteDirectionsParameters { Cursor = cursor, Limit = limit };
                const string payload = "{\"data\":[{\"sequence_no\":0,\"route_destination_id\":9007199254740993," +
                    "\"destination_uuid\":\"F4D4379BD41017E1000000002D439D58\",\"int_id\":2147483648," +
                    "\"directions\":\"Turn left, then right\",\"address\":\"Café 東\",\"alias\":\"2026-12-03T10:15:30Z\"," +
                    "\"lat\":0,\"lng\":-0.1234567890123456789012345678,\"stop_status\":\"future_status\"," +
                    "\"stop_status_id\":0,\"is_depot\":false,\"extra\":{\"values\":[null,false,[],{}]}},null]," +
                    "\"cursor\":9007199254740993}";
                using (var transport = new DirectionsTransport(payload))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var result = manager.GetRouteDirections(id, parameters, out var error);
                    Assert.Null(error);
                    Assert.Equal(9007199254740993L, result.Cursor);
                    Assert.Equal(2, result.Data.Length);
                    Assert.Null(result.Data[1]);
                    var row = result.Data[0];
                    Assert.Equal(13, row.Count);
                    Assert.Equal(0, row["sequence_no"].Value<int>());
                    Assert.Equal(9007199254740993L, row["route_destination_id"].Value<long>());
                    Assert.Equal("F4D4379BD41017E1000000002D439D58", row["destination_uuid"].Value<string>());
                    Assert.Equal(2147483648L, row["int_id"].Value<long>());
                    Assert.Equal("Turn left, then right", row["directions"].Value<string>());
                    Assert.Equal("Café 東", row["address"].Value<string>());
                    Assert.Equal(JTokenType.String, row["alias"].Type);
                    Assert.Equal("2026-12-03T10:15:30Z", row["alias"].Value<string>());
                    Assert.Equal(0, row["lat"].Value<int>());
                    Assert.Equal(-0.1234567890123456789012345678m, row["lng"].Value<decimal>());
                    Assert.Equal("future_status", row["stop_status"].Value<string>());
                    Assert.Equal(0, row["stop_status_id"].Value<int>());
                    Assert.False(row["is_depot"].Value<bool>());
                    var values = Assert.IsType<JArray>(row["extra"]["values"]);
                    Assert.Equal(JTokenType.Null, values[0].Type);
                    Assert.False(values[1].Value<bool>());
                    Assert.Empty(Assert.IsType<JArray>(values[2]));
                    Assert.Empty(Assert.IsType<JObject>(values[3]));
                    AssertRequest(transport, id, cursor, limit);
                    Assert.Equal(cursor, parameters.Cursor);
                    Assert.Equal(limit, parameters.Limit);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnsetPaginationUsesServiceDefaults(bool nullParameters)
        {
            using (var transport = new DirectionsTransport("{\"data\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetRouteDirections(RouteId, nullParameters ? null : new RouteDirectionsParameters(), out var error);
                Assert.Null(error);
                Assert.Empty(result.Data);
                Assert.Null(result.Cursor);
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PaginationOptionsCanBeSuppliedIndependently(bool cursorOnly)
        {
            var parameters = new RouteDirectionsParameters
            {
                Cursor = cursorOnly ? 0L : (long?)null,
                Limit = cursorOnly ? (int?)null : 100
            };
            using (var transport = new DirectionsTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetRouteDirections(RouteId, parameters, out var error));
                Assert.Null(error);
                AssertRequest(transport, RouteId, parameters.Cursor, parameters.Limit);
            }
        }

        [Theory]
        [InlineData(-1L, null)]
        [InlineData(null, 0)]
        [InlineData(null, 301)]
        public void RejectsPaginationOutsideDocumentedBoundsBeforeTransport(long? cursor, int? limit)
        {
            using (var transport = new DirectionsTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetRouteDirections(RouteId, new RouteDirectionsParameters { Cursor = cursor, Limit = limit }, out var error));
                Assert.False(error.Status);
                Assert.Contains(cursor.HasValue ? "Cursor must be at least 0" : "Limit must be between 1 and 300",
                    Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("0123456789ABCDEF0123456789ABCDE")]
        [InlineData("0123456789ABCDEF0123456789ABCDEF0")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData("../0123456789ABCDEF0123456789ABCDEF?api_key=other")]
        public void RejectsInvalidRouteIdsBeforeTransport(string id)
        {
            using (var transport = new DirectionsTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetRouteDirections(id, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal route ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{\"data\":[],\"cursor\":null}")]
        [InlineData("{\"data\":null,\"cursor\":0}")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        public void PreservesEmptyMissingAndNullPageValues(string payload)
        {
            using (var transport = new DirectionsTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetRouteDirections(RouteId, null, out var error);
                Assert.Null(error);
                if (payload == "null" || payload == "") Assert.Null(result);
                else if (payload.Contains("[]"))
                {
                    Assert.Empty(result.Data);
                    Assert.Null(result.Cursor);
                }
                else
                {
                    Assert.Null(result.Data);
                    Assert.Equal(payload.Contains("\"cursor\":0") ? 0L : (long?)null, result.Cursor);
                }
                AssertRequest(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("http404")]
        [InlineData("http406")]
        [InlineData("http500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar-row")]
        public void RequestAndParsingFailuresKeepTheExistingErrorShape(string failure)
        {
            var payload = failure == "malformed" ? "{" : failure == "array" ? "[]" :
                failure == "scalar-row" ? "{\"data\":[42]}" : "{}";
            using (var transport = new DirectionsTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetRouteDirections(RouteId, null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure.StartsWith("http", StringComparison.Ordinal)) Assert.Contains(failure.Substring(4), message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, RouteId);
            }
        }

        [Fact]
        public void ExistingV4RouteDirectionsFlagKeepsItsEndpointAndResponse()
        {
            using (var transport = new DirectionsTransport("{\"route_id\":\"" + RouteId + "\",\"directions\":[]}"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var result = manager.GetRoute(new Route4MeSDK.QueryTypes.RouteParametersQuery
                {
                    RouteId = RouteId, Directions = true, ShiftByTimeZone = false
                }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(RouteId, result.RouteId);
                Assert.Empty(result.Directions);
                Assert.Equal(1, transport.AcquireCount);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api.v4/route.php", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(RouteId, query["route_id"]);
                Assert.Equal("1", query["directions"]);
                Assert.False(transport.HasBody);
            }
        }

        private static void AssertRequest(DirectionsTransport transport, string id, long? cursor = null, int? limit = null)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/routes/" + id + "/directions", transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1 + (cursor.HasValue ? 1 : 0) + (limit.HasValue ? 1 : 0), query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(cursor?.ToString(CultureInfo.InvariantCulture), query["cursor"]);
            Assert.Equal(limit?.ToString(CultureInfo.InvariantCulture), query["limit"]);
            if (cursor.HasValue) Assert.Single(query.GetValues("cursor"));
            if (limit.HasValue) Assert.Single(query.GetValues("limit"));
        }

        private sealed class DirectionsTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;

            internal DirectionsTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-route-directions.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport") return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure != null && failure.StartsWith("http", StringComparison.Ordinal)
                    ? (HttpStatusCode)int.Parse(failure.Substring(4), CultureInfo.InvariantCulture) : HttpStatusCode.OK;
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
