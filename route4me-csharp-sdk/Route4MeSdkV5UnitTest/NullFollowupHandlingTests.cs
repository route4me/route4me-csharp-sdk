using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class NullFollowupHandlingTests
    {
        [Theory]
        [InlineData("route")]
        [InlineData("initial")]
        [InlineData("addresses")]
        [InlineData("initial-addresses")]
        [InlineData("both-addresses")]
        public void RouteComparisonRejectsMissingInputsWithoutRequests(string missing)
        {
            var manager = NoRequestsManager();
            var route = NewRoute("Original");
            var initial = NewRoute("Original");
            if (missing == "route") route = null;
            if (missing == "initial") initial = null;
            if (missing == "addresses" || missing == "both-addresses") route.Addresses = null;
            if (missing == "initial-addresses" || missing == "both-addresses") initial.Addresses = null;

            Assert.Null(manager.UpdateRoute(route, initial, out var error));
            Assert.Equal(missing == "initial" ? "An initial route should be specified" :
                missing == "route" ? "A route should be specified" :
                    "The initial and modified route addresses should be specified", error);
        }

        [Fact]
        public void IdenticalAddressesReturnTheUnchangedRouteWithoutRequests()
        {
            var route = NewRoute("Original");
            var initial = NewRoute("Original");
            var differences = R4MeUtils.GetPropertiesWithDifferentValues(route.Addresses[0], initial.Addresses[0], out var comparisonError);
            Assert.Empty(differences);
            Assert.Equal(string.Empty, comparisonError);
            Assert.Same(initial, NoRequestsManager().UpdateRoute(route, initial, out var error));
            Assert.Equal(string.Empty, error);
            Assert.Equal("Original", initial.Addresses[0].Alias);
        }

        [Fact]
        public void EmptyAddressArraysRemainValid()
        {
            var route = new DataObjectRoute { RouteId = "fixture", Addresses = Array.Empty<Address>() };
            var initial = new DataObjectRoute { RouteId = "fixture", Addresses = Array.Empty<Address>() };
            Assert.Same(initial, NoRequestsManager().UpdateRoute(route, initial, out var error));
            Assert.Equal(string.Empty, error);
        }

        [Theory]
        [InlineData("success")]
        [InlineData("null")]
        [InlineData("failure")]
        public void AddressUpdatePreservesSuccessOrReturnsTheOriginalFailure(string outcome)
        {
            var payload = outcome == "failure" ? "{\"errors\":[\"Fixture rejection\"]}" :
                outcome == "null" ? "null" : "{\"route_destination_id\":7,\"alias\":\"Changed\",\"is_depot\":true,\"sequence_no\":99}";
            using (var transport = new FixtureTransport(payload, outcome == "failure"))
            {
                var manager = new Route4MeManager("fixture", transport.Acquire);
                var route = NewRoute("Changed");
                var initial = NewRoute("Original");
                var result = manager.UpdateRoute(route, initial, out var error);

                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Put, transport.Method);
                Assert.Contains("Changed", transport.Body);
                if (outcome == "success")
                {
                    Assert.Same(initial, result);
                    Assert.Equal("Changed", result.Addresses[0].Alias);
                    Assert.Equal(1, result.Addresses[0].SequenceNo);
                    Assert.False(result.Addresses[0].IsDepot);
                    Assert.Equal(string.Empty, error);
                }
                else
                {
                    Assert.Null(result);
                    Assert.Equal(outcome == "failure" ? "Fixture rejection" : string.Empty, error);
                    Assert.Equal("Original", initial.Addresses[0].Alias);
                }
            }
        }

        [Theory]
        [InlineData("custom-data")]
        [InlineData("telematics-update")]
        [InlineData("team-member")]
        [InlineData("connection")]
        public void NullParametersReturnValidationErrorsWithoutRequests(string operation)
        {
            var legacy = NoRequestsManager();
            var manager = new Route4MeManagerV5("fixture", _ => throw new InvalidOperationException("Unexpected request."));
            if (operation == "custom-data")
            {
                Assert.Null(legacy.UpdateRouteCustomData(null, new Dictionary<string, string>(), out var error));
                Assert.Equal("The route parameters should be specified", error);
            }
            else if (operation == "telematics-update")
            {
                Assert.Null(legacy.UpdateTelematicsConnection("fixture", "connection", null, out var error));
                Assert.Equal("The connection parameters should be specified", error);
            }
            else
            {
                Route4MeSDK.DataTypes.V5.ResultResponse error;
                object result = operation == "team-member"
                    ? (object)manager.CreateTeamMember(null, out error)
                    : manager.GetTelematicsConnectionByToken(null, out error);
                Assert.Null(result);
                Assert.False(error.Status);
                Assert.Single(error.Messages);
                Assert.Equal(operation == "team-member" ? "The member parameters are not specified" :
                    "The connection parameters are not specified", Assert.Single(error.Messages["Error"]));
            }
        }

        [Theory]
        [InlineData("null", false, 0)]
        [InlineData("{}", false, 0)]
        [InlineData("{\"data\":null}", false, 0)]
        [InlineData("{\"data\":[]}", false, 0)]
        [InlineData("{\"data\":[{}]}", false, 1)]
        [InlineData("{\"errors\":[\"Fixture rejection\"]}", true, 0)]
        public void LocationHistoryHandlesMissingDataAndPreservesRecords(string payload, bool failure, int count)
        {
            using (var transport = new FixtureTransport(payload, failure))
            {
                var manager = new Route4MeManager("fixture", transport.Acquire);
                var result = manager.GetDeviceLocationHistory(new GPSParameters(), out var error);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Get, transport.Method);
                if (count == 0) Assert.Null(result);
                else Assert.Single(result.Data);
                if (failure) Assert.Contains("400", error);
                else Assert.Equal(string.Empty, error);
            }
        }

        [Theory]
        [InlineData("move", "success")]
        [InlineData("move", "false")]
        [InlineData("move", "null")]
        [InlineData("move", "failure")]
        [InlineData("avoidance", "success")]
        [InlineData("avoidance", "false")]
        [InlineData("avoidance", "null")]
        [InlineData("avoidance", "failure")]
        public void BooleanWrappersPreserveSuccessAndFailureResults(string operation, string outcome)
        {
            var payload = outcome == "failure" ? "{\"errors\":[\"Fixture rejection\"]}" : outcome == "null" ? "null" :
                operation == "move" ? outcome == "success" ? "{\"success\":true}" : "{\"success\":false,\"error\":\"Fixture rejection\"}" :
                    outcome == "success" ? "{\"status\":true}" : "{\"status\":false}";
            using (var transport = new FixtureTransport(payload, outcome == "failure"))
            {
                var manager = new Route4MeManager("fixture", transport.Acquire);
                string error;
                var result = operation == "move"
                    ? manager.MoveDestinationToRoute("fixture", 7, 8, out error)
                    : manager.DeleteAvoidanceZone(new AvoidanceZoneQuery(), out error);
                Assert.Equal(outcome == "success", result);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(operation == "move" ? HttpMethod.Post : HttpMethod.Delete, transport.Method);
                Assert.Equal(outcome == "failure" || operation == "move" && outcome == "false" ?
                    "Fixture rejection" : string.Empty, error);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MissingRequestBodyDoesNotMaskMalformedErrorResponse(bool asynchronous)
        {
            using (var transport = new FixtureTransport("not a JSON response", true) { EmptyRequestContext = true })
            {
                var manager = new Route4MeManager("fixture", transport.Acquire);
                string error;
                var result = asynchronous
                    ? manager.RunAsyncOptimization(new OptimizationParameters(), out error)
                    : manager.GetJsonObjectFromAPI<DataObject>(new GenericParameters(), "https://offline.invalid/request",
                        HttpMethodType.Post, out error);
                Assert.Null(result);
                Assert.Equal("Fixture rejection", error);
                Assert.Equal(1, transport.RequestCount);
            }
        }

        private static DataObjectRoute NewRoute(string alias)
        {
            return new DataObjectRoute
            {
                RouteId = "fixture",
                Addresses = new[] { new Address { RouteDestinationId = 7, SequenceNo = 1, IsDepot = false, Alias = alias } }
            };
        }

        private static Route4MeManager NoRequestsManager()
        {
            return new Route4MeManager("fixture", _ => throw new InvalidOperationException("Unexpected request."));
        }

        private sealed class FixtureTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly bool failure;
            private HttpClient client;
            private HttpResponseMessage response;
            private HttpRequestMessage context;
            public bool EmptyRequestContext { get; set; }
            public int RequestCount { get; private set; }
            public HttpMethod Method { get; private set; }
            public string Body { get; private set; }

            public FixtureTransport(string payload, bool failure)
            {
                this.payload = payload;
                this.failure = failure;
            }

            public HttpClientHolder Acquire(string authority)
            {
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (EmptyRequestContext) context = new HttpRequestMessage(request.Method, request.RequestUri);
                response = new HttpResponseMessage(failure ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload))),
                    ReasonPhrase = failure ? "Fixture rejection" : "OK",
                    RequestMessage = EmptyRequestContext ? context : request
                };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    context?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
