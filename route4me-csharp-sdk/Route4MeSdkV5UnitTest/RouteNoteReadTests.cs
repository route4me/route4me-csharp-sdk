using System;
using System.Globalization;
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
    public class RouteNoteReadTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void ReturnsTheCompleteRouteNoteWithoutChangingValueTypes(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "{\"note_id\":9007199254740993,\"contents\":\"Fixture note\"," +
                    "\"upload_url\":null,\"custom_types\":[{\"id\":1,\"value\":false}]," +
                    "\"future\":{\"amount\":0.1234567890123456789012345678," +
                    "\"at\":\"2026-12-04T10:15:30+02:00\"}}";
                using (var transport = new NoteTransport(payload))
                {
                    var note = transport.Manager.GetNote(9007199254740993L, out var error);

                    Assert.Null(error);
                    Assert.Equal(9007199254740993L, (long)note["note_id"]);
                    Assert.Equal("Fixture note", (string)note["contents"]);
                    Assert.Equal(JTokenType.Null, note["upload_url"].Type);
                    Assert.False((bool)note["custom_types"][0]["value"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)note["future"]["amount"]);
                    Assert.Equal(JTokenType.String, note["future"]["at"].Type);
                    Assert.Equal("2026-12-04T10:15:30+02:00", (string)note["future"]["at"]);
                    AssertNoteRequest(transport, "9007199254740993");
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(0L, "0")]
        [InlineData(42L, "42")]
        [InlineData(long.MinValue, "-9223372036854775808")]
        [InlineData(long.MaxValue, "9223372036854775807")]
        public void SendsTheFullNumericIdForServerValidation(long noteId, string segment)
        {
            using (var transport = new NoteTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetNote(noteId, out var error));
                Assert.Null(error);
                AssertNoteRequest(transport, segment);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("{}")]
        public void KeepsTheDifferenceBetweenEmptyNullAndObjectResponses(string payload)
        {
            using (var transport = new NoteTransport(payload))
            {
                var note = transport.Manager.GetNote(42L, out var error);

                Assert.Null(error);
                if (payload == "{}") Assert.Empty(note);
                else Assert.Null(note);
                AssertNoteRequest(transport, "42");
            }
        }

        [Theory]
        [InlineData(404, "{}")]
        [InlineData(406, "{}")]
        [InlineData(500, "{}")]
        [InlineData(200, "{\"bad\": ]}")]
        [InlineData(200, "[]")]
        [InlineData(0, "{}")]
        public void ReportsHttpTransportAndJsonFailures(int statusCode, string payload)
        {
            using (var transport = new NoteTransport(payload, statusCode))
            {
                Assert.Null(transport.Manager.GetNote(42L, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertNoteRequest(transport, "42");
            }
        }

        [Fact]
        public void ExistingCustomNoteTypeListRetainsItsSeparateEndpoint()
        {
            using (var transport = new NoteTransport("[]"))
            {
                Assert.Empty(transport.Manager.GetAllCustomNoteTypes(out var error));
                Assert.Null(error);
                Assert.Equal(1, transport.Count);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/custom-note-type", transport.Uri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static void AssertNoteRequest(NoteTransport transport, string segment)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("wh.route4me.com", transport.Uri.Host);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("/modules/api/v5.0/notes/" + segment, transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class NoteTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int statusCode;
            private readonly HttpClient client;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal bool HasBody { get; private set; }

            internal NoteTransport(string payload, int statusCode = 200)
            {
                this.payload = payload;
                this.statusCode = statusCode;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline-route-note-read.invalid"));
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                if (statusCode == 0) throw new HttpRequestException("Fixture connection failure.");

                var response = new HttpResponseMessage((HttpStatusCode)statusCode)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
