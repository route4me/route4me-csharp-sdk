using System;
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
    public class AddressBookExamplesTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void BatchCreateSendsContactsAndReadsTheStatus(bool status)
        {
            using (var transport = new ExampleTransport(status ? "{\"status\":true}" : "{\"status\":false}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.BatchCreateAdressBookContacts(CreateBatchRequest(), null, out var error);

                Assert.Null(error);
                Assert.NotNull(response);
                Assert.Equal(status, response.status);
                AssertRequest(transport, "/addresses/batch-create");
                var body = JObject.Parse(transport.Body);
                Assert.Single(body);
                var rows = Assert.IsType<JArray>(body["data"]);
                Assert.Equal(2, rows.Count);
                Assert.Equal("717 5th Ave, New York, NY", (string)rows[0]["address_1"]);
                Assert.Equal("Batch example one", (string)rows[0]["address_alias"]);
                Assert.Equal(40.7669692, (double)rows[0]["cached_lat"]);
                Assert.Equal(-73.9693864, (double)rows[0]["cached_lng"]);
                Assert.Equal("350 5th Ave, New York, NY", (string)rows[1]["address_1"]);
                Assert.Equal("Batch example two", (string)rows[1]["address_alias"]);
                Assert.Equal(40.7484, (double)rows[1]["cached_lat"]);
                Assert.Equal(-73.9857, (double)rows[1]["cached_lng"]);
                foreach (var row in rows)
                {
                    Assert.Equal("DELIVERY", (string)row["address_stop_type"]);
                    Assert.Equal((double)row["cached_lat"], (double)row["curbside_lat"]);
                    Assert.Equal((double)row["cached_lng"], (double)row["curbside_lng"]);
                }
            }
        }

        [Fact]
        public void BatchCreateReportsValidationErrors()
        {
            const string payload = "{\"status\":false,\"code\":406,\"messages\":{\"data\":[\"Fixture rejected\"]}}";
            using (var transport = new ExampleTransport(payload, HttpStatusCode.NotAcceptable))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.BatchCreateAdressBookContacts(CreateBatchRequest(), null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["data"]));
                AssertRequest(transport, "/addresses/batch-create");
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("[\"2026-12-03\",\"2026-12-04\"]")]
        public void LookupSendsIdsAndReadsContactsWithSupportedBlacklists(string blacklist)
        {
            var payload = "{\"results\":[{\"address_id\":123,\"address_alias\":\"First\"," +
                "\"address_1\":\"717 5th Ave, New York, NY\",\"cached_lat\":40.7669692,\"cached_lng\":-73.9693864," +
                "\"schedule_blacklist\":" + blacklist + "},{\"address_id\":456,\"address_alias\":\"Second\"," +
                "\"address_1\":\"350 5th Ave, New York, NY\",\"cached_lat\":40.7484,\"cached_lng\":-73.9857}],\"total\":2}";
            var ids = new[] { 123, 456 };
            using (var transport = new ExampleTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAddressBookContactsByIds(ids, out var error);

                Assert.Null(error);
                Assert.Equal(2, response.Total);
                Assert.Equal(2, response.Results.Length);
                var first = response.Results[0];
                Assert.Equal(123, first.AddressId);
                Assert.Equal("First", first.AddressAlias);
                Assert.Equal("717 5th Ave, New York, NY", first.Address1);
                Assert.Equal(40.7669692, first.CachedLat);
                Assert.Equal(-73.9693864, first.CachedLng);
                Assert.Equal(blacklist == "[]" ? new string[0] : new[] { "2026-12-03", "2026-12-04" }, first.ScheduleBlacklist);
                Assert.Equal(456, response.Results[1].AddressId);
                Assert.Equal("Second", response.Results[1].AddressAlias);
                Assert.Equal(new[] { 123, 456 }, ids);
                AssertLookupRequest(transport);
            }
        }

        [Theory]
        [InlineData("{\"results\":[],\"total\":0}")]
        [InlineData("{\"results\":null,\"total\":0}")]
        public void LookupHandlesNoContacts(string payload)
        {
            using (var transport = new ExampleTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAddressBookContactsByIds(new[] { 123, 456 }, out var error);
                Assert.Null(error);
                Assert.NotNull(response);
                Assert.Equal(0, response.Total);
                if (payload.Contains("[]")) Assert.Empty(response.Results);
                else Assert.Null(response.Results);
                AssertLookupRequest(transport);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("nested-blacklist")]
        public void LookupReportsRequestAndUnsupportedBlacklistErrors(string failure)
        {
            var payload = failure == "nested-blacklist"
                ? "{\"results\":[{\"address_id\":123,\"schedule_blacklist\":[[\"2026-12-03\",\"2026-12-04\"]]}],\"total\":1}"
                : "{\"status\":false,\"code\":404,\"messages\":[\"Fixture missing\"]}";
            using (var transport = new ExampleTransport(payload,
                failure == "http" ? HttpStatusCode.NotFound : HttpStatusCode.OK, failure == "transport"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBookContactsByIds(new[] { 123, 456 }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.NotNull(error.Messages);
                Assert.NotEmpty(error.Messages);
                if (failure == "transport") Assert.Contains("Fixture transport failed", Assert.Single(error.Messages["Error"]));
                AssertLookupRequest(transport);
            }
        }

        private static Route4MeManagerV5.BatchCreatingAddressBookContactsRequest CreateBatchRequest()
        {
            return new Route4MeManagerV5.BatchCreatingAddressBookContactsRequest
            {
                Data = new[]
                {
                    new AddressBookContact
                    {
                        AddressAlias = "Batch example one", Address1 = "717 5th Ave, New York, NY",
                        CachedLat = 40.7669692, CachedLng = -73.9693864,
                        CurbsideLat = 40.7669692, CurbsideLng = -73.9693864, AddressStopType = "DELIVERY"
                    },
                    new AddressBookContact
                    {
                        AddressAlias = "Batch example two", Address1 = "350 5th Ave, New York, NY",
                        CachedLat = 40.7484, CachedLng = -73.9857,
                        CurbsideLat = 40.7484, CurbsideLng = -73.9857, AddressStopType = "DELIVERY"
                    }
                }
            };
        }

        private static void AssertLookupRequest(ExampleTransport transport)
        {
            AssertRequest(transport, "/addresses/show");
            var body = JObject.Parse(transport.Body);
            Assert.Single(body);
            Assert.Equal(new[] { 123, 456 }, body["address_ids"].ToObject<int[]>());
        }

        private static void AssertRequest(ExampleTransport transport, string endpoint)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-book" + endpoint, transport.RequestUri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.NotNull(transport.Body);
        }

        private sealed class ExampleTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly bool transportFailure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri RequestUri;
            internal string Body;
            internal string ContentType;

            internal ExampleTransport(string payload, HttpStatusCode status = HttpStatusCode.OK, bool transportFailure = false)
            {
                this.payload = payload;
                this.status = status;
                this.transportFailure = transportFailure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-address-book-example.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType.MediaType;
                }
                if (transportFailure) throw new HttpRequestException("Fixture transport failed");
                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return response;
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
