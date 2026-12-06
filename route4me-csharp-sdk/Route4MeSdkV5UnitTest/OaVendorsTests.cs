using System;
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
    public class OaVendorsTests
    {
        private const string FixtureApiKey = "fixture+/%2F&#= café 日本語";

        [Fact]
        public void PreservesTheVendorEnvelopeAndNestedCredentialMetadata()
        {
            const string payload = "{\"data\":[{\"id\":9007199254740993,\"title\":\"North provider\"," +
                "\"is_enabled\":0,\"updated_at\":\"2030-01-02T03:04:05Z\",\"credentials\":[" +
                "{\"name\":\"username\",\"is_required\":false,\"future\":{\"precision\":0.1234567890123456789012345678}}]}," +
                "{\"id\":\"9007199254740997\",\"credentials\":[]}],\"metadata\":{\"next\":null}}";
            using (var transport = new OaVendorTransport(payload))
            {
                var result = transport.Manager.GetOaVendors(out var error);

                Assert.Equal(string.Empty, error);
                var vendors = Assert.IsType<JArray>(result["data"]);
                Assert.Equal(2, vendors.Count);
                Assert.Equal(9007199254740993L, (long)vendors[0]["id"]);
                Assert.Equal("North provider", (string)vendors[0]["title"]);
                Assert.Equal(0, (int)vendors[0]["is_enabled"]);
                Assert.Equal(JTokenType.String, vendors[0]["updated_at"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", (string)vendors[0]["updated_at"]);
                var field = Assert.Single((JArray)vendors[0]["credentials"]);
                Assert.Equal("username", (string)field["name"]);
                Assert.False((bool)field["is_required"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)field["future"]["precision"]);
                Assert.Equal("9007199254740997", (string)vendors[1]["id"]);
                Assert.Empty((JArray)vendors[1]["credentials"]);
                Assert.Equal(JTokenType.Null, result["metadata"]["next"].Type);
                AssertVendorGet(transport, FixtureApiKey);
            }
        }

        [Theory]
        [InlineData("another+key/#? café 日本語")]
        [InlineData("%252F &=")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new OaVendorTransport("{\"data\":[]}", apiKey: apiKey))
            {
                var result = transport.Manager.GetOaVendors(out var error);

                Assert.Equal(string.Empty, error);
                Assert.Empty((JArray)result["data"]);
                AssertVendorGet(transport, apiKey);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptyResponsesReturnNullWithoutAnError(string payload)
        {
            using (var transport = new OaVendorTransport(payload))
            {
                Assert.Null(transport.Manager.GetOaVendors(out var error));
                Assert.Equal(string.Empty, error);
                AssertVendorGet(transport, FixtureApiKey);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"fixture-response-secret\":]")]
        public void InvalidJsonReturnsAnErrorWithoutResponseContent(string payload)
        {
            using (var transport = new OaVendorTransport(payload))
            {
                Assert.Null(transport.Manager.GetOaVendors(out var error));
                Assert.Equal("OA vendors response was not a JSON object.", error);
                AssertVendorGet(transport, FixtureApiKey);
            }
        }

        [Theory]
        [InlineData(401)]
        [InlineData(429)]
        [InlineData(null)]
        public void FailedRequestsReturnAnErrorWithoutCredentials(int? status)
        {
            using (var transport = new OaVendorTransport("fixture-response-secret",
                status: status.HasValue ? (HttpStatusCode?)status.Value : null))
            {
                Assert.Null(transport.Manager.GetOaVendors(out var error));
                Assert.Equal("OA vendors request failed.", error);
                AssertVendorGet(transport, FixtureApiKey);
            }
        }

        private static void AssertVendorGet(OaVendorTransport transport, string apiKey)
        {
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://oa.route4me.com", transport.Authority);
            Assert.Equal("/api/v1/vendors", transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasContent);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 0 : 1, query.Count);
            if (!string.IsNullOrEmpty(apiKey))
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class OaVendorTransport : IDisposable
        {
            private readonly string payload;
            private readonly HttpStatusCode? status;
            private HttpClient client;
            private HttpResponseMessage response;

            internal OaVendorTransport(string payload, string apiKey = FixtureApiKey,
                HttpStatusCode? status = HttpStatusCode.OK)
            {
                this.payload = payload;
                this.status = status;
                Manager = new Route4MeManager(apiKey, Acquire);
            }

            internal Route4MeManager Manager { get; }
            internal int SendCount { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasContent { get; private set; }

            private HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = HttpClientHolderManager.CreateHttpClient(authority, new VendorHandler(this));
                return new HttpClientHolder(client, "offline-oa-vendors.invalid");
            }

            private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                SendCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                HasContent = request.Content != null;
                if (!status.HasValue) throw new HttpRequestException("fixture-response-secret " + FixtureApiKey);

                response = new HttpResponseMessage(status.Value)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
                return Task.FromResult(response);
            }

            public void Dispose()
            {
                response?.Dispose();
                client?.Dispose();
            }

            private sealed class VendorHandler : HttpMessageHandler
            {
                private readonly OaVendorTransport transport;

                internal VendorHandler(OaVendorTransport transport)
                {
                    this.transport = transport;
                }

                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => transport.SendAsync(request);
            }
        }
    }
}
