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
    public class RouteNoteCreateTests
    {
        private const string CreatedNote =
            "{\"note_id\":9007199254740993,\"route_id\":\"route-test\",\"route_destination_id\":42," +
            "\"contents\":\"Delivered at gate\",\"upload_id\":null,\"custom_types\":[{\"name\":\"Example\"}]," +
            "\"extra\":{\"visible\":false,\"at\":\"2026-12-04T10:15:30+02:00\",\"precision\":1.234567890123456789}}";

        [Theory]
        [InlineData(200)]
        [InlineData(201)]
        public void PostsTheCompleteNoteAndReturnsTheCompleteResponse(int code)
        {
            var note = new JObject
            {
                ["route_id"] = "route-test",
                ["address_id"] = 42L,
                ["strNoteContents"] = "Delivered at gate – café",
                ["upload_type"] = "text",
                ["custom_note_type"] = new JArray(new JObject
                {
                    ["name"] = "Example",
                    ["visible"] = false,
                    ["extra"] = JValue.CreateNull()
                })
            };
            var expected = note.DeepClone();
            using (var transport = new CreateTransport(code, CreatedNote))
            {
                var result = transport.Manager.CreateNote(note, out var error);

                Assert.Null(error);
                Assert.NotNull(result);
                Assert.Equal(9007199254740993L, (long)result["note_id"]);
                Assert.Equal(42L, (long)result["route_destination_id"]);
                Assert.Equal("Delivered at gate", (string)result["contents"]);
                Assert.Equal(JTokenType.Null, result["upload_id"].Type);
                Assert.Equal("Example", (string)result["custom_types"][0]["name"]);
                Assert.False((bool)result["extra"]["visible"]);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal("2026-12-04T10:15:30+02:00", (string)result["extra"]["at"]);
                Assert.Equal(1.234567890123456789m, (decimal)result["extra"]["precision"]);
                AssertRequest(transport, expected);
                Assert.True(JToken.DeepEquals(expected, note));
            }
        }

        [Fact]
        public void SendsAProvidedObjectWithoutAddingDefaultFields()
        {
            using (var transport = new CreateTransport(200, "{}"))
            {
                var note = new JObject();
                var result = transport.Manager.CreateNote(note, out var error);

                Assert.Null(error);
                Assert.Empty(result);
                AssertRequest(transport, note);
            }
        }

        [Fact]
        public void RejectsNullWithoutMakingARequest()
        {
            using (var transport = new CreateTransport(200, "{}"))
            {
                Assert.Null(transport.Manager.CreateNote(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(200, " \t\r\n")]
        [InlineData(200, "null")]
        [InlineData(204, "")]
        public void PreservesAnEmptyOrNullSuccessResponse(int code, string payload)
        {
            using (var transport = new CreateTransport(code, payload))
            {
                var note = new JObject { ["strNoteContents"] = "fixture note" };

                Assert.Null(transport.Manager.CreateNote(note, out var error));
                Assert.Null(error);
                AssertRequest(transport, note);
            }
        }

        [Theory]
        [InlineData(400, "{}")]
        [InlineData(422, "{}")]
        [InlineData(500, "{}")]
        [InlineData(200, "{\"malformed\": ]}")]
        [InlineData(200, "[]")]
        [InlineData(200, "42")]
        [InlineData(0, "{}")]
        public void ReportsHttpTransportAndJsonFailures(int code, string payload)
        {
            using (var transport = new CreateTransport(code, payload))
            {
                var note = new JObject { ["strNoteContents"] = "fixture note" };

                Assert.Null(transport.Manager.CreateNote(note, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertRequest(transport, note);
            }
        }

        private static void AssertRequest(CreateTransport transport, JToken expected)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("wh.route4me.com", transport.Uri.Host);
            Assert.Equal("/modules/api/v5.0/notes", transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.True(JToken.DeepEquals(expected, JObject.Parse(transport.RequestBody)));
        }

        private sealed class CreateTransport : HttpMessageHandler
        {
            private readonly int code;
            private readonly string payload;
            private readonly HttpClient client;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string ContentType { get; private set; }
            internal string Charset { get; private set; }
            internal string RequestBody { get; private set; }

            internal CreateTransport(int code, string payload)
            {
                this.code = code;
                this.payload = payload;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline-route-note-create.invalid"));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Charset = request.Content?.Headers.ContentType?.CharSet;
                RequestBody = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (code == 0) throw new HttpRequestException("Fixture transport failure.");

                return new HttpResponseMessage((HttpStatusCode)code)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
