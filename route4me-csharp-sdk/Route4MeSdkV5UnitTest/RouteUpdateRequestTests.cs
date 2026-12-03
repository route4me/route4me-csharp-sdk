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
using Route4MeSDK.DataTypes;
using Route4MeSDKLibrary;
using Xunit;
using V5Models = Route4MeSDK.DataTypes.V5;

namespace Route4MeSdkV5UnitTest
{
    public class RouteUpdateRequestTests
    {
        [Theory]
        [InlineData(2, true, false, true, true)]
        [InlineData(2, false, true, true, true)]
        [InlineData(2, false, false, true, false)]
        [InlineData(1, true, false, false, true)]
        public void LegacyRouteDiffIncludesEveryChangedResequenceField(int sequence, bool depot, bool wasDepot,
            bool sendsSequence, bool sendsDepot)
        {
            var initial = new DataObjectRoute { RouteId = "fixture", Addresses = new[] { Stop(1, wasDepot) } };
            var changed = new DataObjectRoute { RouteId = "fixture", Addresses = new[] { Stop(sequence, depot) } };
            var handler = new RouteHandler(R4MeUtils.SerializeObjectToJson(changed));
            using (var client = NewClient(handler))
            {
                var manager = new Route4MeManager("fixture-key", _ => new HttpClientHolder(client, "offline.invalid"));
                Assert.NotNull(manager.UpdateRoute(changed, initial, out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(1, handler.Count);
                Assert.Equal(HttpMethod.Put, handler.Method);
                Assert.Equal("/api.v4/route.php", handler.Uri.AbsolutePath);
                Assert.Equal("fixture", HttpUtility.ParseQueryString(handler.Uri.Query)["route_id"]);
                var address = Assert.Single((JArray)JObject.Parse(handler.Body)["addresses"]);
                Assert.Equal(17, (int)address["route_destination_id"]);
                Assert.Equal(sendsSequence ? (int?)sequence : null, (int?)address["sequence_no"]);
                Assert.Equal(sendsDepot ? (bool?)depot : null, (bool?)address["is_depot"]);
            }
        }

        [Fact]
        public void V5RouteUpdateKeepsParametersAndAddressesInTheJsonBody()
        {
            var handler = new RouteHandler("{\"route_id\":\"fixture\"}");
            using (var client = NewClient(handler))
            {
                var manager = new Route4MeManagerV5("fixture-key", _ => new HttpClientHolder(client, "offline.invalid"));
                var route = new V5Models.DataObjectRoute
                {
                    RouteID = "fixture",
                    Parameters = new V5Models.RouteParameters { RouteName = "updated route" },
                    Addresses = new[] { new V5Models.Address { RouteDestinationId = 17, AddressString = "15 Main St" } }
                };
#pragma warning disable CS0618
                Assert.NotNull(manager.UpdateRoute(route, out var error));
#pragma warning restore CS0618
                Assert.Null(error);
                Assert.Equal(HttpMethod.Put, handler.Method);
                Assert.Equal("/modules/api/v5.0/routes", handler.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(handler.Uri.Query);
                Assert.Equal("fixture", query["route_id"]);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(2, query.Count);
                var body = JObject.Parse(handler.Body);
                Assert.Null(body["route_id"]);
                Assert.Equal("updated route", (string)body["parameters"]["route_name"]);
                Assert.Equal("15 Main St", (string)Assert.Single((JArray)body["addresses"])["address"]);
            }
        }

        private static Address Stop(int sequence, bool depot) => new Address
        {
            RouteDestinationId = 17, SequenceNo = sequence, IsDepot = depot, AddressString = "15 Main St"
        };

        private static HttpClient NewClient(RouteHandler handler) =>
            new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };

        private sealed class RouteHandler : HttpMessageHandler
        {
            private readonly string response;
            internal RouteHandler(string response) { this.response = response; }
            internal int Count;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Count++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(response)))
                };
            }
        }
    }
}
