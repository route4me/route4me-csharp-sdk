using System;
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
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DepotCollectionReadTests
    {
        private const string Key = "fixture key +/?&#% 雪";
        private const string DepotId = "0007";
        private const string JobsPath = "/depots/api/v0.1/jobs/";
        private const string RoutesPath = "/depots/api/v0.1/routes/";

        [Theory]
        [InlineData(false, "[{\"id\":9007199254740993,\"elapsed_time\":0.1234567890123456789012345678," +
            "\"creation_date\":\"2030-01-02T03:04:05Z\",\"status\":\"in progress\"},null]")]
        [InlineData(true, "{\"routes\":[{\"route_id\":\"fixture\",\"counts\":[9007199254740993]," +
            "\"metadata\":{\"cost\":0.1234567890123456789012345678,\"date\":\"2030-01-02T03:04:05Z\"}}]," +
            "\"future\":[false,null]}")]
        public void ReturnsTheCompleteCollection(bool routes, string payload)
        {
            var settings = new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            };
            using (var transport = new CollectionTransport(payload))
            {
                var result = Read(transport, routes, out var error);

                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(JsonConvert.DeserializeObject<JToken>(payload, settings), result));
                AssertRequest(transport, routes ? RoutesPath + DepotId : JobsPath);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("0007", "0007")]
        [InlineData("184467440737095516160", "184467440737095516160")]
        [InlineData("depot /?#%雪", "depot%20%2F%3F%23%25%E9%9B%AA")]
        public void EncodesTheDepotIdAsOnePathSegment(string depotId, string escapedId)
        {
            using (var transport = new CollectionTransport("{\"routes\":[]}"))
            {
                Assert.Empty((JArray)transport.Manager.GetDepotRoutes(depotId, out var error)["routes"]);
                Assert.Empty(error);
                AssertRequest(transport, RoutesPath + escapedId);
            }
        }

        [Theory]
        [InlineData(false, "[]", 200, true)]
        [InlineData(true, "{}", 200, true)]
        [InlineData(false, "null", 200, false)]
        [InlineData(true, "null", 200, false)]
        [InlineData(false, null, 204, false)]
        [InlineData(true, "", 200, false)]
        public void DistinguishesEmptyCollectionsAndAbsentSuccess(bool routes, string payload, int status,
            bool hasCollection)
        {
            using (var transport = new CollectionTransport(payload, status))
            {
                var result = Read(transport, routes, out var error);

                Assert.Empty(error);
                if (hasCollection)
                    Assert.False(result.HasValues);
                else
                    Assert.Null(result);
                AssertRequest(transport, routes ? RoutesPath + DepotId : JobsPath);
            }
        }

        [Theory]
        [InlineData(false, "{}", 200, "Depot job response was not a JSON array.")]
        [InlineData(true, "[]", 200, "Depot routes response was not a JSON object.")]
        [InlineData(true, "{\"fixture-private\":]}", 200, "Depot routes response was not a JSON object.")]
        [InlineData(false, "fixture-private-response", 302, "Depot job request failed (HTTP 302).")]
        [InlineData(true, "fixture-private-response", 302, "Depot routes request failed (HTTP 302).")]
        [InlineData(true, "fixture-private-response", 404, "Depot routes request failed (HTTP 404).")]
        public void ReturnsFixedErrorsForHttpOrParsingFailures(bool routes, string payload, int status, string expected)
        {
            using (var transport = new CollectionTransport(payload, status))
            {
                Assert.Null(Read(transport, routes, out var error));
                Assert.Equal(expected, error);
                AssertRequest(transport, routes ? RoutesPath + DepotId : JobsPath);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentDepotIdsBeforeSending(string depotId)
        {
            using (var transport = new CollectionTransport("{}"))
            {
                Assert.Null(transport.Manager.GetDepotRoutes(depotId, out var error));
                Assert.Equal("A depot ID other than a dot segment is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAnApiKeyForBothReads(string key)
        {
            using (var transport = new CollectionTransport(null, key: key))
            {
                Assert.Null(transport.Manager.ListDepotJobs(out var jobsError));
                Assert.Null(transport.Manager.GetDepotRoutes(DepotId, out var routesError));
                Assert.Equal("A Route4Me API key is required.", jobsError);
                Assert.Equal(jobsError, routesError);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false, "Depot routes request failed.")]
        [InlineData(true, "Depot routes request was canceled or timed out.")]
        public void ReturnsFixedTransportErrors(bool canceled, string expected)
        {
            using (var transport = new CollectionTransport(null, failure: canceled ? "canceled" : "network"))
            {
                Assert.Null(transport.Manager.GetDepotRoutes(DepotId, out var error));
                Assert.Equal(expected, error);
                AssertRequest(transport, RoutesPath + DepotId);
            }
        }

        private static JToken Read(CollectionTransport transport, bool routes, out string error)
        {
            if (routes) return transport.Manager.GetDepotRoutes(DepotId, out error);
            return transport.Manager.ListDepotJobs(out error);
        }

        private static void AssertRequest(CollectionTransport transport, string path)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://apps.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasContent);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.False(transport.HasAccept);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Single(query.AllKeys);
            Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class CollectionTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly int status;
            private readonly string payload;
            private readonly string failure;

            internal CollectionTransport(string payload, int status = 200, string key = Key, string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: null, depotJobClientOverride: client);
            }

            internal Route4MeManager Manager { get; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal int Calls { get; private set; }
            internal bool HasContent { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasAccept { get; private set; }
            internal Stream ResponseStream { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasContent = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasAccept = request.Headers.Accept.Count != 0;
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                if (failure == "network")
                    throw new HttpRequestException("fixture-private " + Uri.Query);

                var response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
                }
                if (status == 302) response.Headers.Location = new Uri("https://example.invalid/not-followed");
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
