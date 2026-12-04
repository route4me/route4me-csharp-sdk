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
    public class NoteCustomTypesTests
    {
        private const string NotesPath = "/modules/api/v5.0/notes/custom-types";
        private const string ExistingPath = "/modules/api/v5.0/custom-note-type";
        private const string ResponseJson = "{\"status\":true,\"code\":200,\"data\":[{" +
            "\"note_custom_type_id\":9007199254740993,\"note_custom_type\":\"Café 日本語\"," +
            "\"root_owner_member_id\":9007199254740994,\"note_custom_type_values\":[\"Intact\",\"\",null]," +
            "\"note_custom_field_type\":4,\"future\":{\"at\":\"2100-01-01T12:34:56+02:00\"," +
            "\"amount\":0.1234567890123456789012345678,\"enabled\":false}},null]," +
            "\"extra\":{\"values\":[null,0,false,{},[]]}}";

        [Theory]
        [InlineData(false, "en-US")]
        [InlineData(false, "fr-FR")]
        [InlineData(true, "en-US")]
        [InlineData(true, "fr-FR")]
        public void BothOperationsPreserveTheCompleteCollection(bool create, string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new NoteTransport(ResponseJson))
                {
                    var result = Invoke(transport, create, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(ResponseJson), result));
                    Assert.True((bool)result["status"]);
                    Assert.Equal(200, (int)result["code"]);
                    var rows = Assert.IsType<JArray>(result["data"]);
                    Assert.Equal(2, rows.Count);
                    Assert.Equal(JTokenType.Null, rows[1].Type);
                    Assert.Equal(9007199254740993L, (long)rows[0]["note_custom_type_id"]);
                    Assert.Equal(9007199254740994L, (long)rows[0]["root_owner_member_id"]);
                    Assert.Equal(4, (int)rows[0]["note_custom_field_type"]);
                    Assert.Equal(JTokenType.String, rows[0]["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)rows[0]["future"]["amount"]);
                    Assert.False((bool)rows[0]["future"]["enabled"]);
                    AssertRequest(transport, create, NotesPath);
                    if (create)
                    {
                        Assert.True(JToken.DeepEquals(Request(), Parse(transport.Body)));
                        Assert.False(transport.RequestStream.CanRead);
                        Assert.True(transport.RequestToken.CanBeCanceled);
                    }
                    else Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void CreationPreservesTheCallerObjectAndLiteralValues(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var request = (JObject)Parse("{\"note_custom_type\":\"Café \\\"condition\\\" /?&=+# 日本語\"," +
                    "\"note_custom_type_values\":[\"Intact\",\"2100-01-01T12:34:56+02:00\",\"\",null,\"Intact\"]," +
                    "\"note_custom_field_type\":1,\"future\":{\"amount\":0.1234567890123456789012345678," +
                    "\"enabled\":false,\"count\":0,\"missing\":null}}");
                var owner = new JObject { ["request"] = request };
                var parent = request.Parent;
                var values = request["note_custom_type_values"];
                var before = request.ToString(Formatting.None);
                using (var transport = new NoteTransport("{}"))
                {
                    Assert.NotNull(transport.Manager.CreateNoteCustomType(request, out var error));
                    Assert.Null(error);
                    Assert.Equal(before, transport.Body);
                    Assert.Equal(before, request.ToString(Formatting.None));
                    Assert.Same(request, owner["request"]);
                    Assert.Same(parent, request.Parent);
                    Assert.Same(values, request["note_custom_type_values"]);
                    AssertRequest(transport, true, NotesPath);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Fact]
        public void NullCreationRequestFailsBeforeTransport()
        {
            using (var transport = new NoteTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateNoteCustomType(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("noteCustomType", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"note_custom_type\":null,\"note_custom_type_values\":null,\"note_custom_field_type\":null}")]
        [InlineData("{\"note_custom_type\":\"\",\"note_custom_type_values\":[],\"note_custom_field_type\":0}")]
        [InlineData("{\"note_custom_type\":\"Condition\",\"note_custom_type_values\":[\"Intact\"],\"note_custom_field_type\":4}")]
        public void CreationKeepsOmissionAndExplicitValuesForServerValidation(string json)
        {
            using (var transport = new NoteTransport("{}"))
            {
                Assert.NotNull(transport.Manager.CreateNoteCustomType((JObject)Parse(json), out var error));
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(json), Parse(transport.Body)));
                Assert.Null(Parse(transport.Body)["type"]);
                Assert.Null(Parse(transport.Body)["values"]);
                AssertRequest(transport, true, NotesPath);
            }
        }

        [Theory]
        [InlineData(false, "{}")]
        [InlineData(true, "{}")]
        [InlineData(false, "{\"status\":false,\"code\":0,\"data\":null}")]
        [InlineData(true, "{\"status\":false,\"code\":0,\"data\":null}")]
        [InlineData(false, "{\"data\":[]}")]
        [InlineData(true, "{\"data\":[]}")]
        [InlineData(false, "null")]
        [InlineData(true, "null")]
        [InlineData(false, "")]
        [InlineData(true, "")]
        [InlineData(false, " \t\r\n")]
        [InlineData(true, " \t\r\n")]
        public void EmptyNullAndFalseResponsesAreNotReinterpreted(bool create, string json)
        {
            using (var transport = new NoteTransport(json))
            {
                var result = Invoke(transport, create, out var error);
                Assert.Null(error);
                if (json == "null" || string.IsNullOrWhiteSpace(json)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertRequest(transport, create, NotesPath);
            }
        }

        [Theory]
        [InlineData("403")]
        [InlineData("404")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void ListingKeepsExistingGetAndParsingErrors(string failure)
        {
            using (var transport = new NoteTransport(FailurePayload(failure), failure))
            {
                Assert.Null(transport.Manager.GetNoteCustomTypes(out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrWhiteSpace(message));
                if (failure == "403" || failure == "404" || failure == "500") Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, false, NotesPath);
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
        public void CreationKeepsExistingPostAndParsingErrors(string failure)
        {
            var payload = FailurePayload(failure);
            using (var transport = new NoteTransport(payload, failure))
            {
                Assert.Null(transport.Manager.CreateNoteCustomType(Request(), out var error));
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["note_custom_type"]));
                }
                else if (failure == "raw-validation" || failure == "server")
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrWhiteSpace(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                AssertRequest(transport, true, NotesPath);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Fact]
        public void ExistingCustomTypeListingKeepsItsBareArrayAndEndpoint()
        {
            const string json = "[{\"note_custom_type_id\":7,\"note_custom_type\":\"Condition\"," +
                "\"root_owner_member_id\":12,\"note_custom_type_values\":[\"Intact\"]}]";
            using (var transport = new NoteTransport(json))
            {
                var row = Assert.Single(transport.Manager.GetAllCustomNoteTypes(out var error));
                Assert.Null(error);
                Assert.Equal(7L, row.NoteCustomTypeId);
                Assert.Equal(12L, row.RootOwnerMemberId);
                Assert.Equal("Condition", row.NoteCustomType);
                Assert.Equal(new[] { "Intact" }, row.NoteCustomTypeValues);
                AssertRequest(transport, false, ExistingPath);
            }
        }

        [Theory]
        [InlineData("{\"result\":\"OK\",\"affected\":1}")]
        [InlineData("{\"type\":\"Condition\",\"values\":[\"Intact\"]}")]
        public void ExistingCustomTypeCreationKeepsItsBodyEndpointAndResponse(string json)
        {
            using (var transport = new NoteTransport(json))
            {
                var result = transport.Manager.CreateCustomNoteType("Condition", new[] { "Intact" }, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertRequest(transport, true, ExistingPath);
                Assert.True(JToken.DeepEquals(Parse("{\"type\":\"Condition\",\"values\":[\"Intact\"]}"),
                    Parse(transport.Body)));
                Assert.Null(result["data"]);
            }
        }

        private static JObject Request() => new JObject
        {
            ["note_custom_type"] = "Condition",
            ["note_custom_type_values"] = new JArray("Intact", "Needs review"),
            ["note_custom_field_type"] = 1
        };

        private static JObject Invoke(NoteTransport transport, bool create,
            out Route4MeSDK.DataTypes.V5.ResultResponse error) =>
            create ? transport.Manager.CreateNoteCustomType(Request(), out error) :
                transport.Manager.GetNoteCustomTypes(out error);

        private static string FailurePayload(string failure) =>
            failure == "validation" || failure == "raw-validation"
                ? "{\"status\":false,\"code\":406,\"messages\":{\"note_custom_type\":[\"Fixture rejected\"]}}"
                : failure == "server" ? "Fixture server failed"
                : failure == "malformed" ? "{\"data\":]}" : failure == "array" ? "[]"
                : failure == "scalar" ? "true" : "{}";

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(NoteTransport transport, bool create, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(create ? HttpMethod.Post : HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Single(query.AllKeys);
            Assert.Equal("fixture-key", query["api_key"]);
            if (create)
            {
                Assert.Equal("application/json", transport.MediaType);
                Assert.Equal("utf-8", transport.Charset);
            }
            else Assert.Null(transport.Body);
        }

        private sealed class NoteTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            internal readonly HttpClient Client;
            internal readonly Route4MeManagerV5 Manager;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string MediaType;
            internal string Charset;
            internal string Accept;
            internal Stream RequestStream;
            internal TrackingStream ResponseStream;
            internal CancellationToken RequestToken;

            internal NoteTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", new FakeHandler(this));
                Manager = new Route4MeManagerV5("fixture-key", authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(Client, "offline-note-custom-types.invalid");
                });
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                RequestToken = token;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                var status = failure == "403" ? HttpStatusCode.Forbidden :
                    failure == "404" ? HttpStatusCode.NotFound :
                    failure == "500" || failure == "server" ? HttpStatusCode.InternalServerError :
                    failure == "validation" || failure == "raw-validation" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK;
                response = new HttpResponseMessage(status);
                if (failure == "raw-validation" || failure == "server")
                    response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                else
                {
                    ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
                }
                return response;
            }

            public void Dispose() { response?.Dispose(); Client.Dispose(); }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly NoteTransport owner;
                internal FakeHandler(NoteTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed;
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
