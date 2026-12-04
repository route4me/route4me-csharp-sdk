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
    public class OptimizationProfileEntitiesSaveTests
    {
        private const string ProfileId = "00000000-0000-0000-0000-000000000001";
        private const string SavePath = "/modules/api/v5.0/optimization-profiles/save-entities";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void SavesCompleteEntityPartsWithoutChangingCallerObjects(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var first = (JObject)ParseJson(@"{
                    'guid':'eea','id':'00000000-0000-0000-0000-000000000001',
                    'parts':[
                        {'guid':'pah','config':{'enabled':false,'count':0,'unset':null},
                         'data':{'profile_name':'Café delivery','driver_id':9007199254740993,
                             'weight':0.1234567890123456789012345678,
                             'when':'2026-12-03T10:15:30+02:00','values':[null,false,0,[],{}]}},
                        {'guid':'another-part','config':{},'data':{}}
                    ],
                    'future_field':{'retained':true}
                }");
                var second = (JObject)ParseJson("{\"guid\":\"second\",\"parts\":[]}");
                var owner = new JArray(first, second);
                var firstParent = first.Parent;
                var secondParent = second.Parent;
                var entities = new[] { first, second, first };
                var expectedItems = new JArray(first.DeepClone(), second.DeepClone(), first.DeepClone());
                var response = new JObject { ["items"] = expectedItems.DeepClone() };
                response["items"][0]["server_extra"] = "2026-12-04T10:15:30Z";
                using (var transport = new EntityTransport(response.ToString(Formatting.None)))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var result = manager.SaveOptimizationProfileEntities(entities, out var error);
                    Assert.Null(error);
                    AssertRequest(transport);
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.Single(body.Properties());
                    Assert.True(JToken.DeepEquals(expectedItems, body["items"]));
                    Assert.Same(first, entities[0]);
                    Assert.Same(second, entities[1]);
                    Assert.Same(first, entities[2]);
                    Assert.Same(firstParent, first.Parent);
                    Assert.Same(secondParent, second.Parent);
                    Assert.Same(first, owner[0]);
                    Assert.Same(second, owner[1]);
                    Assert.True(JToken.DeepEquals(expectedItems[0], first));
                    Assert.True(JToken.DeepEquals(expectedItems[1], second));
                    Assert.Equal(3, result.Items.Length);
                    Assert.True(JToken.DeepEquals(response["items"][0], result.Items[0]));
                    Assert.Equal(9007199254740993L, (long)result.Items[0]["parts"][0]["data"]["driver_id"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result.Items[0]["parts"][0]["data"]["weight"]);
                    Assert.Equal(JTokenType.String, result.Items[0]["parts"][0]["data"]["when"].Type);
                    Assert.Equal("2026-12-03T10:15:30+02:00", (string)result.Items[0]["parts"][0]["data"]["when"]);
                    Assert.Equal(JTokenType.String, result.Items[0]["server_extra"].Type);
                    Assert.False((bool)result.Items[0]["parts"][0]["config"]["enabled"]);
                    Assert.Equal(JTokenType.Null, result.Items[0]["parts"][0]["config"]["unset"].Type);
                    Assert.True(JToken.DeepEquals(expectedItems[1], result.Items[1]));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void NullInputReturnsAnErrorBeforeTransport()
        {
            using (var transport = new EntityTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.SaveOptimizationProfileEntities(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("entities", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void EmptyInputRemainsAnExplicitEmptyItemsArray()
        {
            using (var transport = new EntityTransport("{\"items\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Empty(manager.SaveOptimizationProfileEntities(Array.Empty<JObject>(), out var error).Items);
                Assert.Null(error);
                AssertRequest(transport);
                Assert.Equal("{\"items\":[]}", transport.Body);
            }
        }

        [Fact]
        public void MissingFieldsNullRowsAndExplicitNullValuesRemainForApiValidation()
        {
            var first = new JObject();
            var third = new JObject { ["guid"] = "", ["id"] = JValue.CreateNull(), ["parts"] = JValue.CreateNull() };
            var entities = new[] { first, null, third };
            using (var transport = new EntityTransport("{\"items\":[null]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.SaveOptimizationProfileEntities(entities, out var error);
                Assert.Null(error);
                Assert.Null(Assert.Single(result.Items));
                AssertRequest(transport);
                var body = (JObject)ParseJson(transport.Body);
                var items = Assert.IsType<JArray>(body["items"]);
                Assert.Equal(3, items.Count);
                Assert.Empty(Assert.IsType<JObject>(items[0]));
                Assert.Equal(JTokenType.Null, items[1].Type);
                Assert.Equal("", (string)items[2]["guid"]);
                Assert.Equal(JTokenType.Null, items[2]["id"].Type);
                Assert.Equal(JTokenType.Null, items[2]["parts"].Type);
                Assert.Same(first, entities[0]);
                Assert.Null(entities[1]);
                Assert.Same(third, entities[2]);
                Assert.Null(first.Parent);
                Assert.Null(third.Parent);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"items\":[]}")]
        [InlineData("{\"items\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        public void PreservesEmptyMissingAndNullResponseValues(string payload)
        {
            using (var transport = new EntityTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.SaveOptimizationProfileEntities(ValidEntities(), out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else if (payload.Contains("[]")) Assert.Empty(result.Items);
                else
                {
                    Assert.NotNull(result);
                    Assert.Null(result.Items);
                }
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("validation")]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        [InlineData("scalar-item")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "validation"
                ? "{\"status\":false,\"code\":406,\"messages\":{\"items.0.parts\":[\"Fixture rejected\"]}}"
                : failure == "http"
                    ? "{\"status\":false,\"code\":500,\"messages\":[\"Fixture server failed\"]}"
                    : failure == "array" ? "[]" : failure == "scalar" ? "42"
                        : failure == "scalar-item" ? "{\"items\":[42]}" : "{";
            using (var transport = new EntityTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.SaveOptimizationProfileEntities(ValidEntities(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["items.0.parts"]));
                }
                else if (failure == "http")
                    Assert.Contains("Fixture server failed", Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExistingEntityDeletionKeepsItsIdOnlyPayloadAndEndpoint()
        {
            using (var transport = new EntityTransport("{\"items\":[{\"id\":\"" + ProfileId + "\"}]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.DeleteOptimizationProfileEntities(new[] { ProfileId }, out var error);
                Assert.Null(error);
                Assert.Equal(ProfileId, (string)Assert.Single(result.Items)["id"]);
                AssertRequest(transport, "/modules/api/v5.0/optimization-profiles/delete-entities");
                Assert.Equal("{\"items\":[{\"id\":\"" + ProfileId + "\"}]}", transport.Body);
            }
        }

        private static JObject[] ValidEntities() =>
            new[] { new JObject { ["id"] = ProfileId, ["guid"] = "eea", ["parts"] = new JArray() } };

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(EntityTransport transport, string path = SavePath)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.NotNull(transport.Body);
        }

        private sealed class EntityTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal EntityTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-profile-entities-save.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "validation" ? HttpStatusCode.NotAcceptable :
                    failure == "http" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                response = new HttpResponseMessage(status)
                {
                    Content = failure == "http" ? (HttpContent)new StringContent(payload) :
                        new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
