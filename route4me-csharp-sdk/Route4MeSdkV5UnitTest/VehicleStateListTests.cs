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
    public class VehicleStateListTests
    {
        private const string Key = "fixture /?&=#%+ 雪";

        [Theory]
        [InlineData("active")]
        [InlineData("all")]
        [InlineData("pending")]
        [InlineData("deleted")]
        public void ReadsTheCompleteV5VehicleEnvelopeForEachDocumentedState(string state)
        {
            const string payload = "{\"results\":[{\"vehicle_id\":\"fixture\",\"member_id\":9007199254740993," +
                "\"is_deleted\":false,\"timestamp_added\":\"2030-01-02T03:04:05Z\"," +
                "\"vehicle_cost_new\":0.1234567890123456789012345678},null]," +
                "\"extra\":{\"unknown\":[true,null],\"next\":\"https://example.invalid/unused\"}}";
            using (var transport = new StateTransport(payload))
            {
                var result = transport.Manager.GetVehiclesByState(state, out var error);

                Assert.Null(error);
                var records = Assert.IsType<JArray>(result["results"]);
                Assert.Equal(2, records.Count);
                Assert.Equal("fixture", (string)records[0]["vehicle_id"]);
                Assert.Equal(9007199254740993L, (long)records[0]["member_id"]);
                Assert.False((bool)records[0]["is_deleted"]);
                Assert.Equal(JTokenType.String, records[0]["timestamp_added"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)records[0]["vehicle_cost_new"]);
                Assert.Equal(JTokenType.Null, records[1].Type);
                Assert.True(JToken.DeepEquals(JArray.Parse("[true,null]"), result["extra"]["unknown"]));
                Assert.Equal("https://example.invalid/unused", (string)result["extra"]["next"]);
                AssertRequest(transport, state, Key);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void KeepsAnEmptyResultsArrayAndOtherFields()
        {
            using (var transport = new StateTransport("{\"results\":[],\"count\":0}"))
            {
                var result = transport.Manager.GetVehiclesByState("all", out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(result["results"]));
                Assert.Equal(0, (int)result["count"]);
                AssertRequest(transport, "all", Key);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void OmitsAnUnconfiguredApiKey(string key)
        {
            using (var transport = new StateTransport("{\"results\":[]}", key: key))
            {
                Assert.NotNull(transport.Manager.GetVehiclesByState("pending", out var error));
                Assert.Null(error);
                AssertRequest(transport, "pending", key);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("ACTIVE")]
        [InlineData("pending ")]
        [InlineData("archived")]
        [InlineData("../")]
        public void RejectsUndocumentedStatesBeforeSending(string state)
        {
            using (var transport = new StateTransport("{}"))
            {
                Assert.Null(transport.Manager.GetVehiclesByState(state, out var error));
                Assert.False(error.Status);
                Assert.Contains("Select a vehicle state of active, all, pending or deleted.",
                    Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Acquisitions);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void ReturnsNullForEmptyOrJsonNullSuccess(string payload)
        {
            using (var transport = new StateTransport(payload))
            {
                Assert.Null(transport.Manager.GetVehiclesByState("deleted", out var error));
                Assert.Null(error);
                AssertRequest(transport, "deleted", Key);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"fixture-private\":]}")]
        public void ReturnsAFixedErrorForMalformedOrNonObjectJson(string payload)
        {
            using (var transport = new StateTransport(payload))
            {
                Assert.Null(transport.Manager.GetVehiclesByState("active", out var error));
                Assert.False(error.Status);
                Assert.Equal("Vehicle state response was not a JSON object.", Assert.Single(error.Messages["Error"]));
                AssertRequest(transport, "active", Key);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(404)]
        [InlineData(500)]
        [InlineData(0)]
        public void ReportsRequestFailuresWithoutEchoingRequestOrResponse(int status)
        {
            using (var transport = new StateTransport("fixture-private " + Key, status))
            {
                Assert.Null(transport.Manager.GetVehiclesByState("active", out var error));
                Assert.False(error.Status);
                Assert.Equal("Vehicle state request failed.", Assert.Single(error.Messages["Error"]));
                AssertRequest(transport, "active", Key);
            }
        }

        private static void AssertRequest(StateTransport transport, string state, string key)
        {
            Assert.Equal(1, transport.Acquisitions);
            Assert.Equal(1, transport.Calls);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/vehicles", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Equal(state, Assert.Single(query.GetValues("show")));
            Assert.Equal(string.IsNullOrEmpty(key) ? 1 : 2, query.Count);
            if (string.IsNullOrEmpty(key))
                Assert.Null(query["api_key"]);
            else
                Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class StateTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly int status;
            private readonly string payload;

            internal StateTransport(string payload, int status = 200, string key = Key)
            {
                this.payload = payload;
                this.status = status;
                client = new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5(key, authority =>
                {
                    Acquisitions++;
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-vehicle-state.invalid");
                });
            }

            internal Route4MeManagerV5 Manager { get; }
            internal int Acquisitions { get; private set; }
            internal int Calls { get; private set; }
            internal string Authority { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HasBody { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal Stream ResponseStream { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                if (status == 0) throw new HttpRequestException("fixture-private " + Uri.Query);

                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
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
