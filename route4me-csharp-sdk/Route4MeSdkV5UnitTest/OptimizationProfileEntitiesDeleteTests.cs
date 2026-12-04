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
    public class OptimizationProfileEntitiesDeleteTests
    {
        private const string FirstId = "00000000-0000-0000-0000-000000000001";
        private const string SecondId = "ABCDEFAB-1234-5678-90AB-ABCDEFABCDEF";
        private const string DeletePath = "/modules/api/v5.0/optimization-profiles/delete-entities";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PostsOrderedIdItemsAndPreservesCompleteEntityRows(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var ids = new[] { FirstId, SecondId, FirstId };
                var before = (string[])ids.Clone();
                const string payload = "{\"items\":[{\"guid\":\"eea\",\"id\":\"" + FirstId + "\"," +
                    "\"parts\":[{\"guid\":\"pah\",\"config\":{\"enabled\":false,\"count\":0,\"unset\":null}," +
                    "\"data\":{\"profile_name\":\"Café delivery\",\"driver_id\":9007199254740993," +
                    "\"weight\":0.1234567890123456789012345678,\"when\":\"2026-12-03T10:15:30+02:00\"," +
                    "\"values\":[null,false,0,[],{}]}},{\"guid\":\"empty\",\"config\":{},\"data\":{}}]," +
                    "\"future_field\":{\"retained\":true}},null]}";
                using (var transport = new EntityTransport(payload))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var result = manager.DeleteOptimizationProfileEntities(ids, out var error);
                    Assert.Null(error);
                    AssertRequest(transport);
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.Single(body.Properties());
                    var items = Assert.IsType<JArray>(body["items"]);
                    Assert.Equal(3, items.Count);
                    for (var index = 0; index < ids.Length; index++)
                    {
                        Assert.Single(Assert.IsType<JObject>(items[index]).Properties());
                        Assert.Equal(ids[index], (string)items[index]["id"]);
                    }
                    Assert.Equal(before, ids);
                    Assert.Equal(2, result.Items.Length);
                    Assert.Null(result.Items[1]);
                    var row = result.Items[0];
                    Assert.True(JToken.DeepEquals(ParseJson(payload)["items"][0], row));
                    Assert.Equal("eea", (string)row["guid"]);
                    Assert.Equal(FirstId, (string)row["id"]);
                    Assert.Equal(2, ((JArray)row["parts"]).Count);
                    Assert.False((bool)row["parts"][0]["config"]["enabled"]);
                    Assert.Equal(JTokenType.Null, row["parts"][0]["config"]["unset"].Type);
                    Assert.Equal(9007199254740993L, (long)row["parts"][0]["data"]["driver_id"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)row["parts"][0]["data"]["weight"]);
                    Assert.Equal(JTokenType.String, row["parts"][0]["data"]["when"].Type);
                    Assert.Equal("2026-12-03T10:15:30+02:00", (string)row["parts"][0]["data"]["when"]);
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
                Assert.Null(manager.DeleteOptimizationProfileEntities(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("optimizationProfileIds", Assert.Single(error.Messages["Error"]));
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
                Assert.Empty(manager.DeleteOptimizationProfileEntities(Array.Empty<string>(), out var error).Items);
                Assert.Null(error);
                AssertRequest(transport);
                Assert.Equal("{\"items\":[]}", transport.Body);
            }
        }

        [Fact]
        public void IdValuesAreUnchangedAndLeftForApiValidation()
        {
            var ids = new[] { "", null, " profile /?#+%&=日本語 " };
            using (var transport = new EntityTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.DeleteOptimizationProfileEntities(ids, out var error));
                Assert.Null(error);
                AssertRequest(transport);
                var items = (JArray)ParseJson(transport.Body)["items"];
                Assert.Equal(3, items.Count);
                Assert.Equal("", (string)items[0]["id"]);
                Assert.Equal(JTokenType.Null, items[1]["id"].Type);
                Assert.Equal(" profile /?#+%&=日本語 ", (string)items[2]["id"]);
                Assert.Equal(new[] { "", null, " profile /?#+%&=日本語 " }, ids);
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
                var result = manager.DeleteOptimizationProfileEntities(new[] { FirstId }, out var error);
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
                ? "{\"status\":false,\"code\":406,\"messages\":{\"items.0.id\":[\"Fixture rejected\"]}}"
                : failure == "http"
                    ? "{\"status\":false,\"code\":500,\"messages\":[\"Fixture server failed\"]}"
                    : failure == "array" ? "[]" : failure == "scalar" ? "42"
                        : failure == "scalar-item" ? "{\"items\":[42]}" : "{";
            using (var transport = new EntityTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.DeleteOptimizationProfileEntities(new[] { FirstId }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["items.0.id"]));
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

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ExistingSingleProfileDeletionKeepsItsVerbBodyAndTypedStatus(bool status)
        {
            using (var transport = new EntityTransport(status ? "{\"status\":true}" : "{\"status\":false}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.DeleteOptimizationProfile(FirstId, out var error);
                Assert.Null(error);
                Assert.Equal(status, result.status);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Delete, transport.Method);
                Assert.Equal("/modules/api/v5.0/optimization-profiles/" + FirstId, transport.Uri.AbsolutePath);
                Assert.Equal("?api_key=fixture-key", transport.Uri.Query);
                Assert.Equal(string.Empty, transport.Body);
                Assert.Null(transport.ContentType);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(EntityTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(DeletePath, transport.Uri.AbsolutePath);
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
                return new HttpClientHolder(client, "offline-profile-entities-delete.invalid");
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
