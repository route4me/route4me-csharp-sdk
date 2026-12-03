using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OptimizationExamplesTests
    {
        private const string OptimizationId = "example optimization+1";
        private const string AddressText = "717 5th Ave, New York, NY";

        [Fact]
        public void AddDestinationsReturnsTheRequestedStopId()
        {
            var handler = new RecordingHandler("{\"addresses\":[{\"address\":\"Other stop\",\"route_destination_id\":5}," +
                "{\"address\":\"717 5th Ave, New York, NY\",\"route_destination_id\":42}]}");
            using (var client = CreateClient(handler))
            {
                var destinations = new[]
                {
                    new Address { AddressString = AddressText, Latitude = 40.7669692, Longitude = -73.9693864 }
                };

                var ids = CreateManager(client).AddOptimizationDestinations(OptimizationId, destinations, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(new int?[] { 42 }, ids);
                Assert.Equal(HttpMethod.Put, handler.Method);
                AssertOptimizationRequest(handler.RequestUri);
                var address = Assert.Single((JArray)JObject.Parse(handler.Body)["addresses"]);
                Assert.Equal(AddressText, (string)address["address"]);
                Assert.Equal(40.7669692, (double)address["lat"]);
                Assert.Equal(-73.9693864, (double)address["lng"]);
            }
        }

        [Fact]
        public void AddDestinationsReportsAnHttpFailure()
        {
            var handler = new RecordingHandler("{\"message\":\"Invalid optimization request\"}", HttpStatusCode.BadRequest);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).AddOptimizationDestinations(OptimizationId,
                    new[] { new Address { AddressString = AddressText } }, out var error);

                Assert.Null(result);
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.Equal(HttpMethod.Put, handler.Method);
            }
        }

        [Fact]
        public void GetRouteIdReturnsTheFirstRoute()
        {
            var handler = new RecordingHandler("{\"routes\":[{\"route_id\":\"first\"},{\"route_id\":\"second\"}]}");
            using (var client = CreateClient(handler))
            {
                Assert.Equal("first", CreateManager(client).GetRouteId(OptimizationId, out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(HttpMethod.Get, handler.Method);
                AssertOptimizationRequest(handler.RequestUri);
                Assert.Equal("1", HttpUtility.ParseQueryString(handler.RequestUri.Query)["wait_for_final_state"]);
                Assert.Null(handler.Body);
            }
        }

        [Fact]
        public void GetRouteIdReturnsNullWhenThereAreNoRoutes()
        {
            var handler = new RecordingHandler("{\"routes\":[]}");
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).GetRouteId(OptimizationId, out var error));
                Assert.Equal(string.Empty, error);
            }
        }

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };
        }

        private static Route4MeManager CreateManager(HttpClient client)
        {
            return new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
        }

        private static void AssertOptimizationRequest(Uri uri)
        {
            Assert.Equal("/api.v4/optimization_problem.php", uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(uri.Query);
            Assert.Equal("fixture", query["api_key"]);
            Assert.Equal(OptimizationId, query["optimization_problem_id"]);
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string json;
            private readonly HttpStatusCode status;

            internal RecordingHandler(string json, HttpStatusCode status = HttpStatusCode.OK)
            {
                this.json = json;
                this.status = status;
            }

            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal string Body { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Method = request.Method;
                RequestUri = request.RequestUri;
                if (request.Content != null)
                    Body = await request.Content.ReadAsStringAsync();

                return new HttpResponseMessage(status)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            }
        }
    }
}
