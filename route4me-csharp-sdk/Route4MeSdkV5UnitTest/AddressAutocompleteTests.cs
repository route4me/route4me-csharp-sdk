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
    public class AddressAutocompleteTests
    {
        [Theory]
        [InlineData(null, null)]
        [InlineData(null, false)]
        [InlineData(true, null)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        public void EncodesAddressAndForwardsOnlySuppliedFilters(bool? includeAddressBook, bool? includeOrders)
        {
            const string address = "12 Caf\u00e9 & Market + #4 /?include_orders=other";
            using (var transport = new RecordingTransport("[]"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);

                var result = manager.AutocompleteAddress(address, out var error, includeAddressBook, includeOrders);

                Assert.Empty(result);
                Assert.Equal(string.Empty, error);
                AssertAutocompleteRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(address, query["address"]);
                Assert.Equal(includeAddressBook.HasValue ? (includeAddressBook.Value ? "true" : "false") : null,
                    query["include_ab"]);
                Assert.Equal(includeOrders.HasValue ? (includeOrders.Value ? "true" : "false") : null,
                    query["include_orders"]);
                Assert.Equal(2 + (includeAddressBook.HasValue ? 1 : 0) + (includeOrders.HasValue ? 1 : 0), query.Count);
                Assert.True(transport.ResponseStream.WasDisposed);
            }
        }

        [Fact]
        public void PreservesPublishedSuggestionShapeAndAdditionalFields()
        {
            const string body = "[{\"key\":\"fixture-key\",\"name\":\"Caf\u00e9 Drive\","
                + "\"bbox\":[38.2498913,-77.5647182,38.2463374,-77.5683899],"
                + "\"coordinates\":{\"lat\":38.2477691,\"lng\":-77.5666956},"
                + "\"confidence\":\"medium\",\"type\":\"route\",\"countryRegion\":\"\","
                + "\"alias\":\"2026-12-03T00:00:00Z\",\"address_book_id\":null,\"memberFullName\":null,"
                + "\"curbside_coordinates\":{\"lat\":38.2477691,\"lng\":-77.5666956},"
                + "\"future_field\":{\"values\":[1,\"future\",null]}}]";
            using (var transport = new RecordingTransport(body))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);

                var result = manager.AutocompleteAddress("fixture address", out var error);

                Assert.Equal(string.Empty, error);
                var suggestion = Assert.Single(result);
                Assert.Equal("fixture-key", (string)suggestion["key"]);
                Assert.Equal("Caf\u00e9 Drive", (string)suggestion["name"]);
                Assert.Equal(new[] { 38.2498913, -77.5647182, 38.2463374, -77.5683899 },
                    suggestion["bbox"].ToObject<double[]>());
                Assert.Equal(38.2477691, (double)suggestion["coordinates"]["lat"]);
                Assert.Equal(-77.5666956, (double)suggestion["coordinates"]["lng"]);
                Assert.Equal("medium", (string)suggestion["confidence"]);
                Assert.Equal("route", (string)suggestion["type"]);
                Assert.Equal(string.Empty, (string)suggestion["countryRegion"]);
                Assert.Equal(JTokenType.String, suggestion["alias"].Type);
                Assert.Equal("2026-12-03T00:00:00Z", (string)suggestion["alias"]);
                Assert.Equal(JTokenType.Null, suggestion["address_book_id"].Type);
                Assert.Equal(JTokenType.Null, suggestion["memberFullName"].Type);
                Assert.True(JToken.DeepEquals(suggestion["coordinates"], suggestion["curbside_coordinates"]));
                Assert.Equal(1, (int)suggestion["future_field"]["values"][0]);
                Assert.Equal("future", (string)suggestion["future_field"]["values"][1]);
                Assert.Equal(JTokenType.Null, suggestion["future_field"]["values"][2].Type);
                AssertAutocompleteRequest(transport);
            }
        }

        [Theory]
        [InlineData("[]", false)]
        [InlineData("null", true)]
        public void PreservesEmptyAndNullJsonResponses(string body, bool isNull)
        {
            using (var transport = new RecordingTransport(body))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);

                var result = manager.AutocompleteAddress("fixture address", out var error);

                if (isNull) Assert.Null(result);
                else Assert.Empty(result);
                Assert.Equal(string.Empty, error);
                Assert.True(transport.ResponseStream.WasDisposed);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.BadRequest, "{\"errors\":[\"Fixture rejection\"]}")]
        [InlineData(HttpStatusCode.ServiceUnavailable, "Fixture unavailable")]
        [InlineData(HttpStatusCode.OK, "{invalid JSON")]
        [InlineData(HttpStatusCode.OK, "{\"unexpected\":\"object\"}")]
        public void HttpAndJsonFailuresReturnNullWithErrorText(HttpStatusCode status, string body)
        {
            using (var transport = new RecordingTransport(body, status))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);

                var result = manager.AutocompleteAddress("fixture address", out var error);

                Assert.Null(result);
                Assert.False(string.IsNullOrWhiteSpace(error));
                if (status != HttpStatusCode.OK) Assert.Contains(((int)status).ToString(), error);
                else Assert.True(transport.ResponseStream.WasDisposed);
                AssertAutocompleteRequest(transport);
            }
        }

        [Fact]
        public void TransportFailureUsesTheExistingErrorConvention()
        {
            using (var transport = new RecordingTransport(string.Empty, failRequest: true))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);

                var result = manager.AutocompleteAddress("fixture address", out var error);

                Assert.Null(result);
                Assert.Equal("Fixture connection failure", error);
                AssertAutocompleteRequest(transport);
            }
        }

        private static void AssertAutocompleteRequest(RecordingTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal("https://api.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/autocomplete.php", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HasRequestBody);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
        }

        private sealed class TrackingStream : MemoryStream
        {
            public TrackingStream(string body) : base(Encoding.UTF8.GetBytes(body)) { }
            public bool WasDisposed { get; private set; }

            protected override void Dispose(bool disposing)
            {
                WasDisposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class RecordingTransport : HttpMessageHandler
        {
            private readonly HttpStatusCode status;
            private readonly bool failRequest;
            private HttpClient client;
            private HttpResponseMessage response;

            public RecordingTransport(string body, HttpStatusCode status = HttpStatusCode.OK, bool failRequest = false)
            {
                this.status = status;
                this.failRequest = failRequest;
                ResponseStream = new TrackingStream(body);
            }

            public TrackingStream ResponseStream { get; }
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public Uri Uri { get; private set; }
            public HttpMethod Method { get; private set; }
            public bool HasRequestBody { get; private set; }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasRequestBody = request.Content != null;
                if (failRequest)
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture connection failure"));

                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                    ResponseStream.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
