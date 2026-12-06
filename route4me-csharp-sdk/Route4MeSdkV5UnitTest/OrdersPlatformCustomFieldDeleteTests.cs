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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public sealed class OrdersPlatformCustomFieldDeleteTests
    {
        private const string ApiKey = "fixture-key";
        private const string FieldUuid = "551AE380BD1373ED81C7080C4FAC820F";
        private const string PlatformPath = "/modules/api/v5.0/orders-platform/order-custom-user-fields";
        private const string ModernPath = "/modules/api/v5.0/orders/custom-fields";

        [Theory]
        [InlineData("data")]
        [InlineData("Data")]
        public void UpdatesTheUuidFieldAndPreservesTheFullReply(string memberName)
        {
            const string fieldUuid = "a/b?x&%#";
            const string escaped = "a%2Fb%3Fx%26%25%23";
            const string apiKey = "fixture-key+literal%20&key#";
            var changes = new JObject
            {
                ["order_custom_field_label"] = "Fenêtre de livraison",
                ["order_custom_field_type"] = JValue.CreateNull(),
                ["order_custom_field_type_info"] = new JObject { ["short_label"] = "Fenêtre" }
            };
            var original = changes.ToString(Formatting.None);
            var payload = "{\"" + memberName + "\":{\"order_custom_field_uuid\":\"" + fieldUuid +
                "\",\"order_custom_field_type\":null,\"extra\":{\"updated_at\":\"2030-01-02T03:04:05Z\"," +
                "\"amount\":0.1234567890123456789012345678,\"id\":9007199254740993}},\"included\":[false,null]}";
            using (var transport = new FieldTransport(payload, apiKey: apiKey))
            {
                var result = transport.Manager.UpdateOrdersPlatformCustomUserField(fieldUuid, changes, out var error);

                Assert.Null(error);
                var field = Assert.IsType<JObject>(result[memberName]);
                Assert.Equal(fieldUuid, (string)field["order_custom_field_uuid"]);
                Assert.Equal(JTokenType.Null, field["order_custom_field_type"].Type);
                Assert.Equal(JTokenType.String, field["extra"]["updated_at"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", (string)field["extra"]["updated_at"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)field["extra"]["amount"]);
                Assert.Equal(9007199254740993L, (long)field["extra"]["id"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[false,null]"), result["included"]));
                AssertUpdate(transport, original, escaped, apiKey);
                Assert.Equal(original, changes.ToString(Formatting.None));
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(200, "", null)]
        [InlineData(200, "null", "")]
        [InlineData(204, null, ApiKey)]
        public void AllowsOmittedFieldsAndEmptyUpdateReplies(int status, string payload, string apiKey)
        {
            using (var transport = new FieldTransport(payload, status, apiKey))
            {
                Assert.Null(transport.Manager.UpdateOrdersPlatformCustomUserField(FieldUuid, new JObject(), out var error));
                Assert.Null(error);
                AssertUpdate(transport, "{}", apiKey: apiKey);
            }
        }

        [Theory]
        [InlineData(null, "{}")]
        [InlineData("", "{}")]
        [InlineData(" \t", "{}")]
        [InlineData(".", "{}")]
        [InlineData("..", "{}")]
        [InlineData(FieldUuid, null)]
        public void RejectsMissingUpdateInputBeforeRequest(string fieldUuid, string payload)
        {
            using (var transport = new FieldTransport("{}"))
            {
                var changes = payload == null ? null : JObject.Parse(payload);
                Assert.Null(transport.Manager.UpdateOrdersPlatformCustomUserField(fieldUuid, changes, out var error));

                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(406, "{\"messages\":{\"label\":[\"Invalid label\"]}}", "label", "Invalid label")]
        [InlineData(500, "Fixture service failure.", "Response", "Fixture service failure.")]
        [InlineData(200, "{\"data\":]", "Error", null)]
        [InlineData(0, null, "Error", "Fixture transport failure.")]
        public void ReportsUpdateFailuresAfterOneRequest(int status, string payload, string key, string message)
        {
            using (var transport = new FieldTransport(payload, status))
            {
                Assert.Null(transport.Manager.UpdateOrdersPlatformCustomUserField(FieldUuid, new JObject(), out var error));

                Assert.False(error.Status);
                if (status >= 400) Assert.Equal(status, error.Code);
                var actualMessage = Assert.Single(error.Messages[key]);
                Assert.False(string.IsNullOrEmpty(actualMessage));
                if (message != null) Assert.Contains(message, actualMessage);
                AssertUpdate(transport, "{}");
            }
        }

        [Fact]
        public void NumericUpdateKeepsItsSeparatePath()
        {
            using (var transport = new FieldTransport("{\"data\":{\"order_custom_field_id\":42}}"))
            {
                var changes = new JObject { ["order_custom_field_label"] = "Fixture" };
                var result = transport.Manager.UpdateOrderCustomField(42, changes, out var error);

                Assert.Null(error);
                Assert.Equal(42, (int)result["data"]["order_custom_field_id"]);
                Assert.Equal(HttpMethod.Put, transport.Method);
                Assert.Equal(ModernPath + "/42", transport.Uri.AbsolutePath);
                Assert.Equal("application/json", transport.MediaType);
                Assert.Equal(changes.ToString(Formatting.None), transport.RequestBody);
                Assert.Equal(1, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("data")]
        [InlineData("Data")]
        public void UsesBodylessDeleteAndKeepsTheCompleteFieldReply(string memberName)
        {
            var fixture = "{\"" + memberName + "\":{\"order_custom_field_uuid\":\"" + FieldUuid +
                "\",\"extra\":{\"updated_at\":\"2030-01-02T03:04:05Z\",\"id\":9007199254740993," +
                "\"amount\":0.1234567890123456789012345678}},\"metadata\":[false,null]}";
            using (var transport = new FieldTransport(fixture))
            {
                var result = transport.Manager.DeleteOrdersPlatformCustomUserField(FieldUuid, out var error);

                Assert.Null(error);
                var field = result[memberName];
                Assert.Equal(FieldUuid, (string)field["order_custom_field_uuid"]);
                Assert.Equal(JTokenType.String, field["extra"]["updated_at"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", (string)field["extra"]["updated_at"]);
                Assert.Equal(9007199254740993L, (long)field["extra"]["id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)field["extra"]["amount"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[false,null]"), result["metadata"]));
                AssertDelete(transport);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("a/b?x&%#", "a%2Fb%3Fx%26%25%23", "fixture /?&=+# café 日本語")]
        [InlineData("%2E%2E", "%252E%252E", "%26%3D%23%2F+")]
        [InlineData(" Café ", "%20Caf%C3%A9%20", "")]
        [InlineData("uuid-with-dashes", "uuid-with-dashes", null)]
        public void EncodesTheUuidAsOneSegmentAndTheKeyAsOneQueryValue(string fieldUuid, string escaped, string apiKey)
        {
            using (var transport = new FieldTransport("{\"data\":{}}", apiKey: apiKey))
            {
                var result = transport.Manager.DeleteOrdersPlatformCustomUserField(fieldUuid, out var error);

                Assert.NotNull(result["data"]);
                Assert.Null(error);
                AssertDelete(transport, escaped, apiKey);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingIdentifiersAndDotSegmentsBeforeSending(string fieldUuid)
        {
            using (var transport = new FieldTransport("{}"))
            {
                Assert.Null(transport.Manager.DeleteOrdersPlatformCustomUserField(fieldUuid, out var error));
                Assert.False(error.Status);
                Assert.Contains("An order custom field UUID is required.", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(200, " \r\n\t")]
        [InlineData(200, "null")]
        [InlineData(204, null)]
        public void EmptySuccessfulRepliesRemainEmpty(int code, string fixture)
        {
            using (var transport = new FieldTransport(fixture, status: code))
            {
                Assert.Null(transport.Manager.DeleteOrdersPlatformCustomUserField(FieldUuid, out var error));
                Assert.Null(error);
                AssertDelete(transport);
            }
        }

        [Theory]
        [InlineData(404, "{\"errors\":[\"Unknown field\"]}", "Response", "{\"errors\":[\"Unknown field\"]}")]
        [InlineData(500, "Failure", "Response", "Failure")]
        [InlineData(406, "{\"messages\":{\"uuid\":[\"Invalid UUID\"]}}", "uuid", "Invalid UUID")]
        public void ReportsHttpErrorsThroughResultResponse(int code, string fixture, string messageKey, string message)
        {
            using (var transport = new FieldTransport(fixture, status: code))
            {
                Assert.Null(transport.Manager.DeleteOrdersPlatformCustomUserField(FieldUuid, out var error));
                Assert.False(error.Status);
                Assert.Equal(code, error.Code);
                Assert.Equal(message, Assert.Single(error.Messages[messageKey]));
                AssertDelete(transport);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"data\":]")]
        public void ReportsNonObjectAndMalformedSuccessResponses(string fixture)
        {
            using (var transport = new FieldTransport(fixture))
            {
                Assert.Null(transport.Manager.DeleteOrdersPlatformCustomUserField(FieldUuid, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertDelete(transport);
            }
        }

        [Fact]
        public void ReportsTransportFailureAfterOneRequest()
        {
            using (var transport = new FieldTransport(null, status: 0))
            {
                Assert.Null(transport.Manager.DeleteOrdersPlatformCustomUserField(FieldUuid, out var error));
                Assert.False(error.Status);
                Assert.Contains("Fixture transport failure.", Assert.Single(error.Messages["Error"]));
                AssertDelete(transport);
            }
        }

        [Theory]
        [InlineData(true, PlatformPath)]
        [InlineData(false, ModernPath)]
        public void ExistingCreationMethodsKeepTheirOwnPathsAndPayloads(bool platform, string path)
        {
            using (var transport = new FieldTransport("{\"data\":{}}"))
            {
                var request = new JObject
                {
                    ["order_custom_field_name"] = "fixture",
                    ["order_custom_field_label"] = "Fixture",
                    ["order_custom_field_type"] = "text",
                    ["order_custom_field_type_info"] = new JObject()
                };
                ResultResponse error;
                var result = platform ? transport.Manager.CreateOrdersPlatformCustomUserField(request, out error) :
                    transport.Manager.CreateOrderCustomField(request, out error);

                Assert.Null(error);
                Assert.NotNull(result["data"]);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal(path, transport.Uri.AbsolutePath);
                Assert.Equal("application/json", transport.MediaType);
                Assert.True(JToken.DeepEquals(request, JObject.Parse(transport.RequestBody)));
                Assert.Equal(1, transport.RequestCount);
            }
        }

        private static void AssertDelete(FieldTransport transport, string escaped = FieldUuid, string apiKey = ApiKey)
        {
            AssertPlatformRequest(transport, HttpMethod.Delete, escaped, apiKey);
            Assert.Null(transport.RequestBody);
            Assert.Null(transport.MediaType);
        }

        private static void AssertUpdate(FieldTransport transport, string body, string escaped = FieldUuid, string apiKey = ApiKey)
        {
            AssertPlatformRequest(transport, HttpMethod.Put, escaped, apiKey);
            Assert.Equal(body, transport.RequestBody);
            Assert.Equal("application/json", transport.MediaType);
        }

        private static void AssertPlatformRequest(FieldTransport transport, HttpMethod method, string escaped, string apiKey)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(method, transport.Method);
            Assert.Equal(PlatformPath + "/" + escaped, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey))
                Assert.Empty(query.AllKeys);
            else
            {
                Assert.Single(query.AllKeys);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class FieldTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string payload;
            private readonly int status;
            private HttpResponseMessage response;

            internal FieldTransport(string payload, int status = 200, string apiKey = ApiKey)
            {
                this.payload = payload;
                this.status = status;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5(apiKey, authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-orders-platform-field-delete.invalid");
                });
            }

            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount { get; private set; }
            internal int RequestCount { get; private set; }
            internal string Authority { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string RequestBody { get; private set; }
            internal string MediaType { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    RequestBody = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                }

                if (status == 0) throw new HttpRequestException("Fixture transport failure.");
                response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
                }
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
