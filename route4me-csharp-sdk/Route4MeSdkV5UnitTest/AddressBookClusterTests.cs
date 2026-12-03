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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookClusterTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BothMethodsReadTheSharedClusterEnvelope(bool body)
        {
            const string payload = "{\"clusters\":[{\"geohash\":\"1mr8h4r9\",\"lat\":-60.456132888793945," +
                "\"lng\":-113.01704406738281,\"bbox\":[[60.45621871948242,-113.01704406738281]," +
                "[60.45604705810547,-113.0167007446289]],\"address_count\":17.5},{}],\"total\":2}";
            using (var transport = new ClusterTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = Send(manager, body, out var error);

                Assert.Null(error);
                Assert.Equal(2, result.Total);
                Assert.Equal(2, result.Clusters.Length);
                var cluster = result.Clusters[0];
                Assert.Equal("1mr8h4r9", cluster.Geohash);
                Assert.Equal(-60.456132888793945, cluster.Latitude);
                Assert.Equal(-113.01704406738281, cluster.Longitude);
                Assert.Equal(17.5, cluster.AddressCount);
                Assert.Equal(2, cluster.BoundingBox.Length);
                Assert.Equal(new[] { 60.45621871948242, -113.01704406738281 }, cluster.BoundingBox[0]);
                Assert.Equal(new[] { 60.45604705810547, -113.0167007446289 }, cluster.BoundingBox[1]);
                Assert.Null(result.Clusters[1].Geohash);
                Assert.Null(result.Clusters[1].Latitude);
                Assert.Null(result.Clusters[1].Longitude);
                Assert.Null(result.Clusters[1].BoundingBox);
                Assert.Null(result.Clusters[1].AddressCount);
                AssertRequest(transport, body);
            }
        }

        [Fact]
        public void GetEscapesFiltersAndRepeatsDisplayListKeys()
        {
            var displayList = new[] { "routed", "unrouted" };
            const string phrase = "O'Hare + caf\u00e9 & depot=west/#";
            var parameters = new AddressBookClusterParameters
            {
                Display = "all", DisplayList = displayList, Query = phrase
            };
            using (var transport = new ClusterTransport("{\"clusters\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookClusters(parameters, out var error));
                Assert.Null(error);
                AssertRequest(transport, false);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(4, query.Count);
                Assert.Equal("all", query["display"]);
                Assert.Equal(phrase, query["query"]);
                Assert.Equal(displayList, query.GetValues("display_list"));
                Assert.Contains("display_list=routed&display_list=unrouted", transport.Uri.Query);
                Assert.DoesNotContain("system.string", transport.Uri.Query.ToLowerInvariant());
                Assert.Null(query["precision"]);
                Assert.Same(displayList, parameters.DisplayList);
                Assert.Equal(new[] { "routed", "unrouted" }, displayList);
                Assert.Equal(phrase, parameters.Query);
            }
        }

        [Fact]
        public void PostPreservesAllFilterShapesInTheBody()
        {
            var filter = JObject.Parse(@"{
                'query':'filter phrase',
                'selected_areas':[
                    {'type':'circle','value':{'center':{'lat':40.00015,'lng':80.00028},'distance':100000}},
                    {'type':'polygon','value':{'points':[[-74,40],[-88,30],[-90,25]]}},
                    {'type':'rect','value':{'top_left':[50,90],'bottom_right':[48,70]}}
                ],
                'bounding_box':{'top':40.73,'left':-74.1,'bottom':40.01,'right':71.12},
                'center':{'lat':0,'lng':0},'distance':0,
                'display':'all','display_list':['routed','unrouted'],
                'assigned_member_id':0,'is_assigned':false,'is_external':false,
                'external_connection_ids':[],'external_vendor_ids':[1,2],
                'customer_ids':['AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA'],
                'future_filter':{'value':null}
            }");
            var original = filter.DeepClone();
            var parameters = new AddressBookClusterRequest { Query = string.Empty, Precision = 7, Filter = filter };
            using (var transport = new ClusterTransport("{\"clusters\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookClustersByBody(parameters, out var error));
                Assert.Null(error);
                AssertRequest(transport, true);
                Assert.Equal("?api_key=fixture-key", transport.Uri.Query);
                var request = JObject.Parse(transport.Body);
                Assert.Equal(3, request.Count);
                Assert.Equal(string.Empty, request["query"].Value<string>());
                Assert.Single(((JObject)request["clustering"]).Properties());
                Assert.Equal(7, request["clustering"]["precision"].Value<double>());
                Assert.True(JToken.DeepEquals(original, request["filter"]));
                Assert.Same(filter, parameters.Filter);
                Assert.True(JToken.DeepEquals(original, filter));
                Assert.Null(filter.Parent);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void UnsetOptionsLeaveServerDefaultsUntouched(bool body, bool emptyObject)
        {
            using (var transport = new ClusterTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                ResultResponse error;
                var result = body
                    ? manager.GetAddressBookClustersByBody(emptyObject ? new AddressBookClusterRequest() : null, out error)
                    : manager.GetAddressBookClusters(emptyObject
                        ? new AddressBookClusterParameters { DisplayList = new string[0] } : null, out error);
                Assert.NotNull(result);
                Assert.Null(error);
                AssertRequest(transport, body);
                Assert.Equal("?api_key=fixture-key", transport.Uri.Query);
                if (body) Assert.Empty(JObject.Parse(transport.Body));
            }
        }

        [Theory]
        [InlineData(false, "{\"clusters\":[],\"total\":0}")]
        [InlineData(true, "{\"clusters\":[],\"total\":0}")]
        [InlineData(false, "{}")]
        [InlineData(true, "{}")]
        [InlineData(false, "{\"clusters\":null,\"total\":null}")]
        [InlineData(true, "{\"clusters\":null,\"total\":null}")]
        [InlineData(false, "null")]
        [InlineData(true, "null")]
        public void BothMethodsPreserveEmptyMissingAndNullResponses(bool body, string payload)
        {
            using (var transport = new ClusterTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = Send(manager, body, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else if (payload.Contains("[]"))
                {
                    Assert.Empty(result.Clusters);
                    Assert.Equal(0, result.Total);
                }
                else
                {
                    Assert.Null(result.Clusters);
                    Assert.Null(result.Total);
                }
                AssertRequest(transport, body);
            }
        }

        [Fact]
        public void NullDisplayListEntryReturnsAnErrorBeforeSending()
        {
            using (var transport = new ClusterTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBookClusters(
                    new AddressBookClusterParameters { DisplayList = new[] { "routed", null } }, out var error));
                Assert.False(error.Status);
                Assert.Contains("null entries", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.RequestCount);
                Assert.Null(transport.Authority);
            }
        }

        [Theory]
        [InlineData(false, "http")]
        [InlineData(true, "http")]
        [InlineData(false, "transport")]
        [InlineData(true, "transport")]
        [InlineData(false, "canceled")]
        [InlineData(true, "canceled")]
        [InlineData(false, "malformed")]
        [InlineData(true, "malformed")]
        [InlineData(false, "wrong-shape")]
        [InlineData(true, "wrong-shape")]
        public void FailuresUseTheExistingErrorResponse(bool body, string failure)
        {
            var payload = failure == "http"
                ? "{\"status\":false,\"code\":406,\"messages\":{\"query\":[\"Fixture rejected\"]}}"
                : failure == "wrong-shape" ? "[]" : "{";
            using (var transport = new ClusterTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(Send(manager, body, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (body && failure == "http")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["query"]));
                }
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "http") Assert.Contains("406", message);
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                AssertRequest(transport, body);
            }
        }

        private static AddressBookClustersResponse Send(Route4MeManagerV5 manager, bool body, out ResultResponse error)
        {
            return body ? manager.GetAddressBookClustersByBody(null, out error) : manager.GetAddressBookClusters(null, out error);
        }

        private static void AssertRequest(ClusterTransport transport, bool body)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/address-book/addresses/index/clustering", transport.Uri.AbsolutePath);
            Assert.Equal(body ? HttpMethod.Post : HttpMethod.Get, transport.Method);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
            if (body)
            {
                Assert.NotNull(transport.Body);
                Assert.Equal("application/json", transport.ContentType);
                Assert.Equal("utf-8", transport.Charset);
            }
            else Assert.Null(transport.Body);
        }

        private sealed class ClusterTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public string Body { get; private set; }
            public string ContentType { get; private set; }
            public string Charset { get; private set; }

            public ClusterTransport(string payload, string failure = null)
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

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType.MediaType;
                    Charset = request.Content.Headers.ContentType.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
