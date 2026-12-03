using System;
using System.IO;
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
    public class OrderCustomUserFieldsV5Tests
    {
        private const string Path = "/modules/api/v5.0/order-custom-user-fields";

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

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };
        }

        private static Route4MeManagerV5 CreateManager(HttpClient client)
        {
            return new Route4MeManagerV5("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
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

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (transportFailure)
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Offline order field failure."));

                return Task.FromResult(new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json)))
                });
            }
        }
    }
}
