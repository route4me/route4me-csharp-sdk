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
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class EndpointRoutingTests
    {
        [Fact]
        public void ListsTelematicsConnectionsAtTheConnectionsEndpoint()
        {
            using (var transport = new RecordingTransport("[{\"account_id\":\"account-one\"}]"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var result = manager.GetTelematicsConnections(
                    new TelematicsVendorParameters { ApiToken = "fixture-token", MemberID = 42 }, out var error);

                Assert.True(string.IsNullOrEmpty(error), error);
                Assert.Equal("account-one", Assert.Single(result).AccountId);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal("/api.v4/telematics/connections.php", transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Null(transport.Body);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("fixture-token", query["api_token"]);
                Assert.Equal("42", query["member_id"]);
            }
        }

        [Fact]
        public void ListsLegacyTelematicsConnectionsWithTheMemberTokenOnly()
        {
            const string token = "fixture-token +/?&= café 日本語";
            using (var transport = new RecordingTransport("[{\"account_id\":\"account-one\"}]"))
            {
                var manager = new Route4MeManager(null, transport.Acquire);
                var connections = manager.GetTelematicsConnections(
                    new TelematicsVendorParameters { ApiToken = token }, out var error);

                Assert.True(string.IsNullOrEmpty(error));
                Assert.Equal("account-one", Assert.Single(connections).AccountId);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal("/api.v4/telematics/connections.php", transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Null(transport.Body);
                Assert.Empty(transport.Uri.Fragment);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("api_token", Assert.Single(query.AllKeys));
                Assert.Equal(token, Assert.Single(query.GetValues("api_token")));
            }
        }

        [Fact]
        public void ReadsOneLegacyTelematicsConnectionWithBothTokens()
        {
            const string apiToken = "fixture-token +/?&= café";
            const string connectionToken = "fixture-connection%2F /?#&= 日本語";
            using (var transport = new RecordingTransport("{\"account_id\":\"account-one\"}"))
            {
                var manager = new Route4MeManager(null, transport.Acquire);
                var connection = manager.GetTelematicsConnection(apiToken, connectionToken, out var error);

                Assert.True(string.IsNullOrEmpty(error));
                Assert.NotNull(connection);
                Assert.Equal("account-one", connection.AccountId);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal("/api.v4/telematics/connections.php", transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Null(transport.Body);
                Assert.Empty(transport.Uri.Fragment);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal(apiToken, Assert.Single(query.GetValues("api_token")));
                Assert.Equal(connectionToken, Assert.Single(query.GetValues("connection_token")));
            }
        }

        [Theory]
        [InlineData("update-destination")]
        [InlineData("add-destinations")]
        [InlineData("add-orders")]
        [InlineData("run-v5")]
        public void OptimizationOperationsUseTheExistingOptimizationEndpoint(string operation)
        {
            const string response = "{\"optimization_problem_id\":\"optimization-one\",\"addresses\":[{\"route_destination_id\":17,\"address\":\"15 Main Street\"}]}";
            using (var transport = new RecordingTransport(response))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var address = new Address
                {
                    OptimizationProblemId = "optimization-one", RouteDestinationId = 17,
                    AddressString = "15 Main Street"
                };
                string error;
                switch (operation)
                {
                    case "update-destination":
                        var updated = manager.UpdateOptimizationDestination(address, out error);
                        Assert.NotNull(updated);
                        Assert.Equal(17, updated.RouteDestinationId);
                        break;
                    case "add-destinations":
                        var ids = manager.AddOptimizationDestinations("optimization-one", new[] { address }, out error);
                        Assert.Equal(17, Assert.Single(ids));
                        break;
                    case "add-orders":
                        var optimization = manager.AddOrdersToOptimization(
                            new OptimizationParameters { OptimizationProblemID = "optimization-one" },
                            new[] { address }, new RouteParameters(), out error);
                        Assert.NotNull(optimization);
                        Assert.Equal(17, Assert.Single(optimization.Addresses).RouteDestinationId);
                        break;
                    default:
                        var managerV5 = new Route4MeManagerV5("fixture-key", transport.Acquire);
                        var result = managerV5.RunOptimization(
                            new Route4MeSDK.QueryTypes.V5.OptimizationParameters
                            {
                                OptimizationProblemID = "optimization-one"
                            }, out var resultResponse);
                        Assert.Null(resultResponse);
                        Assert.NotNull(result);
                        Assert.Equal(17, Assert.Single(result.Addresses).RouteDestinationId);
                        error = null;
                        break;
                }

                Assert.True(string.IsNullOrEmpty(error), error);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal("/api.v4/optimization_problem.php", transport.Uri.AbsolutePath);
                Assert.Equal(operation == "run-v5" ? HttpMethod.Post : HttpMethod.Put, transport.Method);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("optimization-one", query["optimization_problem_id"]);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.NotNull(JObject.Parse(transport.Body));
            }
        }

        private sealed class RecordingTransport : HttpMessageHandler
        {
            private readonly string responseBody;
            private HttpClient client;
            private HttpResponseMessage response;

            public RecordingTransport(string responseBody)
            {
                this.responseBody = responseBody;
            }

            public string Authority { get; private set; }
            public Uri Uri { get; private set; }
            public HttpMethod Method { get; private set; }
            public string Body { get; private set; }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Uri = request.RequestUri;
                Method = request.Method;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(responseBody)))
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
