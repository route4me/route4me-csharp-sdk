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
    public class RouteNoteDeleteTests
    {
        [Theory]
        [InlineData(true, "9007199254740993")]
        [InlineData(false, "42")]
        [InlineData(true, "\"opaque\"")]
        public void KeepsTheReturnedStatusAndNoteId(bool status, string serializedId)
        {
            var payload = "{\"status\":" + (status ? "true" : "false") + ",\"note_id\":" + serializedId +
                ",\"extra\":{\"value\":false,\"at\":\"2026-12-04T10:15:30+02:00\"}}";
            using (var transport = new DeleteTransport(payload))
            {
                var result = transport.Manager.DeleteNote("42", out var error);

                Assert.Null(error);
                Assert.Equal(status, (bool)result["status"]);
                Assert.True(JToken.DeepEquals(JToken.Parse(serializedId), result["note_id"]));
                Assert.False((bool)result["extra"]["value"]);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal("2026-12-04T10:15:30+02:00", (string)result["extra"]["at"]);
                AssertRequest(transport, HttpMethod.Delete, "42");
            }
        }

        [Theory]
        [InlineData("00042", "00042")]
        [InlineData("065FAE19E76B4D2BAE436B86C5241FD0", "065FAE19E76B4D2BAE436B86C5241FD0")]
        [InlineData("opaque/id ?#&%+", "opaque%2Fid%20%3F%23%26%25%2B")]
        [InlineData("note-駅", "note-%E9%A7%85")]
        public void EncodesNoteIdsAsOnePathSegment(string noteId, string expected)
        {
            using (var transport = new DeleteTransport("{}"))
            {
                Assert.NotNull(transport.Manager.DeleteNote(noteId, out var error));
                Assert.Null(error);
                AssertRequest(transport, HttpMethod.Delete, expected);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t ")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsEmptyOrDotSegmentIdsWithoutMakingARequest(string noteId)
        {
            using (var transport = new DeleteTransport("{}"))
            {
                Assert.Null(transport.Manager.DeleteNote(noteId, out var error));
                Assert.Contains("note ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("{}")]
        public void KeepsEmptyNullAndObjectResponseSemantics(string payload)
        {
            using (var transport = new DeleteTransport(payload))
            {
                var result = transport.Manager.DeleteNote("42", out var error);

                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertRequest(transport, HttpMethod.Delete, "42");
            }
        }

        [Theory]
        [InlineData(404, "{}")]
        [InlineData(406, "{}")]
        [InlineData(500, "{}")]
        [InlineData(200, "{\"bad\": ]}")]
        [InlineData(200, "[]")]
        [InlineData(0, "{}")]
        public void ReportsHttpTransportAndJsonFailures(int code, string payload)
        {
            using (var transport = new DeleteTransport(payload, code))
            {
                Assert.Null(transport.Manager.DeleteNote("42", out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertRequest(transport, HttpMethod.Delete, "42");
            }
        }

        [Fact]
        public void ExistingNoteReadStillUsesItsNumericGetAndFullResponse()
        {
            using (var transport = new DeleteTransport("{\"note_id\":42,\"contents\":\"Fixture note\",\"extra\":null}"))
            {
                var note = transport.Manager.GetNote(42L, out var error);

                Assert.Null(error);
                Assert.Equal(42L, (long)note["note_id"]);
                Assert.Equal("Fixture note", (string)note["contents"]);
                Assert.Equal(JTokenType.Null, note["extra"].Type);
                AssertRequest(transport, HttpMethod.Get, "42");
                Assert.False(transport.HadContent);
            }
        }

        private static void AssertRequest(DeleteTransport transport, HttpMethod method, string pathSegment)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("wh.route4me.com", transport.Uri.Host);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("/modules/api/v5.0/notes/" + pathSegment, transport.Uri.AbsolutePath);
            Assert.Equal(method, transport.Method);
            Assert.Empty(transport.Bytes);
            Assert.Null(transport.ContentType);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class DeleteTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int code;
            private readonly HttpClient client;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal bool HadContent { get; private set; }
            internal byte[] Bytes { get; private set; }
            internal string ContentType { get; private set; }

            internal DeleteTransport(string payload, int code = 200)
            {
                this.payload = payload;
                this.code = code;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline-route-note-delete.invalid"));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                HadContent = request.Content != null;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Bytes = request.Content == null ? Array.Empty<byte>() :
                    await request.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                if (code == 0) throw new HttpRequestException("Fixture transport failure.");

                return new HttpResponseMessage((HttpStatusCode)code)
                {
                    Content = code == 200
                        ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                        : new StringContent(payload, Encoding.UTF8, "application/json")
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
