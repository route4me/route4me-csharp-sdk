using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteInsertionLookupTests
    {
        private const string LookupPath = "/modules/api/v5.0/routes/lookup-for-new-destination";
        private const string RouteId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void PreservesThePublishedRequestCompleteOptionsAndCallerOwnership(string cultureName)
        {
            const string payload = "[{\"route_name\":\"Café 日本語\",\"route_id\":\"fixture-route\"," +
                "\"recommended_insertion_stop_number\":9007199254740993,\"old_distance\":0," +
                "\"new_distance\":0.1234567890123456789012345678,\"old_time\":0,\"new_time\":12.5," +
                "\"percentage_distance_increase\":null,\"percentage_time_increase\":0," +
                "\"time_violation\":9223372036854775807,\"future\":{\"at\":\"2100-01-01T00:00:00Z\"," +
                "\"values\":[false,0,null,{},[]]}},{\"route_id\":\"second\",\"time_violation\":null}]";
            var request = (JObject)Parse("{\"lat\":0,\"lng\":-0.1234567890123456789012345678," +
                "\"scheduled_for\":\"2030-01-02\",\"route_ids\":[\"first\",\"second\",\"first\"]," +
                "\"insert_mode\":\"optimal_anywhere\",\"recommend_by\":\"duration\",\"lookup_results_limit\":0," +
                "\"max_increase_percent_allowed\":12.125,\"future\":{\"values\":[false,0,null,{},[]]}}");
            var owner = new JObject { ["request"] = request };
            var parent = request.Parent;
            var routeIds = request["route_ids"];
            var original = request.ToString(Formatting.None);
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new LookupTransport(payload))
                {
                    var result = transport.Manager.FindRouteInsertionPositions(request, out var error);
                    Assert.Null(error);
                    Assert.Equal(2, result.Count);
                    Assert.True(JToken.DeepEquals(Parse(payload), result));
                    Assert.Equal(9007199254740993L, (long)result[0]["recommended_insertion_stop_number"]);
                    Assert.Equal(long.MaxValue, (long)result[0]["time_violation"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result[0]["new_distance"]);
                    Assert.Equal(JTokenType.Null, result[0]["percentage_distance_increase"].Type);
                    Assert.Equal(JTokenType.Null, result[1]["time_violation"].Type);
                    Assert.Equal(JTokenType.String, result[0]["future"]["at"].Type);
                    Assert.Equal(original, transport.Body);
                    Assert.Equal(original, request.ToString(Formatting.None));
                    Assert.Same(parent, request.Parent);
                    Assert.Same(request, owner["request"]);
                    Assert.Same(routeIds, request["route_ids"]);
                    AssertPost(transport);
                    Assert.False(transport.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("optimal_anywhere")]
        [InlineData("optimal_after_last_visited")]
        [InlineData("end_of_route")]
        [InlineData("beginning_of_route")]
        public void SendsEachPublishedModeWithoutChangingTheRequest(string mode)
        {
            var request = Coordinates();
            request["route_ids"] = new JArray(RouteId);
            request["insert_mode"] = mode;
            request["recommend_by"] = "distance";
            using (var transport = new LookupTransport("[]"))
            {
                Assert.Empty(transport.Manager.FindRouteInsertionPositions(request, out var error));
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(request, Parse(transport.Body)));
                Assert.Equal(mode, (string)Parse(transport.Body)["insert_mode"]);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("{\"lat\":0,\"lng\":0}")]
        [InlineData("{\"lat\":0,\"lng\":0,\"scheduled_for\":\"2030-01-02\"}")]
        [InlineData("{\"lat\":-90,\"lng\":180,\"route_ids\":[],\"insert_mode\":\"\",\"lookup_results_limit\":0,\"max_increase_percent_allowed\":0}")]
        [InlineData("{\"lat\":0,\"lng\":0,\"route_ids\":null,\"scheduled_for\":null,\"recommend_by\":null,\"future\":false}")]
        public void KeepsOptionalControlsOmittedEmptyNullOrExplicit(string json)
        {
            var request = (JObject)Parse(json);
            using (var transport = new LookupTransport("[]"))
            {
                Assert.Empty(transport.Manager.FindRouteInsertionPositions(request, out var error));
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(json), Parse(transport.Body)));
                Assert.True(JToken.DeepEquals(Parse(json), request));
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{\"lat\":0}")]
        [InlineData("{\"lng\":0}")]
        [InlineData("{\"lat\":null,\"lng\":0}")]
        [InlineData("{\"lat\":0,\"lng\":null}")]
        [InlineData("{\"lat\":\"0\",\"lng\":0}")]
        [InlineData("{\"lat\":0,\"lng\":false}")]
        [InlineData("{\"lat\":{},\"lng\":0}")]
        [InlineData("{\"lat\":0,\"lng\":[]}")]
        public void RequiresNumericCoordinatesBeforeTransport(string json)
        {
            using (var transport = new LookupTransport("[]"))
            {
                var request = json == null ? null : (JObject)Parse(json);
                Assert.Null(transport.Manager.FindRouteInsertionPositions(request, out var error));
                Assert.False(error.Status);
                Assert.Contains("numeric lat and lng", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("lat", double.NaN)]
        [InlineData("lat", double.PositiveInfinity)]
        [InlineData("lat", double.NegativeInfinity)]
        [InlineData("lng", double.NaN)]
        [InlineData("lng", double.PositiveInfinity)]
        [InlineData("lng", double.NegativeInfinity)]
        public void RejectsNonFiniteCoordinatesBeforeTransport(string coordinate, double value)
        {
            var request = Coordinates();
            request[coordinate] = value;
            using (var transport = new LookupTransport("[]"))
            {
                Assert.Null(transport.Manager.FindRouteInsertionPositions(request, out var error));
                Assert.False(error.Status);
                Assert.Contains("finite numeric", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheApiKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new LookupTransport("[]", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.FindRouteInsertionPositions(Coordinates(), out var error));
                Assert.Null(error);
                AssertPost(transport, apiKey);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("[null,{}]")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RetainsEmptyNullAndCompleteArrayResponses(string json)
        {
            using (var transport = new LookupTransport(json))
            {
                var result = transport.Manager.FindRouteInsertionPositions(Coordinates(), out var error);
                Assert.Null(error);
                if (json == "null" || string.IsNullOrWhiteSpace(json)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertPost(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("[{\"invalid\":]}")]
        [InlineData("{}")]
        [InlineData("42")]
        public void InvalidJsonKeepsTheExistingErrorShape(string json)
        {
            using (var transport = new LookupTransport(json))
            {
                Assert.Null(transport.Manager.FindRouteInsertionPositions(Coordinates(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(Assert.Single(error.Messages["Error"]));
                AssertPost(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(406, true)]
        [InlineData(406, false)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresKeepStructuredAndRawPostErrors(int status, bool streamContent)
        {
            var json = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"lat\":[\"Fixture rejected\"]}}"
                : "{\"error\":\"Fixture failure\"}";
            using (var transport = new LookupTransport(json, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.FindRouteInsertionPositions(Coordinates(), out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["lat"]));
                }
                else Assert.Equal(json, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertPost(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheErrorAndDisposeRequestContent(string failure)
        {
            using (var transport = new LookupTransport("[]", failure: failure))
            {
                Assert.Null(transport.Manager.FindRouteInsertionPositions(Coordinates(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(Assert.Single(error.Messages["Error"]));
                AssertPost(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Fact]
        public void ExistingLegacyDestinationAdditionKeepsItsMutationContract()
        {
            using (var transport = new LookupTransport("{\"addresses\":[]}"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var result = manager.AddRouteDestinations(RouteId, Array.Empty<Route4MeSDK.DataTypes.Address>(), false,
                    out var error);
                Assert.Empty(result);
                Assert.Equal(string.Empty, error);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Put, transport.Method);
                Assert.Equal("/api.v4/route.php", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(RouteId, query["route_id"]);
                var body = (JObject)Parse(transport.Body);
                Assert.Equal(2, body.Count);
                Assert.Empty((JArray)body["addresses"]);
                Assert.False((bool)body["optimal_position"]);
                Assert.Equal("application/json", transport.MediaType);
                Assert.Null(transport.Charset);
                Assert.Equal(1, transport.RequestCount);
            }
        }

        [Fact]
        public void ExistingDirectionsLookupKeepsItsBodylessGet()
        {
            using (var transport = new LookupTransport("{\"data\":[],\"cursor\":null}"))
            {
                var result = transport.Manager.GetRouteDirections(RouteId, null, out var error);
                Assert.Null(error);
                Assert.Empty(result.Data);
                Assert.Null(result.Cursor);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/routes/" + RouteId + "/directions", transport.Uri.AbsolutePath);
                Assert.False(transport.HasContent);
                Assert.Equal(1, HttpUtility.ParseQueryString(transport.Uri.Query).Count);
                Assert.Equal(1, transport.RequestCount);
            }
        }

        private static JObject Coordinates() => new JObject { ["lat"] = 0, ["lng"] = 0 };

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertPost(LookupTransport transport, string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(LookupPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 0 : 1, query.Count);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? null : apiKey, query["api_key"]);
            if (!string.IsNullOrEmpty(apiKey)) Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            Assert.Equal("application/json", transport.Accept);
            Assert.True(transport.HasContent);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.True(transport.CanBeCanceled);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private sealed class LookupTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool streamContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Accept;
            internal string MediaType;
            internal string Charset;
            internal bool HasContent;
            internal string Body;
            internal Stream RequestStream;
            internal bool CanBeCanceled;

            internal LookupTransport(string payload, int status = 200, bool streamContent = true,
                string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.status = status;
                this.streamContent = streamContent;
                this.failure = failure;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-route-insertion-lookup.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                HasContent = request.Content != null;
                if (HasContent)
                {
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                }
                CanBeCanceled = cancellationToken.CanBeCanceled;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = streamContent
                        ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                        : new StringContent(payload)
                };
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly LookupTransport owner;
                internal FakeHandler(LookupTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
