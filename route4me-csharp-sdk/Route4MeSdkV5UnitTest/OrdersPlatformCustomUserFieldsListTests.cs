using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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
    public class OrdersPlatformCustomUserFieldsListTests
    {
        private const string FixtureKey = "fixture";
        private const string FieldsPath = "/modules/api/v5.0/orders-platform/order-custom-user-fields";

        [Theory]
        [InlineData("fixture /?&=+# café 日本語 %26")]
        [InlineData(null)]
        [InlineData("")]
        public void ListsFieldsWithTheCompleteJsonResponse(string apiKey)
        {
            const string uuid = "12345678-1234-1234-1234-1234567890ab";
            const string json = "{\"data\":[{\"order_custom_field_uuid\":\"" + uuid +
                "\",\"order_custom_field_label\":\"Delivery window – café\",\"order_custom_field_type_info\":{" +
                "\"short_label\":\"Window\",\"fraction\":0.1234567890123456789012345678," +
                "\"timestamp\":\"2026-01-02T03:04:05Z\",\"extra\":[false,null]}}]," +
                "\"metadata\":{\"count\":9007199254740993},\"extra\":null}";
            using (var handler = new RecordingHandler(json))
            {
                var response = handler.CreateManager(apiKey).GetOrdersPlatformCustomUserFields(out var error);

                Assert.Null(error);
                var field = Assert.Single(Assert.IsType<JArray>(response["data"]));
                Assert.Equal(uuid, (string)field["order_custom_field_uuid"]);
                Assert.Equal("Delivery window – café", (string)field["order_custom_field_label"]);
                var info = Assert.IsType<JObject>(field["order_custom_field_type_info"]);
                Assert.Equal("Window", (string)info["short_label"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)info["fraction"]);
                Assert.Equal(JTokenType.String, info["timestamp"].Type);
                Assert.Equal("2026-01-02T03:04:05Z", (string)info["timestamp"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[false,null]"), info["extra"]));
                Assert.Equal(9007199254740993L, (long)response["metadata"]["count"]);
                Assert.Equal(JTokenType.Null, response["extra"].Type);
                AssertRequest(handler, apiKey);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null}")]
        [InlineData("null")]
        [InlineData("")]
        public void PreservesEmptyOrNullResponses(string json)
        {
            using (var handler = new RecordingHandler(json))
            {
                var response = handler.CreateManager(FixtureKey).GetOrdersPlatformCustomUserFields(out var error);

                Assert.Null(error);
                if (json.Length == 0 || json == "null") Assert.Null(response);
                else Assert.True(JToken.DeepEquals(JToken.Parse(json), response));
                AssertRequest(handler, FixtureKey);
            }
        }

        [Theory]
        [InlineData(404, "{}", false)]
        [InlineData(200, "{}", true)]
        [InlineData(200, "{broken", false)]
        [InlineData(200, "[]", false)]
        public void ReturnsSdkErrorsWithoutRetrying(int status, string json, bool transportFailure)
        {
            using (var handler = new RecordingHandler(json, (HttpStatusCode)status, transportFailure))
            {
                Assert.Null(handler.CreateManager(FixtureKey).GetOrdersPlatformCustomUserFields(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages);
                AssertRequest(handler, FixtureKey);
            }
        }

        private static void AssertRequest(RecordingHandler handler, string apiKey)
        {
            Assert.Equal("https://wh.route4me.com", handler.Authority);
            Assert.Equal(1, handler.RequestCount);
            Assert.Equal(HttpMethod.Get, handler.Method);
            Assert.Equal(FieldsPath, handler.Uri.AbsolutePath);
            Assert.Empty(handler.Uri.Fragment);
            Assert.False(handler.HasBody);
            Assert.Equal("application/json", handler.Accept);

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
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            }

            internal string Authority { get; private set; }
            internal int RequestCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HasBody { get; private set; }
            internal string Accept { get; private set; }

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
                Accept = request.Headers.Accept.ToString();
                if (transportFailure) throw new HttpRequestException("Offline field list failure.");

                return Task.FromResult(new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json)))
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
