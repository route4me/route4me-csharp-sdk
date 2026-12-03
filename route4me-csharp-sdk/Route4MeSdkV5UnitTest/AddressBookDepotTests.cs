using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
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
                Assert.Equal(12, depots[0].AddressId);
                Assert.Equal("West depot", depots[0].AddressAlias);
                Assert.Equal("Fixture address", depots[0].Address1);
                Assert.Equal(40.5, depots[0].CachedLat);
                Assert.Equal(-73.25, depots[0].CachedLng);
                Assert.True(depots[0].EligibleDepot);
                Assert.False(depots[0].EligiblePickup);
                var data = Assert.IsType<Dictionary<string, string>>(depots[0].AddressCustomData);
                Assert.Equal("west", data["door"]);
                Assert.Null(data["instructions"]);
                Assert.Equal(7, depots[0].IsAssigned.MemberId);
                Assert.Equal("Fixture", depots[0].IsAssigned.MemberFirstName);
                Assert.Equal(13, depots[1].AddressId);
                Assert.Null(depots[1].EligibleDepot);
                Assert.Null(depots[1].AddressCustomData);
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
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            using (var transport = new DepotTransport("{\"unexpected\":\"object\"}", failure))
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
