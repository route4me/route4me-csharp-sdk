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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteDestinationMetadataTests
    {
        private const string ColumnsPath = "/modules/api/v5.0/route-destinations/columns";
        private const string FieldsPath = "/modules/api/v5.0/route-destinations/list/fields";

        [Fact]
        public void ColumnsUseTheEscapedKeyAndReturnCategoriesAndBothOrders()
        {
            const string key = "dispatch + café&day";
            const string json = "{\"categories\":[{\"category\":\"Destination\",\"columns\":[{\"id\":\"stop\",\"title\":\"Stop\"}]}]," +
                                "\"order\":[\"stop\",\"address\"],\"default_order\":[\"address\",\"stop\"]}";
            using (var handler = new FixtureHandler(json))
            using (var client = NewClient(handler))
            {
                var result = NewManager(client, handler).GetDestinationColumns(key, out var error);
                Assert.Null(error);
                CheckRequest(handler, HttpMethod.Get, ColumnsPath);
                var query = HttpUtility.ParseQueryString(handler.Uri.Query);
                Assert.Equal(key, query["columns_configurator_key"]);
                Assert.Equal(2, query.Count);
                Assert.Null(handler.Body);
                Assert.Equal(new[] { "stop", "address" }, result.Order);
                Assert.Equal(new[] { "address", "stop" }, result.DefaultOrder);
                var category = Assert.Single(result.Categories);
                Assert.Equal("Destination", category.Category);
                var column = Assert.Single(category.Columns);
                Assert.Equal("stop", column.Id);
                Assert.Equal("Stop", column.Title);
            }
        }

        [Fact]
        public void FieldsUseTheirOwnGetEndpointAndReturnTypedMetadata()
        {
            const string json = "{\"fields\":[{\"label\":\"Stop number\",\"value\":\"stop_id\",\"kind\":\"static\",\"type\":\"integer\"}]}";
            using (var handler = new FixtureHandler(json))
            using (var client = NewClient(handler))
            {
                var result = NewManager(client, handler).GetDestinationFields(out var error);
                Assert.Null(error);
                CheckRequest(handler, HttpMethod.Get, FieldsPath);
                Assert.Equal(1, HttpUtility.ParseQueryString(handler.Uri.Query).Count);
                Assert.Null(handler.Body);
                var field = Assert.Single(result.Fields);
                Assert.Equal("Stop number", field.Label);
                Assert.Equal("stop_id", field.Value);
                Assert.Equal("static", field.Kind);
                Assert.Equal("integer", field.Type);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EditSendsTheConfigurationKeyAndOriginalOrderOnlyInJson(bool empty)
        {
            const string key = "dispatch + café&day";
            var order = empty ? new string[0] : new[] { "address", "stop" };
            var json = new JObject { ["order"] = new JArray(order) }.ToString();
            using (var handler = new FixtureHandler(json))
            using (var client = NewClient(handler))
            {
                var request = new EditDestinationColumnsRequest { ColumnsConfiguratorKey = key, Order = order };
                var result = NewManager(client, handler).EditDestinationColumns(request, out var error);
                Assert.Null(error);
                CheckRequest(handler, HttpMethod.Put, ColumnsPath);
                Assert.Equal(1, HttpUtility.ParseQueryString(handler.Uri.Query).Count);
                Assert.Equal("application/json", handler.ContentType);
                var body = JObject.Parse(handler.Body);
                Assert.Equal(2, body.Count);
                Assert.Equal(key, (string)body["columns_configurator_key"]);
                Assert.Equal(order, body["order"].ToObject<string[]>());
                Assert.Equal(order, result.Order);
                Assert.Same(order, request.Order);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void InvalidInputsReturnAnErrorWithoutCallingTheEndpoint(int input)
        {
            using (var handler = new FixtureHandler("{}"))
            using (var client = NewClient(handler))
            {
                var manager = NewManager(client, handler);
                ResultResponse error;
                object value = input == 2
                    ? (object)manager.EditDestinationColumns(null, out error)
                    : manager.GetDestinationColumns(input == 0 ? null : " ", out error);
                Assert.Null(value);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                Assert.Null(handler.Uri);
            }
        }

        [Theory]
        [InlineData("columns")]
        [InlineData("fields")]
        [InlineData("edit")]
        public void FailedRequestsUseTheExistingErrorResult(string operation)
        {
            using (var handler = new FixtureHandler("{}", fail: true))
            using (var client = NewClient(handler))
            {
                var manager = NewManager(client, handler);
                ResultResponse error;
                object result;
                switch (operation)
                {
                    case "columns": result = manager.GetDestinationColumns("dispatch", out error); break;
                    case "fields": result = manager.GetDestinationFields(out error); break;
                    default: result = manager.EditDestinationColumns(new EditDestinationColumnsRequest(), out error); break;
                }
                Assert.Null(result);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                Assert.NotNull(handler.Uri);
            }
        }

        private static HttpClient NewClient(FixtureHandler handler) =>
            new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };

        private static Route4MeManagerV5 NewManager(HttpClient client, FixtureHandler handler) =>
            new Route4MeManagerV5("fixture-key", authority =>
            {
                handler.Authority = authority;
                return new HttpClientHolder(client, "offline.invalid");
            });

        private static void CheckRequest(FixtureHandler handler, HttpMethod method, string path)
        {
            Assert.Equal("https://wh.route4me.com", handler.Authority);
            Assert.Equal(method, handler.Method);
            Assert.Equal(path, handler.Uri.AbsolutePath);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(handler.Uri.Query)["api_key"]);
        }

        private sealed class FixtureHandler : HttpMessageHandler
        {
            private readonly string response;
            private readonly bool fail;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;

            internal FixtureHandler(string response, bool fail = false)
            {
                this.response = response;
                this.fail = fail;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Method = request.Method;
                Uri = request.RequestUri;
                if (fail) throw new HttpRequestException("fixture transport failure");
                if (request.Content != null)
                {
                    ContentType = request.Content.Headers.ContentType.MediaType;
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(response)))
                };
            }
        }
    }
}
