using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyAddressDetectionTests
    {
        private const string Key = "fixture key +/?&#% 雪";
        private const string RouteId = "route + /?#% 雪";
        private const long DestinationId = 9007199254740993L;

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void SendsOnlyTheSelectedBooleanAndReturnsTheCompleteDestination(bool departed, bool value)
        {
            const string fixture = "{\"route_destination_id\":9007199254740993," +
                "\"is_visited\":false,\"is_departed\":true,\"extra\":{\"at\":\"2030-01-01T12:00:00Z\"," +
                "\"ratio\":0.1234567890123456789012345678,\"list\":[null,false]}}";
            using (var transport = new DetectionTransport(fixture))
            {
                var result = transport.Send(departed, value, out var error);

                Assert.Empty(error);
                Assert.Equal(DestinationId, (long)result["route_destination_id"]);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["extra"]["ratio"]);
                Assert.Equal(JTokenType.Null, result["extra"]["list"][0].Type);
                var property = Assert.Single(JObject.Parse(transport.Body).Properties());
                Assert.Equal(departed ? "is_departed" : "is_visited", property.Name);
                Assert.Equal(JTokenType.Boolean, property.Value.Type);
                Assert.Equal(value, (bool)property.Value);
                transport.AssertRequest();
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null, 42L)]
        [InlineData("", 42L)]
        [InlineData(" \t", 42L)]
        [InlineData(RouteId, 0L)]
        [InlineData(RouteId, -1L)]
        public void RejectsAnUnspecifiedRouteOrInvalidDestination(string routeId, long destinationId)
        {
            using (var transport = new DetectionTransport("{}"))
            {
                Assert.Null(transport.Manager.SetAddressDetectedVisited(routeId, destinationId, true, out var error));
                Assert.Equal("A route ID and positive route destination ID are required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredApiKey(string apiKey)
        {
            using (var transport = new DetectionTransport("{}", key: apiKey))
            {
                Assert.Null(transport.Send(true, false, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false, 302)]
        [InlineData(true, 307)]
        [InlineData(false, 404)]
        [InlineData(true, 406)]
        public void ReportsFixedHttpErrorsWithoutRepeatingTheRequest(bool departed, int status)
        {
            using (var transport = new DetectionTransport("fixture-private", status))
            {
                Assert.Null(transport.Send(departed, true, out var error));
                Assert.Equal("Detected address " + (departed ? "departure" : "visit") + " request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                transport.AssertRequest();
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("null")]
        public void ReturnsNullForSuccessfulRepliesWithoutAnObject(string fixture)
        {
            using (var transport = new DetectionTransport(fixture))
            {
                Assert.Null(transport.Send(false, false, out var error));
                Assert.Empty(error);
                transport.AssertRequest();
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"fixture-private\":]}")]
        public void ReportsInvalidResponseObjects(string fixture)
        {
            using (var transport = new DetectionTransport(fixture))
            {
                Assert.Null(transport.Send(false, false, out var error));
                Assert.Equal("Detected address visit response was not a JSON object.", error);
                transport.AssertRequest();
            }
        }

        [Theory]
        [InlineData("timeout", "Detected address departure request was canceled or timed out.")]
        [InlineData("network", "Detected address departure request failed.")]
        public void ReturnsFixedTransportErrors(string failure, string expected)
        {
            using (var transport = new DetectionTransport(null, failure: failure))
            {
                Assert.Null(transport.Send(true, true, out var error));
                Assert.Equal(expected, error);
                transport.AssertRequest();
            }
        }

        [Fact]
        public void RecomputesOneRouteWithTheExactQueryAndMemberBody()
        {
            const string fixture = "{\"route_id\":\"recomputed\",\"trip_distance\":0.1234567890123456789," +
                "\"future\":{\"date\":\"2030-01-01T12:00:00Z\"}}";
            using (var transport = new DetectionTransport(fixture))
            {
                var result = transport.Manager.RecomputeRouteDirections(RouteId, DestinationId, out var error);

                Assert.Empty(error);
                Assert.Equal("recomputed", (string)result["route_id"]);
                Assert.Equal(0.1234567890123456789m, (decimal)result["trip_distance"]);
                Assert.Equal(JTokenType.String, result["future"]["date"].Type);
                transport.AssertRecomputeRequest();
                var parameters = Assert.Single(JObject.Parse(transport.Body).Properties());
                Assert.Equal("parameters", parameters.Name);
                var member = Assert.Single(Assert.IsType<JObject>(parameters.Value).Properties());
                Assert.Equal("member_id", member.Name);
                Assert.Equal(DestinationId, (long)member.Value);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null, 42L)]
        [InlineData(" \t", 42L)]
        [InlineData(RouteId, 0L)]
        [InlineData(RouteId, -1L)]
        public void ValidatesTheRecomputationRouteAndMember(string routeId, long memberId)
        {
            using (var transport = new DetectionTransport("{}"))
            {
                Assert.Null(transport.Manager.RecomputeRouteDirections(routeId, memberId, out var error));
                Assert.Equal("A route ID and positive member ID are required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Fact]
        public void RecomputationRequiresACredentialBeforeSending()
        {
            using (var transport = new DetectionTransport("{}", key: null))
            {
                Assert.Null(transport.Manager.RecomputeRouteDirections(RouteId, DestinationId, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(307)]
        [InlineData(404)]
        public void RecomputationReturnsAFixedHttpError(int status)
        {
            using (var transport = new DetectionTransport("fixture-private", status))
            {
                Assert.Null(transport.Manager.RecomputeRouteDirections(RouteId, DestinationId, out var error));
                Assert.Equal("Route direction recomputation request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                transport.AssertRecomputeRequest();
            }
        }

        [Fact]
        public void RecomputationRequiresAnObjectResponse()
        {
            using (var transport = new DetectionTransport("[]"))
            {
                Assert.Null(transport.Manager.RecomputeRouteDirections(RouteId, DestinationId, out var error));
                Assert.Equal("Route direction recomputation response was not a JSON object.", error);
                transport.AssertRecomputeRequest();
            }
        }

        private sealed class DetectionTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string fixture;
            private readonly int status;
            private readonly string failure;
            private Uri uri;
            private HttpMethod method;
            private string contentType;

            internal DetectionTransport(string fixture, int status = 200, string key = Key, string failure = null)
            {
                this.fixture = fixture;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(_ => throw new InvalidOperationException("Unexpected transport."),
                    client, key);
            }

            internal Route4MeManager Manager { get; }
            internal int Calls { get; private set; }
            internal string Body { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal JObject Send(bool departed, bool value, out string error)
            {
                if (departed) return Manager.SetAddressDetectedDeparted(RouteId, DestinationId, value, out error);
                return Manager.SetAddressDetectedVisited(RouteId, DestinationId, value, out error);
            }

            internal void AssertRequest()
            {
                var query = AssertCommonRequest("/api.v4/address.php");
                Assert.Equal(DestinationId.ToString(CultureInfo.InvariantCulture),
                    Assert.Single(query.GetValues("route_destination_id")));
            }

            internal void AssertRecomputeRequest()
            {
                var query = AssertCommonRequest("/api.v4/route.php");
                Assert.Equal("1", Assert.Single(query.GetValues("recompute_directions")));
            }

            private System.Collections.Specialized.NameValueCollection AssertCommonRequest(string path)
            {
                Assert.Equal(1, Calls);
                Assert.Equal(HttpMethod.Put, method);
                Assert.Equal("https://api.route4me.com", uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal(path, uri.AbsolutePath);
                Assert.Empty(uri.Fragment);
                Assert.Equal("application/json", contentType);
                var query = HttpUtility.ParseQueryString(uri.Query, Encoding.UTF8);
                Assert.Equal(3, query.Count);
                Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(RouteId, Assert.Single(query.GetValues("route_id")));
                return query;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                uri = request.RequestUri;
                method = request.Method;
                contentType = request.Content.Headers.ContentType.ToString();
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (failure == "timeout") throw new OperationCanceledException("fixture-private");
                if (failure == "network") throw new HttpRequestException("fixture-private");

                var response = new HttpResponseMessage((HttpStatusCode)status);
                response.Headers.Location = new Uri("https://example.invalid/unused");
                if (fixture != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(fixture));
                    response.Content = new StreamContent(ResponseStream);
                }
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
