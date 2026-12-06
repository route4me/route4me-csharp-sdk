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
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaSystemAlgorithmsTests
    {
        private const string FixtureApiKey = "fixture-key";
        private const string AlgorithmsPath = "/api/v1/algos/";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesCompleteAlgorithmRowsAndAdditionalFields(string culture)
        {
            const string payload = "{'data':[{'algo_id':'0123456789ABCDEF0123456789ABCDEF'," +
                "'algo_name':'Café 日本語','algo_params':{'precision':0.1234567890123456789012345678," +
                "'thresholds':[0,false,null]},'created_at':9007199254740993,'detection_type':0}," +
                "{'algo_id':'second','algo_name':'Second algorithm','algo_params':{},'created_at':0," +
                "'detection_type':1,'future':{'flag':false}}]," +
                "'metadata':{'timestamp':'2030-01-02T03:04:05Z','token':null}}";
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new AlgorithmsTransport(payload))
                {
                    var result = transport.Manager.GetOaSystemAlgorithms(out var error);

                    Assert.Equal(string.Empty, error);
                    Assert.True(JToken.DeepEquals(Parse(payload), result));
                    Assert.Equal(JTokenType.String, result["metadata"]["timestamp"].Type);
                    Assert.False(transport.ResponseStream.CanRead);
                    AssertAlgorithmsGet(transport);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%23+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new AlgorithmsTransport("{'data':[]}", apiKey: apiKey))
            {
                var result = transport.Manager.GetOaSystemAlgorithms(out var error);
                Assert.Equal(string.Empty, error);
                Assert.Empty((JArray)result["data"]);
                AssertAlgorithmsGet(transport, apiKey);
            }
        }

        [Theory]
        [InlineData("{'data':[]}")]
        [InlineData("{'data':null}")]
        [InlineData("{}")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void PreservesTheMeaningOfEmptyAndNullSuccess(string payload)
        {
            using (var transport = new AlgorithmsTransport(payload))
            {
                var result = transport.Manager.GetOaSystemAlgorithms(out var error);

                Assert.Equal(string.Empty, error);
                if (string.IsNullOrWhiteSpace(payload) || payload == "null")
                    Assert.Null(result);
                else
                    Assert.True(JToken.DeepEquals(Parse(payload), result));

                AssertAlgorithmsGet(transport);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("17")]
        [InlineData("{'fixture-response-secret':]")]
        public void InvalidJsonReturnsAFixedError(string payload)
        {
            using (var transport = new AlgorithmsTransport(payload))
            {
                Assert.Null(transport.Manager.GetOaSystemAlgorithms(out var error));
                Assert.Equal("OA system algorithms response was not a JSON object.", error);
                AssertAlgorithmsGet(transport);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void FailedRequestsReturnAFixedError(string failure)
        {
            using (var transport = new AlgorithmsTransport("fixture-response-secret", failure: failure))
            {
                Assert.Null(transport.Manager.GetOaSystemAlgorithms(out var error));
                Assert.Equal("OA system algorithms request failed.", error);
                AssertAlgorithmsGet(transport);
            }
        }

        [Fact]
        public void ExistingGroupedStatisticsRequestRemainsDistinct()
        {
            using (var transport = new AlgorithmsTransport("{'data':[]}"))
            {
                var result = transport.Manager.GetGroupedStatistics(GroupedStatistic.GpsTracksReceived, 10, 20,
                    out var error);
                Assert.Equal(string.Empty, error);
                Assert.Empty((JArray)result["data"]);
                AssertGet(transport);
                Assert.Equal("/api/v1/statistics/gps-track/received/count-grouped", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal(FixtureApiKey, query["api_key"]);
                Assert.Equal("10", query["from_ts"]);
                Assert.Equal("20", query["trim_ts"]);
            }
        }

        private static void AssertAlgorithmsGet(AlgorithmsTransport transport, string apiKey = FixtureApiKey)
        {
            AssertGet(transport);
            Assert.Equal(AlgorithmsPath, transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 0 : 1, query.Count);
            if (!string.IsNullOrEmpty(apiKey))
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
        }

        private static void AssertGet(AlgorithmsTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://oa.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasContent);
        }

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

        private sealed class AlgorithmsTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            private HttpClient client;

            internal AlgorithmsTransport(string payload, string failure = null, string apiKey = FixtureApiKey)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManager(apiKey, Acquire);
            }

            internal Route4MeManager Manager { get; }
            internal int AcquireCount { get; private set; }
            internal int SendCount { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasContent { get; private set; }
            internal Stream ResponseStream { get; private set; }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(client, "offline-oa-system-algorithms.invalid");
            }

            private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                SendCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                HasContent = request.Content != null;
                if (failure == "transport") throw new HttpRequestException("fixture-key fixture-response-secret");
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));

                var status = failure == "404" ? HttpStatusCode.NotFound : HttpStatusCode.OK;
                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return Task.FromResult(response);
            }

            public void Dispose()
            {
                response?.Dispose();
                client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly AlgorithmsTransport owner;

                internal FakeHandler(AlgorithmsTransport owner)
                {
                    this.owner = owner;
                }

                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request);
            }
        }
    }
}
