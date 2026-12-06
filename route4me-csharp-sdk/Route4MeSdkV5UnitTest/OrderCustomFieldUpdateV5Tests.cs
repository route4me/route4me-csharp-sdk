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
    public class OrderCustomFieldUpdateV5Tests
    {
        private const string FixtureKey = "fixture";
        private const string FieldsPath = "/modules/api/v5.0/orders/custom-fields/";

        [Theory]
        [InlineData(9007199254740993L, "fixture /?&=+# café 日本語 %26")]
        [InlineData(0L, null)]
        [InlineData(long.MaxValue, "")]
        public void UpdatesOnlySuppliedFieldsAndRetainsTheCompleteResponse(long fieldId, string apiKey)
        {
            var changes = new JObject
            {
                ["order_custom_field_label"] = "Fenêtre de livraison",
                ["order_custom_field_type"] = JValue.CreateNull(),
                ["order_custom_field_type_info"] = new JObject { ["short_label"] = "Fenêtre" }
            };
            var before = changes.ToString(Formatting.None);
            var json = "{\"status\":true,\"code\":200,\"data\":{\"order_custom_field_id\":" +
                fieldId.ToString(CultureInfo.InvariantCulture) + ",\"root_owner_member_id\":7," +
                "\"order_custom_field_name\":\"existing_name\",\"order_custom_field_label\":\"Fenêtre de livraison\"," +
                "\"order_custom_field_type\":null,\"order_custom_field_type_info\":{\"short_label\":\"Fenêtre\"," +
                "\"fraction\":0.1234567890123456789012345678,\"timestamp\":\"2026-01-02T03:04:05Z\"}},\"extra\":null}";
            using (var handler = new RecordingHandler(json))
            {
                var response = handler.CreateManager(apiKey).UpdateOrderCustomField(fieldId, changes, out var error);

                Assert.Null(error);
                Assert.True((bool)response["status"]);
                Assert.Equal(200, (int)response["code"]);
                var field = Assert.IsType<JObject>(response["data"]);
                Assert.Equal(fieldId, (long)field["order_custom_field_id"]);
                Assert.Equal(7, (int)field["root_owner_member_id"]);
                Assert.Equal("existing_name", (string)field["order_custom_field_name"]);
                Assert.Equal("Fenêtre de livraison", (string)field["order_custom_field_label"]);
                Assert.Equal(JTokenType.Null, field["order_custom_field_type"].Type);
                var info = Assert.IsType<JObject>(field["order_custom_field_type_info"]);
                Assert.Equal("Fenêtre", (string)info["short_label"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)info["fraction"]);
                Assert.Equal(JTokenType.String, info["timestamp"].Type);
                Assert.Equal("2026-01-02T03:04:05Z", (string)info["timestamp"]);
                Assert.Equal(JTokenType.Null, response["extra"].Type);
                Assert.Equal(before, changes.ToString(Formatting.None));
                AssertRequest(handler, fieldId, apiKey, before);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"order_custom_field_type_info\":null}")]
        [InlineData("{\"order_custom_field_label\":null}")]
        public void KeepsOmittedFieldsAndExplicitNullsDistinct(string payload)
        {
            using (var handler = new RecordingHandler("{}"))
            {
                var result = handler.CreateManager(FixtureKey).UpdateOrderCustomField(17, JObject.Parse(payload),
                    out var error);

                Assert.Null(error);
                Assert.Empty(result.Properties());
                AssertRequest(handler, 17, FixtureKey, payload);
            }
        }

        [Theory]
        [InlineData(-1L, "{}")]
        [InlineData(0L, null)]
        [InlineData(0L, "{\"order_custom_field_name\":\"renamed\"}")]
        [InlineData(0L, "{\"note\":\"unsupported\"}")]
        [InlineData(0L, "{\"order_custom_field_label\":1}")]
        [InlineData(0L, "{\"order_custom_field_type\":[]}")]
        [InlineData(0L, "{\"order_custom_field_type_info\":[]}")]
        public void RejectsInvalidInputBeforeSendingAnyMutation(long id, string payload)
        {
            var changes = payload == null ? null : JObject.Parse(payload);
            using (var handler = new RecordingHandler("{}"))
            {
                Assert.Null(handler.CreateManager(FixtureKey).UpdateOrderCustomField(id, changes, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages);
                Assert.Equal(0, handler.RequestCount);
            }
        }

        [Theory]
        [InlineData(406, "{\"status\":false,\"code\":406,\"messages\":{\"field\":[\"Unknown field\"]}}", false)]
        [InlineData(200, "{}", true)]
        [InlineData(200, "{broken", false)]
        [InlineData(200, "[]", false)]
        public void ReturnsSdkErrorsWithoutRetrying(int status, string json, bool transportFailure)
        {
            using (var handler = new RecordingHandler(json, (HttpStatusCode)status, transportFailure))
            {
                Assert.Null(handler.CreateManager(FixtureKey).UpdateOrderCustomField(17, new JObject(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages);
                if (status == 406)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Unknown field", Assert.Single(error.Messages["field"]));
                }
                AssertRequest(handler, 17, FixtureKey, "{}");
            }
        }

        [Theory]
        [InlineData(204, "")]
        [InlineData(200, "null")]
        [InlineData(200, " \t\r\n")]
        public void ReturnsNullWithoutAnErrorForEmptyOrNullSuccess(int status, string json)
        {
            using (var handler = new RecordingHandler(json, (HttpStatusCode)status))
            {
                Assert.Null(handler.CreateManager(FixtureKey).UpdateOrderCustomField(17, new JObject(), out var error));
                Assert.Null(error);
                AssertRequest(handler, 17, FixtureKey, "{}");
            }
        }

        private static void AssertRequest(RecordingHandler handler, long id, string apiKey, string body)
        {
            Assert.Equal("https://wh.route4me.com", handler.Authority);
            Assert.Equal(1, handler.RequestCount);
            Assert.Equal(HttpMethod.Put, handler.Method);
            Assert.Equal(FieldsPath + id.ToString(CultureInfo.InvariantCulture), handler.Uri.AbsolutePath);
            Assert.Empty(handler.Uri.Fragment);
            Assert.Equal("application/json", handler.MediaType);
            Assert.Equal("utf-8", handler.Charset);
            Assert.Equal(body, handler.Body);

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
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }
            internal string Charset { get; private set; }

            internal Route4MeManagerV5 CreateManager(string apiKey)
            {
                return new Route4MeManagerV5(apiKey, authority =>
                {
                    Authority = authority;
                    return new HttpClientHolder(client, "offline.invalid");
                });
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                MediaType = request.Content?.Headers.ContentType?.MediaType;
                Charset = request.Content?.Headers.ContentType?.CharSet;
                if (transportFailure) throw new HttpRequestException("Offline field update failure.");

                return new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json)))
                };
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
