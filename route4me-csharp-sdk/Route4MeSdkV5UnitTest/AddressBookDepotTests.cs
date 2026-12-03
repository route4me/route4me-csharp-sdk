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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookDepotTests
    {
        [Fact]
        public void RetrievesDepotArrayWithEligibilityAndCustomData()
        {
            const string payload = "[{\"address_id\":12,\"address_alias\":\"West depot\"," +
                "\"address_1\":\"Fixture address\",\"cached_lat\":40.5,\"cached_lng\":-73.25," +
                "\"eligible_depot\":true,\"eligible_pickup\":false," +
                "\"address_custom_data\":{\"door\":\"west\",\"instructions\":null}," +
                "\"assigned_to\":{\"member_id\":7,\"member_first_name\":\"Fixture\"}}," +
                "{\"address_id\":13,\"address_alias\":\"Second depot\"}]";
            using (var transport = new DepotTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var depots = manager.GetDepotsFromAddressBook(out var error);

                Assert.Null(error);
                Assert.Equal(2, depots.Length);
                Assert.Equal(12, depots[0]["address_id"].Value<int>());
                Assert.Equal("West depot", depots[0]["address_alias"].Value<string>());
                Assert.Equal("Fixture address", depots[0]["address_1"].Value<string>());
                Assert.Equal(40.5, depots[0]["cached_lat"].Value<double>());
                Assert.Equal(-73.25, depots[0]["cached_lng"].Value<double>());
                Assert.True(depots[0]["eligible_depot"].Value<bool>());
                Assert.False(depots[0]["eligible_pickup"].Value<bool>());
                var data = Assert.IsType<JObject>(depots[0]["address_custom_data"]);
                Assert.Equal("west", data["door"].Value<string>());
                Assert.Equal(JTokenType.Null, data["instructions"].Type);
                Assert.Equal(7, depots[0]["assigned_to"]["member_id"].Value<int>());
                Assert.Equal("Fixture", depots[0]["assigned_to"]["member_first_name"].Value<string>());
                Assert.Equal(13, depots[1]["address_id"].Value<int>());
                Assert.Null(depots[1]["eligible_depot"]);
                Assert.Null(depots[1]["address_custom_data"]);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void PreservesMixedScheduleBlacklistAndFutureFields()
        {
            const string payload = "[{\"address_id\":12,\"schedule_blacklist\":[\"2026-12-05\"," +
                "[\"2026-12-10\",\"2026-12-12\"]],\"future_row_field\":{" +
                "\"observed_at\":\"2026-12-24T17:00:00+02:00\"," +
                "\"values\":[3,true,null,{\"slot\":\"west\"}]}}]";
            using (var transport = new DepotTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var depots = manager.GetDepotsFromAddressBook(out var error);

                Assert.Null(error);
                var depot = Assert.Single(depots);
                var blacklist = Assert.IsType<JArray>(depot["schedule_blacklist"]);
                Assert.Equal(2, blacklist.Count);
                Assert.Equal(JTokenType.String, blacklist[0].Type);
                Assert.Equal("2026-12-05", blacklist[0].Value<string>());
                var range = Assert.IsType<JArray>(blacklist[1]);
                Assert.Equal(2, range.Count);
                Assert.Equal(JTokenType.String, range[0].Type);
                Assert.Equal("2026-12-10", range[0].Value<string>());
                Assert.Equal(JTokenType.String, range[1].Type);
                Assert.Equal("2026-12-12", range[1].Value<string>());
                var future = Assert.IsType<JObject>(depot["future_row_field"]);
                Assert.Equal(JTokenType.String, future["observed_at"].Type);
                Assert.Equal("2026-12-24T17:00:00+02:00", future["observed_at"].Value<string>());
                var values = Assert.IsType<JArray>(future["values"]);
                Assert.Equal(4, values.Count);
                Assert.Equal(3, values[0].Value<int>());
                Assert.True(values[1].Value<bool>());
                Assert.Equal(JTokenType.Null, values[2].Type);
                Assert.Equal("west", values[3]["slot"].Value<string>());
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("null")]
        public void PreservesEmptyAndNullResponseShapes(string payload)
        {
            using (var transport = new DepotTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var depots = manager.GetDepotsFromAddressBook(out var error);

                Assert.Null(error);
                if (payload == "[]") Assert.Empty(depots);
                else Assert.Null(depots);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("malformed")]
        [InlineData("invalid-json")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "invalid-json" ? "[" : "{\"unexpected\":\"object\"}";
            using (var transport = new DepotTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetDepotsFromAddressBook(out var error));

                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("400", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        private static void AssertRequest(DepotTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-book/addresses/depots", transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.False(transport.HasBody);
        }

        private sealed class DepotTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public bool HasBody { get; private set; }

            public DepotTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            public HttpClientHolder Acquire(string authority)
            {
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
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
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
