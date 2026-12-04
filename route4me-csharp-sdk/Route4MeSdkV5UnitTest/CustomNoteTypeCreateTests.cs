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
    public class CustomNoteTypeCreateTests
    {
        [Theory]
        [InlineData("{\"result\":\"OK\",\"affected\":1}")]
        [InlineData("{\"type\":\"note type\",\"values\":[\"note custom value\",\"note custom value 1\"]}")]
        public void RetainsBothPublishedResponseShapesWithoutInventingFields(string payload)
        {
            using (var transport = new NoteTransport(payload))
            {
                var result = transport.Manager.CreateCustomNoteType("To Do",
                    new[] { "Pass a package", "Pickup package", "Do a service" }, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Null(result["status"]);
                AssertRequest(transport);
                var body = (JObject)ParseJson(transport.Body);
                Assert.Equal(2, body.Count);
                Assert.Equal("To Do", (string)body["type"]);
                Assert.Equal(new[] { "Pass a package", "Pickup package", "Do a service" },
                    body["values"].ToObject<string[]>());
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesTextValuesAndCallerArray(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string name = "Café \"condition\" & /?+ 日本語";
                var values = new[] { "Intact", "Needs \"review\"", "2026-12-03T00:00:00Z", "", null, "Intact" };
                var before = (string[])values.Clone();
                using (var transport = new NoteTransport("{}"))
                {
                    Assert.NotNull(transport.Manager.CreateCustomNoteType(name, values, out var error));
                    Assert.Null(error);
                    AssertRequest(transport);
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.Equal(name, (string)body["type"]);
                    Assert.Equal(before, body["values"].ToObject<string[]>());
                    Assert.Equal(before, values);
                    Assert.Equal(JTokenType.String, body["values"][2].Type);
                    Assert.Equal(JTokenType.Null, body["values"][4].Type);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("", "[]")]
        [InlineData(" ", "[\"\"]")]
        [InlineData("Condition", "[null]")]
        public void SendsNullAndEmptyInputsUnchangedForServerValidation(string name, string valuesJson)
        {
            var values = valuesJson == null ? null : JsonConvert.DeserializeObject<string[]>(valuesJson);
            using (var transport = new NoteTransport("{}"))
            {
                Assert.NotNull(transport.Manager.CreateCustomNoteType(name, values, out var error));
                Assert.Null(error);
                AssertRequest(transport);
                var body = (JObject)ParseJson(transport.Body);
                Assert.Equal(2, body.Count);
                Assert.Equal(name, (string)body["type"]);
                if (name == null) Assert.Equal(JTokenType.Null, body["type"].Type);
                Assert.True(JToken.DeepEquals(ParseJson(valuesJson ?? "null"), body["values"]));
            }
        }

        [Fact]
        public void PreservesUnknownResponseFieldsAndLiteralValues()
        {
            const string payload = "{\"result\":null,\"affected\":0,\"type\":\"2026-12-03T00:00:00Z\"," +
                "\"values\":[],\"future\":{\"enabled\":false,\"extra\":null,\"id\":9007199254740993," +
                "\"ratio\":0.1234567890123456789012345678,\"at\":\"2026-12-03T00:00:00Z\"}}";
            using (var transport = new NoteTransport(payload))
            {
                var result = transport.Manager.CreateCustomNoteType("Condition", new[] { "Intact" }, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal(JTokenType.Null, result["result"].Type);
                Assert.Equal(0, (int)result["affected"]);
                Assert.Equal(JTokenType.String, result["type"].Type);
                Assert.Equal(9007199254740993L, (long)result["future"]["id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["ratio"]);
                Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \r\n\t")]
        public void EmptyAndNullResponsesDoNotInventSuccess(string payload)
        {
            using (var transport = new NoteTransport(payload))
            {
                var result = transport.Manager.CreateCustomNoteType("Condition", new[] { "Intact" }, out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result.Properties());
                else Assert.Null(result);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("validation")]
        [InlineData("raw-validation")]
        [InlineData("server")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void FailuresKeepExistingErrorConventions(string failure)
        {
            const string validation = "{\"status\":false,\"code\":406,\"exit_code\":1," +
                "\"messages\":{\"note_custom_type\":[\"Fixture rejected\"]}}";
            var payload = failure == "validation" || failure == "raw-validation" ? validation :
                failure == "server" ? "Fixture server failed" :
                failure == "malformed" ? "{" : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{}";
            using (var transport = new NoteTransport(payload, failure))
            {
                Assert.Null(transport.Manager.CreateCustomNoteType("Condition", new[] { "Intact" }, out var error));
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal(1, error.ExitCode);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["note_custom_type"]));
                }
                else if (failure == "raw-validation" || failure == "server")
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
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
        public void ExistingV5ListKeepsItsTypedGetContract()
        {
            const string payload = "[{\"note_custom_type_id\":7,\"note_custom_type\":\"Condition\"," +
                "\"root_owner_member_id\":12,\"note_custom_type_values\":[\"Intact\"]}]";
            using (var transport = new NoteTransport(payload))
            {
                var row = Assert.Single(transport.Manager.GetAllCustomNoteTypes(out var error));
                Assert.Null(error);
                Assert.Equal(7L, row.NoteCustomTypeId);
                Assert.Equal(12L, row.RootOwnerMemberId);
                Assert.Equal("Condition", row.NoteCustomType);
                Assert.Equal(new[] { "Intact" }, row.NoteCustomTypeValues);
                AssertRequest(transport, HttpMethod.Get);
                Assert.Null(transport.Body);
            }
        }

        [Theory]
        [InlineData("OK", 1, 1)]
        [InlineData("OK", 0, 0)]
        [InlineData("FAILED", 1, -1)]
        public void ExistingV4CreateKeepsItsEndpointAndReturnValue(string result, int affected, int expected)
        {
            var payload = new JObject { ["result"] = result, ["affected"] = affected }.ToString(Formatting.None);
            using (var transport = new NoteTransport(payload))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                Assert.Equal(expected, Assert.IsType<int>(manager.AddCustomNoteType("Legacy", new[] { "Yes" }, out var error)));
                Assert.Equal(string.Empty, error);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal("/api.v4/note_custom_types.php", transport.Uri.AbsolutePath);
                Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
                var body = (JObject)ParseJson(transport.Body);
                Assert.Equal("Legacy", (string)body["type"]);
                Assert.Equal(new[] { "Yes" }, body["values"].ToObject<string[]>());
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(NoteTransport transport, HttpMethod expectedMethod = null)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(expectedMethod ?? HttpMethod.Post, transport.Method);
            Assert.Equal("/modules/api/v5.0/custom-note-type", transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            if (expectedMethod == null)
            {
                Assert.Equal("application/json", transport.ContentType);
                Assert.Equal("utf-8", transport.Charset);
            }
        }

        private sealed class NoteTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal int RequestCount;
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal NoteTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-custom-note-create.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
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
                response = new HttpResponseMessage(failure == "validation" || failure == "raw-validation"
                    ? HttpStatusCode.NotAcceptable : failure == "server" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK)
                {
                    Content = failure == "raw-validation" || failure == "server"
                        ? (HttpContent)new StringContent(payload, Encoding.UTF8, "application/json")
                        : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
