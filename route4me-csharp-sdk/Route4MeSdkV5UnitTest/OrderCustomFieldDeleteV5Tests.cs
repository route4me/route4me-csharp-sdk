using System;
using System.Globalization;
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
    public class OrderCustomFieldDeleteV5Tests
    {
        private const string FixtureKey = "fixture";
        private const string FieldsPath = "/modules/api/v5.0/orders/custom-fields/";

        [Theory]
        [InlineData(9007199254740993L, "fixture /?&=+# café 日本語 %26")]
        [InlineData(0L, null)]
        [InlineData(long.MaxValue, "")]
        public void DeletesUsingABodylessRequestAndRetainsTheCompleteStatus(long id, string apiKey)
        {
            const string json = "{\"status\":true,\"code\":200,\"extra\":{\"label\":\"Fenêtre\"," +
                "\"fraction\":0.1234567890123456789012345678,\"timestamp\":\"2026-01-02T03:04:05Z\"," +
                "\"id\":9007199254740993,\"value\":null}}";
            using (var handler = new RecordingHandler(json))
            {
                var response = handler.CreateManager(apiKey).DeleteOrderCustomField(id, out var error);

                Assert.Null(error);
                Assert.True((bool)response["status"]);
                Assert.Equal(200, (int)response["code"]);
                var extra = Assert.IsType<JObject>(response["extra"]);
                Assert.Equal("Fenêtre", (string)extra["label"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)extra["fraction"]);
                Assert.Equal(JTokenType.String, extra["timestamp"].Type);
                Assert.Equal("2026-01-02T03:04:05Z", (string)extra["timestamp"]);
                Assert.Equal(9007199254740993L, (long)extra["id"]);
                Assert.Equal(JTokenType.Null, extra["value"].Type);
                AssertRequest(handler, id, apiKey);
            }
        }

        [Fact]
        public void RejectsNegativeFieldIdsBeforeSendingAnyMutation()
        {
            using (var handler = new RecordingHandler("{}"))
            {
                Assert.Null(handler.CreateManager(FixtureKey).DeleteOrderCustomField(-1, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages);
                Assert.Null(handler.Authority);
                Assert.Equal(0, handler.RequestCount);
            }
        }

        [Theory]
        [InlineData(200, "{\"status\":false,\"code\":200}")]
        [InlineData(200, "{}")]
        [InlineData(200, "null")]
        [InlineData(204, "")]
        [InlineData(200, " \t\r\n")]
        public void KeepsStatusFalseAndEmptySuccessResponsesDistinct(int status, string json)
        {
            using (var handler = new RecordingHandler(json, (HttpStatusCode)status))
            {
                var result = handler.CreateManager(FixtureKey).DeleteOrderCustomField(17, out var error);

                Assert.Null(error);
                if (string.IsNullOrWhiteSpace(json) || json == "null") Assert.Null(result);
                else Assert.True(JToken.DeepEquals(JToken.Parse(json), result));
                AssertRequest(handler, 17, FixtureKey);
            }
        }

        [Theory]
        [InlineData("{\"status\":false,\"code\":404,\"messages\":{\"field\":[\"Unknown field\"]}}", true)]
        [InlineData("Not Found", false)]
        public void NotFoundReturnsTheSdkErrorWithoutRetrying(string json, bool structured)
        {
            using (var handler = new RecordingHandler(json, HttpStatusCode.NotFound))
            {
                Assert.Null(handler.CreateManager(FixtureKey).DeleteOrderCustomField(17, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(404, error.Code);
                if (structured) Assert.Equal("Unknown field", Assert.Single(error.Messages["field"]));
                else Assert.Equal(json, Assert.Single(error.Messages["Response"]));
                AssertRequest(handler, 17, FixtureKey);
            }
        }

        [Theory]
        [InlineData("{broken", false)]
        [InlineData("[]", false)]
        [InlineData("{}", true)]
        public void ParsingAndTransportFailuresReturnTheSdkError(string json, bool transportFailure)
        {
            using (var handler = new RecordingHandler(json, transportFailure: transportFailure))
            {
                Assert.Null(handler.CreateManager(FixtureKey).DeleteOrderCustomField(17, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages);
                AssertRequest(handler, 17, FixtureKey);
            }
        }

        private static void AssertRequest(RecordingHandler handler, long id, string apiKey)
        {
            Assert.Equal("https://wh.route4me.com", handler.Authority);
            Assert.Equal(1, handler.RequestCount);
            Assert.Equal(HttpMethod.Delete, handler.Method);
            Assert.Equal(FieldsPath + id.ToString(CultureInfo.InvariantCulture), handler.Uri.AbsolutePath);
            Assert.Empty(handler.Uri.Fragment);
            Assert.False(handler.HasBody);

            var query = HttpUtility.ParseQueryString(handler.Uri.Query);
            if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
            else
            {
                Assert.Single(query.AllKeys);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string json;
            private readonly HttpStatusCode status;
            private readonly bool transportFailure;
            private readonly HttpClient client;

            internal RecordingHandler(string json, HttpStatusCode status = HttpStatusCode.OK, bool transportFailure = false)
            {
                this.json = json;
                this.status = status;
                this.transportFailure = transportFailure;
                client = new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri("https://offline.invalid/") };
            }

            internal string Authority { get; private set; }
            internal int RequestCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HasBody { get; private set; }

            internal Route4MeManagerV5 CreateManager(string apiKey)
            {
                return new Route4MeManagerV5(apiKey, authority =>
                {
                    Authority = authority;
                    return new HttpClientHolder(client, "offline.invalid");
                });
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (transportFailure) throw new HttpRequestException("Offline field delete failure.");

                return Task.FromResult(new HttpResponseMessage(status)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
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
