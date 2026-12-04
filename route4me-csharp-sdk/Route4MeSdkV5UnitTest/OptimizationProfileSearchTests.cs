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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OptimizationProfileSearchTests
    {
        private const string ProfilesPath = "/modules/api/v5.0/optimization-profiles";
        private const string CompleteResponse = "{\"items\":[{\"optimization_profile_id\":\"fixture-profile\"," +
            "\"profile_name\":\"Fixture profile\",\"max_distance\":0,\"vehicle_id\":null," +
            "\"created_at\":\"2100-01-01T10:15:30+02:00\",\"future\":{\"id\":9007199254740993," +
            "\"amount\":0.1234567890123456789012345678,\"values\":[false,0,null,{},[]]}},null]," +
            "\"extra\":{\"complete\":false,\"count\":0}}";

        [Theory]
        [InlineData("en-US", false)]
        [InlineData("fr-FR", false)]
        [InlineData("ar-SA", false)]
        [InlineData("en-US", true)]
        [InlineData("fr-FR", true)]
        [InlineData("ar-SA", true)]
        public void SendsTheGetBodyAndRetainsTheCompleteResponse(string cultureName, bool stringContent)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new SearchTransport(CompleteResponse, stringContent: stringContent))
                {
                    var result = transport.Manager.SearchOptimizationProfiles("Fixture profile", out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(CompleteResponse), result));
                    Assert.Equal(9007199254740993L, (long)result["items"][0]["future"]["id"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["items"][0]["future"]["amount"]);
                    Assert.Equal(JTokenType.String, result["items"][0]["created_at"].Type);
                    Assert.Equal(JTokenType.Null, result["items"][0]["vehicle_id"].Type);
                    Assert.Equal(JTokenType.Null, result["items"][1].Type);
                    Assert.False((bool)result["extra"]["complete"]);
                    AssertSearchRequest(transport, "Fixture profile");
                    AssertDisposed(transport);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t ")]
        [InlineData("Name /?&=+# %26 \"quoted\" \r\n café 日本語")]
        public void PreservesOmittedEmptyAndEscapedSearchText(string querySearch)
        {
            using (var transport = new SearchTransport("{}"))
            {
                Assert.NotNull(transport.Manager.SearchOptimizationProfiles(querySearch, out var error));
                Assert.Null(error);
                AssertSearchRequest(transport, querySearch);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheApiKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new SearchTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.SearchOptimizationProfiles("Test", out var error));
                Assert.Null(error);
                AssertSearchRequest(transport, "Test");
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
                else Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"items\":[]}")]
        [InlineData("{\"items\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesEmptyMissingAndNullResponseValues(string body)
        {
            using (var transport = new SearchTransport(body))
            {
                var result = transport.Manager.SearchOptimizationProfiles(null, out var error);
                Assert.Null(error);
                if (body == "null" || string.IsNullOrWhiteSpace(body)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(body), result));
                AssertSearchRequest(transport, null);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("{\"items\":]}")]
        [InlineData("[]")]
        [InlineData("false")]
        public void InvalidJsonUsesTheExistingErrorShapeAndDisposesResources(string body)
        {
            using (var transport = new SearchTransport(body))
            {
                Assert.Null(transport.Manager.SearchOptimizationProfiles("Test", out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertSearchRequest(transport, "Test");
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData(400, false)]
        [InlineData(406, false)]
        [InlineData(500, false)]
        [InlineData(400, true)]
        [InlineData(406, true)]
        [InlineData(500, true)]
        public void HttpFailuresRemainGetErrorsAndDisposeTheReturnedBody(int status, bool stringContent)
        {
            using (var transport = new SearchTransport(
                "{\"status\":false,\"messages\":{\"query_search\":[\"fixture-private-response\"]}}",
                status, stringContent: stringContent))
            {
                Assert.Null(transport.Manager.SearchOptimizationProfiles("Test", out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.Contains(status.ToString(CultureInfo.InvariantCulture), message);
                Assert.DoesNotContain("fixture-private-response", message);
                AssertSearchRequest(transport, "Test");
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresUseTheExistingErrorShapeAndDisposeTheRequest(string failure)
        {
            using (var transport = new SearchTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.SearchOptimizationProfiles("Test", out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertSearchRequest(transport, "Test");
                Assert.False(transport.RequestStream.CanRead);
                Assert.Null(transport.Response);
            }
        }

        [Fact]
        public void MissingResponseContentReturnsNullWithoutInventingAResult()
        {
            using (var transport = new SearchTransport(null, 204))
            {
                Assert.Null(transport.Manager.SearchOptimizationProfiles(null, out var error));
                Assert.Null(error);
                AssertSearchRequest(transport, null);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallersSynchronizationContext()
        {
            using (var transport = new SearchTransport("{}"))
            {
                var work = Task.Run(() =>
                {
                    SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                    try
                    {
                        var result = transport.Manager.SearchOptimizationProfiles("Test", out var error);
                        return Tuple.Create(result, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(null); }
                });
                Assert.True(work.Wait(TimeSpan.FromSeconds(5)));
                Assert.NotNull(work.Result.Item1);
                Assert.Null(work.Result.Item2);
                AssertSearchRequest(transport, "Test");
                AssertDisposed(transport);
            }
        }

        [Fact]
        public void ExistingDefaultListRetainsItsBodylessGetAndTypedEnvelope()
        {
            using (var transport = new SearchTransport(CompleteResponse))
            {
                var result = transport.Manager.GetOptimizationProfiles(out var error);
                Assert.Null(error);
                Assert.Equal(2, result.Items.Length);
                Assert.Null(result.Items[1]);
                Assert.Equal("fixture-profile", (string)result.Items[0]["optimization_profile_id"]);
                Assert.Equal(JTokenType.String, result.Items[0]["created_at"].Type);
                AssertCommonRequest(transport);
                Assert.Null(transport.Body);
                Assert.Null(transport.RequestStream);
                Assert.Null(transport.MediaType);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        private static void AssertSearchRequest(SearchTransport transport, string querySearch)
        {
            AssertCommonRequest(transport);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            var body = JObject.Parse(transport.Body);
            Assert.Equal(querySearch == null ? 0 : 1, body.Count);
            if (querySearch == null) Assert.Null(body.Property("query_search"));
            else Assert.Equal(querySearch, (string)body["query_search"]);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertCommonRequest(SearchTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.Count);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(ProfilesPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? 0 : 1, query.Count);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? null : transport.ApiKey, query["api_key"]);
            Assert.Null(query["query_search"]);
        }

        private static void AssertDisposed(SearchTransport transport)
        {
            Assert.False(transport.RequestStream.CanRead);
            if (transport.StringResponse != null) Assert.True(transport.StringResponse.IsDisposed);
            else Assert.True(transport.ResponseStream.IsDisposed);
        }

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class SearchTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool stringContent;
            private readonly string failure;
            internal readonly string ApiKey;
            internal readonly Route4MeManagerV5 Manager;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int Count;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Accept;
            internal string Body;
            internal string MediaType;
            internal string Charset;
            internal bool CanBeCanceled;
            internal Stream RequestStream;
            internal TrackingStream ResponseStream;
            internal TrackingStringContent StringResponse;
            internal HttpResponseMessage Response;

            internal SearchTransport(string payload, int status = 200, bool stringContent = false,
                string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload; this.status = status; this.stringContent = stringContent; this.failure = failure;
                ApiKey = apiKey;
                Manager = new Route4MeManagerV5(apiKey, authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    Client = HttpClientHolderManager.CreateHttpClient(authority, new Handler(this));
                    return new HttpClientHolder(Client, "offline-optimization-profile-search.invalid");
                });
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                await Task.Yield();
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                CanBeCanceled = token.CanBeCanceled;
                if (request.Content != null)
                {
                    MediaType = request.Content.Headers.ContentType.MediaType;
                    Charset = request.Content.Headers.ContentType.CharSet;
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                Response = new HttpResponseMessage((HttpStatusCode)status) { RequestMessage = request };
                if (payload != null)
                {
                    if (stringContent) Response.Content = StringResponse = new TrackingStringContent(payload);
                    else Response.Content = new StreamContent(ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload)));
                }
                return Response;
            }

            public void Dispose() { Response?.Dispose(); Client?.Dispose(); }

            private sealed class Handler : HttpMessageHandler
            {
                private readonly SearchTransport owner;
                internal Handler(SearchTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed;
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class TrackingStringContent : StringContent
        {
            internal bool IsDisposed;
            internal TrackingStringContent(string value) : base(value, Encoding.UTF8, "application/json") { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
