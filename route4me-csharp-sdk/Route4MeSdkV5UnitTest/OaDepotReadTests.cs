using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaDepotReadTests
    {
        private const string Key = "fixture +&?% key";

        [Theory]
        [InlineData("depot-123", "depot-123")]
        [InlineData("a/b ?#%", "a%2Fb%20%3F%23%25")]
        public void ReadsADepotAndRetainsItsEnvelope(string depotId, string pathId)
        {
            const string json = "{\"data\":{\"detected_depot_id\":\"009007199254740993\"," +
                "\"depot\":[{\"lat\":0.1234567890123456789,\"observed\":\"2026-01-02T00:00:00Z\"}]}," +
                "\"metadata\":{\"future\":9007199254740993}}";
            using (var transport = new DepotTransport(json))
            {
                var response = transport.Manager.GetOaDepot(depotId, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal("009007199254740993", (string)response["data"]["detected_depot_id"]);
                Assert.Equal(0.1234567890123456789m, (decimal)response["data"]["depot"][0]["lat"]);
                Assert.Equal(JTokenType.String, response["data"]["depot"][0]["observed"].Type);
                Assert.Equal(9007199254740993L, (long)response["metadata"]["future"]);
                AssertRequest(transport, "/api/v1/depot/" + pathId);
                Assert.Single(HttpUtility.ParseQueryString(transport.Uri.Query).AllKeys);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("0")]
        [InlineData("alpha &+%?")]
        public void ListsMemberDepotsAndSendsOnlyTheSuppliedAlgorithm(string algorithmId)
        {
            const string memberId = "009007199254740993 +&";
            const string json = "{\"data\":[{\"detected_depot_id\":9007199254740993,\"polygon\":null}]," +
                "\"future\":[false]}";
            using (var transport = new DepotTransport(json))
            {
                var response = transport.Manager.GetOaDepots(memberId, out var error, algorithmId);

                Assert.Equal(string.Empty, error);
                Assert.Equal(9007199254740993L, (long)response["data"][0]["detected_depot_id"]);
                Assert.Equal(JTokenType.Null, response["data"][0]["polygon"].Type);
                Assert.False((bool)response["future"][0]);
                AssertRequest(transport, "/api/v1/depot/");
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(memberId, query.Get("member_id"));
                Assert.Equal(algorithmId, query.Get("algo_id"));
                Assert.Equal(algorithmId == null ? 2 : 3, query.Count);
                Assert.Single(query.GetValues("member_id"));
                if (algorithmId != null) Assert.Single(query.GetValues("algo_id"));
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("null")]
        public void AcceptsAnAbsentSuccessfulResponse(string json)
        {
            using (var transport = new DepotTransport(json))
            {
                Assert.Null(transport.Manager.GetOaDepots("member", out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, "/api/v1/depot/");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentDepotIds(string depotId)
        {
            using (var transport = new DepotTransport("{}"))
            {
                Assert.Null(transport.Manager.GetOaDepot(depotId, out var error));
                Assert.Contains("depot ID", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Fact]
        public void RequiresAMemberId()
        {
            using (var transport = new DepotTransport("{}"))
            {
                Assert.Null(transport.Manager.GetOaDepots(null, out var error));
                Assert.Contains("member ID", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Fact]
        public void RequiresAnApiKeyForBothReads()
        {
            using (var transport = new DepotTransport("{}", key: null))
            {
                Assert.Null(transport.Manager.GetOaDepot("depot", out var readError));
                Assert.Null(transport.Manager.GetOaDepots("member", out var listError));
                Assert.Equal("A Route4Me API key is required.", readError);
                Assert.Equal(readError, listError);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData("{\"data\":@}")]
        [InlineData("[]")]
        [InlineData("32")]
        public void ReportsMalformedOrNonObjectResponses(string json)
        {
            using (var transport = new DepotTransport(json))
            {
                Assert.Null(transport.Manager.GetOaDepot("depot", out var error));
                Assert.Equal("OA depot response was not a JSON object.", error);
                AssertRequest(transport, "/api/v1/depot/depot");
            }
        }

        [Theory]
        [InlineData(302)]
        [InlineData(401)]
        [InlineData(406)]
        public void ReportsHttpFailuresWithoutReturningTheBody(int status)
        {
            using (var transport = new DepotTransport("{\"echo\":\"fixture-private\"}", (HttpStatusCode)status))
            {
                Assert.Null(transport.Manager.GetOaDepots("member", out var error));
                Assert.Equal($"OA depot request failed (HTTP {status}).", error);
                AssertRequest(transport, "/api/v1/depot/");
            }
        }

        [Theory]
        [InlineData(false, "OA depot request failed.")]
        [InlineData(true, "OA depot request was canceled or timed out.")]
        public void ReportsFixedTransportFailures(bool canceled, string expectedError)
        {
            using (var transport = new DepotTransport("{}", failure: canceled ? "canceled" : "network"))
            {
                Assert.Null(transport.Manager.GetOaDepot("depot", out var error));
                Assert.Equal(expectedError, error);
                Assert.Equal(1, transport.Calls);
            }
        }

        private static void AssertRequest(DepotTransport transport, string expectedPath)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("oa.route4me.com", transport.Uri.Host);
            Assert.Equal(expectedPath, transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
            Assert.Equal(Key, Assert.Single(HttpUtility.ParseQueryString(transport.Uri.Query).GetValues("api_key")));
        }

        private sealed class DepotTransport : HttpMessageHandler
        {
            private readonly HttpClient _client;
            private readonly string _body;
            private readonly HttpStatusCode _status;
            private readonly string _failure;

            internal DepotTransport(string body, HttpStatusCode status = HttpStatusCode.OK, string key = Key,
                string failure = null)
            {
                _body = body;
                _status = status;
                _failure = failure;
                _client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."), _client);
            }

            internal Route4MeManager Manager { get; }
            internal int Calls { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasBody { get; private set; }
            internal bool HasAuthorization { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                if (_failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                if (_failure == "network")
                    throw new HttpRequestException("fixture-private " + Uri.Query);

                var response = new HttpResponseMessage(_status) { Content = new StringContent(_body) };
                if (_status == HttpStatusCode.Found) response.Headers.Location = new Uri("https://example.invalid/");
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) _client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
