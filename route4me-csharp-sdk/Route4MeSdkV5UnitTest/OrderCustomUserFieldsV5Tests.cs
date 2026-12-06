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
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OrderCustomUserFieldsV5Tests
    {
        private const string Path = "/modules/api/v5.0/order-custom-user-fields";
        private const string CustomFieldsPath = "/modules/api/v5.0/orders/custom-fields";
        private const string PlatformCreatePath = "/modules/api/v5.0/orders-platform/order-custom-user-fields";
        private const string TypeInfo = "order_custom_field_type_info";

        [Fact]
        public void RetrievesFieldDefinitionsWithTheirApiValues()
        {
            const string json = "{\"data\":[{\"order_custom_field_id\":2147483650," +
                "\"root_owner_member_id\":7,\"order_custom_field_name\":\"delivery_window\"," +
                "\"order_custom_field_label\":\"Delivery window\",\"order_custom_field_type\":\"select\"," +
                "\"order_custom_field_type_info\":[\"2025-05-01T12:30:00Z\",\"evening\"],\"new_field\":null}]}";
            var handler = new RecordingHandler(json);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetOrderCustomUserFields(out var error);

                Assert.Null(error);
                var field = Assert.Single(result.Data);
                Assert.Equal(2147483650L, (long)field["order_custom_field_id"]);
                Assert.Equal("Delivery window", (string)field["order_custom_field_label"]);
                var typeInfo = (JArray)field["order_custom_field_type_info"];
                Assert.Equal(JTokenType.String, typeInfo[0].Type);
                Assert.Equal("2025-05-01T12:30:00Z", (string)typeInfo[0]);
                Assert.Equal("evening", (string)typeInfo[1]);
                Assert.Equal(JTokenType.Null, field["new_field"].Type);
                Assert.Equal(HttpMethod.Get, handler.Method);
                Assert.Equal(Path, handler.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(handler.Uri.Query);
                Assert.Equal("fixture", query["api_key"]);
                Assert.Single(query.AllKeys);
                Assert.False(handler.HasBody);
            }
        }

        [Fact]
        public void EmptyDataStaysEmpty()
        {
            var handler = new RecordingHandler("{\"data\":[]}");
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetOrderCustomUserFields(out var error);
                Assert.Null(error);
                Assert.Empty(result.Data);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":null}")]
        public void MissingOrNullDataStaysNull(string json)
        {
            var handler = new RecordingHandler(json);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetOrderCustomUserFields(out var error);
                Assert.Null(error);
                Assert.Null(result.Data);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("json")]
        public void FailureReturnsTheSdkError(string failure)
        {
            var handler = new RecordingHandler("{broken",
                failure == "http" ? HttpStatusCode.BadRequest : HttpStatusCode.OK,
                transportFailure: failure == "transport");
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).GetOrderCustomUserFields(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages);
            }
        }

        [Fact]
        public void LegacyMethodRetainsTheExistingPathAndArrayResponse()
        {
            var handler = new RecordingHandler("[{\"order_custom_field_id\":7," +
                "\"order_custom_field_name\":\"legacy\",\"order_custom_field_type_info\":{\"short_label\":\"Old\"}}]");
            using (var client = CreateClient(handler))
            {
                var manager = new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                var result = manager.GetOrderCustomUserFields(out var error);

                Assert.Equal(string.Empty, error);
                var field = Assert.Single(result);
                Assert.Equal(7, field.OrderCustomFieldId);
                Assert.Equal("Old", field.OrderCustomFieldTypeInfo["short_label"]);
                Assert.Equal("/api.v4/order_custom_user_fields.php", handler.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Get, handler.Method);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語 %26")]
        [InlineData(null)]
        [InlineData("")]
        public void ListsOrderCustomFieldsWithTheCompleteNestedResponse(string apiKey)
        {
            const string json = "{\"status\":true,\"code\":0,\"data\":[{\"status\":true,\"code\":200,\"data\":{" +
                "\"order_custom_field_id\":9007199254740993,\"root_owner_member_id\":7,\"order_custom_field_name\":\"delivery_window\"," +
                "\"order_custom_field_label\":\"Delivery window – café\",\"order_custom_field_type\":\"text\"," +
                "\"order_custom_field_type_info\":{\"fraction\":0.1234567890123456789012345678," +
                "\"timestamp\":\"2026-01-02T03:04:05Z\",\"extra\":[false,null]}}}],\"extra\":null}";
            var handler = new RecordingHandler(json);
            using (var client = CreateClient(handler))
            {
                var response = CreateManager(client, apiKey).GetOrderCustomFields(out var error);

                Assert.Null(error);
                Assert.True((bool)response["status"]);
                Assert.Equal(0, (int)response["code"]);
                Assert.Equal(JTokenType.Null, response["extra"].Type);
                var row = Assert.Single(Assert.IsType<JArray>(response["data"]));
                Assert.True((bool)row["status"]);
                Assert.Equal(200, (int)row["code"]);
                var field = Assert.IsType<JObject>(row["data"]);
                Assert.Equal(9007199254740993L, (long)field["order_custom_field_id"]);
                Assert.Equal(7, (int)field["root_owner_member_id"]);
                Assert.Equal("delivery_window", (string)field["order_custom_field_name"]);
                Assert.Equal("Delivery window – café", (string)field["order_custom_field_label"]);
                Assert.Equal("text", (string)field["order_custom_field_type"]);
                var metadata = Assert.IsType<JObject>(field[TypeInfo]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)metadata["fraction"]);
                Assert.Equal(JTokenType.String, metadata["timestamp"].Type);
                Assert.Equal("2026-01-02T03:04:05Z", (string)metadata["timestamp"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[false,null]"), metadata["extra"]));
                AssertCustomFieldListRequest(handler, apiKey);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null}")]
        [InlineData("null")]
        [InlineData("")]
        public void ListPreservesEmptyOrNullResponses(string payload)
        {
            var handler = new RecordingHandler(payload);
            using (var client = CreateClient(handler))
            {
                var response = CreateManager(client).GetOrderCustomFields(out var error);

                Assert.Null(error);
                if (payload.Length == 0 || payload == "null") Assert.Null(response);
                else Assert.True(JToken.DeepEquals(JToken.Parse(payload), response));
                AssertCustomFieldListRequest(handler, "fixture");
            }
        }

        [Theory]
        [InlineData(404, "{}", false)]
        [InlineData(200, "{}", true)]
        [InlineData(200, "{broken", false)]
        [InlineData(200, "[]", false)]
        public void ListReturnsSdkErrorsWithoutRetrying(int status, string payload, bool transportFailure)
        {
            var handler = new RecordingHandler(payload, (HttpStatusCode)status, transportFailure);
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).GetOrderCustomFields(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages);
                AssertCustomFieldListRequest(handler, "fixture");
            }
        }

        [Theory]
        [InlineData("object", "fixture /?&=+# café 日本語")]
        [InlineData("absent", null)]
        [InlineData("null", "")]
        public void CreatesFieldWithExactPayloadAndCompleteResponse(string metadata, string apiKey)
        {
            var field = CreateField();
            if (metadata == "object")
                field[TypeInfo] = new JObject { ["options"] = new JArray("morning", false, 0, null) };
            else if (metadata == "null")
                field[TypeInfo] = JValue.CreateNull();
            var owner = new JObject { ["field"] = field };
            var original = field.ToString(Formatting.None);
            const string response = "{\"status\":true,\"code\":200,\"data\":{\"order_custom_field_id\":9007199254740993," +
                "\"order_custom_field_type_info\":{\"updated\":\"2026-02-03T04:05:06+01:00\"," +
                "\"amount\":0.1234567890123456789012345678}},\"future\":[null,false]}";
            var handler = new RecordingHandler(response);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client, apiKey).CreateOrderCustomField(field, out var error);

                Assert.Null(error);
                Assert.True((bool)result["status"]);
                Assert.Equal(200, (int)result["code"]);
                Assert.Equal(9007199254740993L, (long)result["data"]["order_custom_field_id"]);
                var info = result["data"][TypeInfo];
                Assert.Equal(JTokenType.String, info["updated"].Type);
                Assert.Equal("2026-02-03T04:05:06+01:00", (string)info["updated"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)info["amount"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,false]"), result["future"]));
                Assert.Equal(1, handler.RequestCount);
                Assert.Equal(HttpMethod.Post, handler.Method);
                Assert.Equal(CustomFieldsPath, handler.Uri.AbsolutePath);
                Assert.Equal(string.Empty, handler.Uri.Fragment);
                Assert.Equal("application/json", handler.MediaType);
                Assert.Equal("utf-8", handler.Charset);
                Assert.Equal(original, handler.Body);
                Assert.Equal(original, field.ToString(Formatting.None));
                Assert.Same(field, owner["field"]);

                var query = HttpUtility.ParseQueryString(handler.Uri.Query);
                if (string.IsNullOrEmpty(apiKey))
                    Assert.Empty(query.AllKeys);
                else
                {
                    Assert.Single(query.AllKeys);
                    Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
                }
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("order_custom_field_name", null)]
        [InlineData("order_custom_field_label", null)]
        [InlineData("order_custom_field_type", null)]
        [InlineData("order_custom_field_label", "null")]
        [InlineData("order_custom_field_type", "42")]
        [InlineData(TypeInfo, "[]")]
        public void RejectsMissingOrInvalidFieldDefinitions(string property, string value)
        {
            var field = property == null ? null : CreateField();
            if (field != null)
            {
                if (value == null) field.Remove(property);
                else field[property] = JToken.Parse(value);
            }

            var handler = new RecordingHandler("{}");
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).CreateOrderCustomField(field, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                Assert.Equal(0, handler.RequestCount);
            }
        }

        [Theory]
        [InlineData("http", "{\"status\":false,\"code\":406,\"messages\":{\"field\":[\"Duplicate name\"]}}")]
        [InlineData("transport", "{}")]
        [InlineData("json", "{broken")]
        [InlineData("json", "[]")]
        public void CreateFailuresReturnTheSdkError(string failure, string payload)
        {
            var handler = new RecordingHandler(payload,
                failure == "http" ? (HttpStatusCode)406 : HttpStatusCode.OK, transportFailure: failure == "transport");
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).CreateOrderCustomField(CreateField(), out var error));
                Assert.False(error.Status);
                if (failure == "http")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Duplicate name", Assert.Single(error.Messages["field"]));
                }
                else Assert.NotEmpty(error.Messages["Error"]);
                Assert.Equal(1, handler.RequestCount);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptyOrNullCreateResponseStaysNull(string payload)
        {
            var handler = new RecordingHandler(payload);
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).CreateOrderCustomField(CreateField(), out var error));
                Assert.Null(error);
            }
        }

        [Fact]
        public void LegacyCreateKeepsItsExistingPathAndTypedResponse()
        {
            var handler = new RecordingHandler("{\"result\":\"OK\",\"affected\":1,\"data\":{\"order_custom_field_id\":7}}");
            using (var client = CreateClient(handler))
            {
                var manager = new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                var result = manager.CreateOrderCustomUserField(new OrderCustomFieldParameters
                {
                    OrderCustomFieldName = "delivery_window"
                }, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal("OK", result.Result);
                Assert.Equal(7, result.Data.OrderCustomFieldId);
                Assert.Equal("/api.v4/order_custom_user_fields.php", handler.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Post, handler.Method);
                Assert.Equal("delivery_window", (string)JObject.Parse(handler.Body)["order_custom_field_name"]);
            }
        }

        [Theory]
        [InlineData("data", true, "fixture /?&=+# café 日本語 %26")]
        [InlineData("Data", false, null)]
        [InlineData("data", false, "")]
        public void PlatformCreateSendsExactJsonAndPreservesTheCreatedUuid(string envelope, bool includeOptions, string apiKey)
        {
            var field = CreateField();
            field[TypeInfo] = includeOptions
                ? new JObject { ["options"] = new JArray("morning", false, 0, null), ["short_label"] = "Window" }
                : new JObject();
            field["future"] = new JObject { ["value"] = JValue.CreateNull() };
            var owner = new JObject { ["field"] = field };
            var original = field.ToString(Formatting.None);
            const string fieldUuid = "0123456789ABCDEF0123456789ABCDEF";
            var payload = "{\"" + envelope + "\":{\"order_custom_field_uuid\":\"" + fieldUuid + "\"," +
                "\"order_custom_field_id\":9007199254740993,\"order_custom_field_type_info\":{" +
                "\"updated\":\"2030-01-02T03:04:05Z\",\"amount\":0.1234567890123456789012345678}}," +
                "\"future\":[null,false,0]}";
            var handler = new RecordingHandler(payload);
            using (var client = CreateClient(handler))
            {
                string authority = null;
                var manager = new Route4MeManagerV5(apiKey, address =>
                {
                    authority = address;
                    return new HttpClientHolder(client, "offline.invalid");
                });
                var result = manager.CreateOrdersPlatformCustomUserField(field, out var error);

                Assert.Null(error);
                var created = result[envelope];
                Assert.Equal(fieldUuid, (string)created["order_custom_field_uuid"]);
                Assert.Equal(9007199254740993L, (long)created["order_custom_field_id"]);
                Assert.Equal(JTokenType.String, created[TypeInfo]["updated"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)created[TypeInfo]["amount"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,false,0]"), result["future"]));
                Assert.Equal("https://wh.route4me.com", authority);
                Assert.Equal(original, handler.Body);
                Assert.Equal(original, field.ToString(Formatting.None));
                Assert.Same(field, owner["field"]);
                AssertPlatformPost(handler, apiKey);
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("order_custom_field_name", null)]
        [InlineData("order_custom_field_label", null)]
        [InlineData("order_custom_field_type", null)]
        [InlineData("order_custom_field_name", "42")]
        [InlineData(TypeInfo, null)]
        [InlineData(TypeInfo, "null")]
        [InlineData(TypeInfo, "[]")]
        [InlineData(TypeInfo, "\"text\"")]
        public void PlatformCreateRequiresStringFieldsAndAMetadataObject(string property, string value)
        {
            var field = property == null ? null : CreateField();
            if (field != null)
            {
                field[TypeInfo] = new JObject();
                if (value == null) field.Remove(property);
                else field[property] = JToken.Parse(value);
            }

            var handler = new RecordingHandler("{}");
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).CreateOrdersPlatformCustomUserField(field, out var error));
                Assert.False(error.Status);
                Assert.Contains("order_custom_field_type_info object", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, handler.RequestCount);
            }
        }

        [Theory]
        [InlineData("http", "{\"status\":false,\"code\":406,\"messages\":{\"field\":[\"Duplicate name\"]}}")]
        [InlineData("transport", "{}")]
        [InlineData("json", "[]")]
        public void PlatformCreateReturnsSdkErrorsWithoutRetrying(string failure, string payload)
        {
            var field = CreateField();
            field[TypeInfo] = new JObject();
            var handler = new RecordingHandler(payload,
                failure == "http" ? (HttpStatusCode)406 : HttpStatusCode.OK, transportFailure: failure == "transport");
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).CreateOrdersPlatformCustomUserField(field, out var error));
                Assert.False(error.Status);
                if (failure == "http")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Duplicate name", Assert.Single(error.Messages["field"]));
                }
                else
                {
                    Assert.NotEmpty(error.Messages["Error"]);
                }

                AssertPlatformPost(handler);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PlatformCreateKeepsEmptyAndNullResponses(string payload)
        {
            var field = CreateField();
            field[TypeInfo] = new JObject();
            var handler = new RecordingHandler(payload);
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).CreateOrdersPlatformCustomUserField(field, out var error));
                Assert.Null(error);
                AssertPlatformPost(handler);
            }
        }

        private static void AssertPlatformPost(RecordingHandler handler, string apiKey = "fixture")
        {
            Assert.Equal(1, handler.RequestCount);
            Assert.Equal(HttpMethod.Post, handler.Method);
            Assert.Equal(PlatformCreatePath, handler.Uri.AbsolutePath);
            Assert.Equal(string.Empty, handler.Uri.Fragment);
            Assert.Equal("application/json", handler.MediaType);
            Assert.Equal("utf-8", handler.Charset);
            var query = HttpUtility.ParseQueryString(handler.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 0 : 1, query.Count);
            if (!string.IsNullOrEmpty(apiKey))
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
        }

        private static JObject CreateField() => new JObject
        {
            ["order_custom_field_name"] = "delivery_window",
            ["order_custom_field_label"] = "Delivery window – café",
            ["order_custom_field_type"] = "select"
        };

        private static void AssertCustomFieldListRequest(RecordingHandler handler, string apiKey)
        {
            Assert.Equal(1, handler.RequestCount);
            Assert.Equal(HttpMethod.Get, handler.Method);
            Assert.Equal(CustomFieldsPath, handler.Uri.AbsolutePath);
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

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };
        }

        private static Route4MeManagerV5 CreateManager(HttpClient client, string apiKey = "fixture")
        {
            return new Route4MeManagerV5(apiKey, _ => new HttpClientHolder(client, "offline.invalid"));
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string json;
            private readonly HttpStatusCode status;
            private readonly bool transportFailure;

            internal RecordingHandler(string json, HttpStatusCode status = HttpStatusCode.OK, bool transportFailure = false)
            {
                this.json = json;
                this.status = status;
                this.transportFailure = transportFailure;
            }

            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal bool HasBody { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }
            internal string Charset { get; private set; }
            internal int RequestCount { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (HasBody)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (transportFailure)
                    throw new HttpRequestException("Offline order field failure.");

                return new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json)))
                };
            }
        }
    }
}
