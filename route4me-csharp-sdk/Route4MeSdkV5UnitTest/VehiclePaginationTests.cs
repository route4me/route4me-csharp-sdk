using System;
using System.Collections.Generic;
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
    public class VehiclePaginationTests
    {
        private const string Key = "fixture key +/?&#% 雪";

        [Fact]
        public void ReadsLegacyPageAndPreservesTheCompleteEnvelope()
        {
            const string body = "{\"current_page\":0,\"data\":[{\"vehicle_type_id\":\"van\"},{\"vehicle_type_id\":7}]," +
                "\"total\":9007199254740993,\"next_page_url\":\"https://example.invalid/next\"," +
                "\"prev_page_url\":null,\"extra\":{\"date\":\"2030-01-02T03:04:05Z\"}}";
            using (var transport = new PaginationTransport(body))
            {
                var result = transport.Legacy.GetPaginatedVehicles(0, 9007199254740993L, out var error);

                Assert.Empty(error);
                Assert.Equal(0, (int)result["current_page"]);
                Assert.Equal("van", (string)result["data"][0]["vehicle_type_id"]);
                Assert.Equal(7, (int)result["data"][1]["vehicle_type_id"]);
                Assert.Equal(9007199254740993L, (long)result["total"]);
                Assert.Equal("https://example.invalid/next", (string)result["next_page_url"]);
                Assert.Equal(JTokenType.Null, result["prev_page_url"].Type);
                Assert.Equal(JTokenType.String, result["extra"]["date"].Type);
                Assert.False(transport.ResponseStream.CanRead);
                transport.AssertRequest("/modules/api/vehicles", new Dictionary<string, string>
                {
                    ["with_pagination"] = "true", ["page"] = "0", ["perPage"] = "9007199254740993"
                });
            }
        }

        [Fact]
        public void ReadsV5PageWithExplicitZeroAndIndexedSortPairs()
        {
            const string search = "van + /?& 雪";
            const string body = "{\"results\":[{\"vehicle_id\":\"fixture\",\"future\":1.1234567890123456789}]," +
                "\"next\":\"https://example.invalid/next\",\"extra\":false}";
            using (var transport = new PaginationTransport(body))
            {
                var sort = new[]
                {
                    new KeyValuePair<string, string>("vehicle_alias", "asc"),
                    new KeyValuePair<string, string>("vehicle_type_id", "desc")
                };
                var result = transport.V5.GetPaginatedVehicles(0, 9007199254740993UL, out var error, "all", search, sort);

                Assert.Null(error);
                Assert.Equal("fixture", (string)result["results"][0]["vehicle_id"]);
                Assert.Equal(1.1234567890123456789m, (decimal)result["results"][0]["future"]);
                Assert.Equal("https://example.invalid/next", (string)result["next"]);
                Assert.False((bool)result["extra"]);
                Assert.False(transport.ResponseStream.CanRead);
                transport.AssertRequest("/modules/api/v5.0/vehicles/paginate", new Dictionary<string, string>
                {
                    ["page"] = "0", ["per_page"] = "9007199254740993", ["show"] = "all", ["search_query"] = search,
                    ["order_by[0][0]"] = "vehicle_alias", ["order_by[0][1]"] = "asc",
                    ["order_by[1][0]"] = "vehicle_type_id", ["order_by[1][1]"] = "desc"
                });
            }
        }

        [Theory]
        [InlineData(Key)]
        [InlineData(null)]
        public void OmitsUnspecifiedLegacyPageOptions(string key)
        {
            using (var transport = new PaginationTransport("{\"data\":[]}", key: key))
            {
                var result = transport.Legacy.GetPaginatedVehicles(null, null, out var error);
                Assert.Empty(error);
                Assert.Empty((JArray)result["data"]);
                transport.AssertRequest("/modules/api/vehicles", new Dictionary<string, string> { ["with_pagination"] = "true" });
            }
        }

        [Theory]
        [InlineData(Key)]
        [InlineData(null)]
        public void OmitsUnspecifiedV5PageOptions(string key)
        {
            using (var transport = new PaginationTransport("{\"results\":[]}", key: key))
            {
                var result = transport.V5.GetPaginatedVehicles(null, null, out var error);
                Assert.Null(error);
                Assert.Empty((JArray)result["results"]);
                transport.AssertRequest("/modules/api/v5.0/vehicles/paginate", new Dictionary<string, string>());
            }
        }

        [Theory]
        [InlineData("archived")]
        [InlineData("Active")]
        public void RejectsUnsupportedV5StateBeforeSending(string state)
        {
            using (var transport = new PaginationTransport("{}"))
            {
                Assert.Null(transport.V5.GetPaginatedVehicles(1, 25, out var error, state));
                Assert.Contains("Select a vehicle state", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"fixture-private\":]}")]
        [InlineData("null")]
        public void ReportsInvalidLegacyEnvelope(string body)
        {
            using (var transport = new PaginationTransport(body))
            {
                Assert.Null(transport.Legacy.GetPaginatedVehicles(null, null, out var error));
                Assert.Equal("Legacy vehicle page response was not a JSON object.", error);
                Assert.Equal(1, transport.Calls);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"fixture-private\":]}")]
        public void ReportsInvalidV5Envelope(string body)
        {
            using (var transport = new PaginationTransport(body))
            {
                Assert.Null(transport.V5.GetPaginatedVehicles(null, null, out var error));
                Assert.Equal("V5 vehicle page response was not a JSON object.", Assert.Single(error.Messages["Error"]));
                Assert.Equal(1, transport.Calls);
            }
        }

        [Theory]
        [InlineData(404)]
        [InlineData(0)]
        public void ReturnsFixedLegacyTransportErrors(int status)
        {
            using (var transport = new PaginationTransport(Key, status))
            {
                Assert.Null(transport.Legacy.GetPaginatedVehicles(null, null, out var error));
                Assert.Equal("Legacy vehicle page request failed.", error);
                Assert.Equal(1, transport.Calls);
            }
        }

        [Theory]
        [InlineData(404)]
        [InlineData(0)]
        public void ReturnsFixedV5TransportErrors(int status)
        {
            using (var transport = new PaginationTransport(Key, status))
            {
                Assert.Null(transport.V5.GetPaginatedVehicles(null, null, out var error));
                Assert.Equal("V5 vehicle page request failed.", Assert.Single(error.Messages["Error"]));
                Assert.Equal(1, transport.Calls);
            }
        }

        private sealed class PaginationTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string body;
            private readonly int status;
            private readonly string key;
            private Uri uri;
            private HttpMethod method;
            private bool hasContent;
            private bool hasAuthorization;

            internal PaginationTransport(string body, int status = 200, string key = Key)
            {
                this.body = body;
                this.status = status;
                this.key = key;
                client = new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Legacy = new Route4MeManager(key, CreateHolder);
                V5 = new Route4MeManagerV5(key, CreateHolder);
            }

            internal Route4MeManager Legacy { get; }
            internal Route4MeManagerV5 V5 { get; }
            internal int Calls { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            private HttpClientHolder CreateHolder(string authority)
            {
                Assert.Equal("https://wh.route4me.com", authority);
                return new HttpClientHolder(client, "offline-vehicle-pagination.invalid");
            }

            internal void AssertRequest(string path, IDictionary<string, string> parameters)
            {
                Assert.Equal(1, Calls);
                Assert.Equal(HttpMethod.Get, method);
                Assert.Equal("https://wh.route4me.com", uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal(path, uri.AbsolutePath);
                Assert.False(hasContent);
                Assert.False(hasAuthorization);
                var query = HttpUtility.ParseQueryString(uri.Query, Encoding.UTF8);
                Assert.Equal(parameters.Count + (key == null ? 0 : 1), query.Count);
                if (key != null) Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
                foreach (var parameter in parameters)
                    Assert.Equal(parameter.Value, Assert.Single(query.GetValues(parameter.Key)));
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                uri = request.RequestUri;
                method = request.Method;
                hasContent = request.Content != null;
                hasAuthorization = request.Headers.Authorization != null;
                if (status == 0) throw new HttpRequestException(uri.ToString());

                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(body));
                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StreamContent(ResponseStream)
                });
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
