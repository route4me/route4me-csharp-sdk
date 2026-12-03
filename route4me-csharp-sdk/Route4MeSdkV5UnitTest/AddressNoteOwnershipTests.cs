using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressNoteOwnershipTests
    {
        [Theory]
        [InlineData(false, false, null)]
        [InlineData(false, false, "")]
        [InlineData(false, false, "note &=+ \"text\" \u00e9")]
        [InlineData(false, true, null)]
        [InlineData(false, true, "")]
        [InlineData(false, true, "note &=+ \"text\" \u00e9")]
        [InlineData(true, false, null)]
        [InlineData(true, false, "")]
        [InlineData(true, false, "note &=+ \"text\" \u00e9")]
        [InlineData(true, true, null)]
        [InlineData(true, true, "")]
        [InlineData(true, true, "note &=+ \"text\" \u00e9")]
        public async Task PreservesNoteFieldsAndDisposesOwnedContent(bool complex, bool withFile, string noteText)
        {
            using (var attachment = withFile ? new TemporaryAttachment() : null)
            using (var handler = new NoteHandler())
            using (var client = CreateClient(handler))
            {
                var parameters = CreateParameters(attachment?.Path, noteText);
                if (complex) parameters.CustomNoteTypes = new Dictionary<string, string> { { "custom_note_type[412]", noteText } };
                var manager = CreateManager(client);
                string error;
                var note = complex
                    ? manager.AddAddressNote(parameters, out error)
                    : manager.AddAddressNote(parameters, noteText, attachment?.Path, out error);

                Assert.Equal(77, note.NoteId);
                Assert.Equal(string.Empty, error);
                Assert.Equal(HttpMethod.Post, handler.Method);
                Assert.Equal("/actions/addRouteNotes.php", handler.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(handler.Uri.Query);
                Assert.Equal("fixture-route", query["route_id"]);
                Assert.Equal("42", query["address_id"]);
                Assert.Equal(complex || withFile ? "multipart/form-data" : "application/x-www-form-urlencoded", handler.ContentType);
                Assert.Equal(complex ? string.Empty : "unclassified", handler.Fields["strUpdateType"]);
                Assert.Equal(noteText ?? string.Empty, handler.Fields["strNoteContents"]);
                if (complex) Assert.Equal(noteText ?? string.Empty, handler.Fields["custom_note_type[412]"]);
                if (withFile)
                {
                    Assert.Equal(TemporaryAttachment.Bytes, handler.FileBytes);
                    Assert.Equal(System.IO.Path.GetFileName(attachment.Path), handler.FileName);
                    attachment.AssertReleased();
                }
                else Assert.Null(handler.FileBytes);
                await AssertDisposed(handler);
            }
        }

        [Theory]
        [InlineData(false, "http")]
        [InlineData(false, "transport")]
        [InlineData(false, "not-added")]
        [InlineData(true, "http")]
        [InlineData(true, "transport")]
        [InlineData(true, "not-added")]
        public async Task FailuresReleaseAttachmentsAndKeepTheErrorResult(bool complex, string outcome)
        {
            using (var attachment = new TemporaryAttachment())
            using (var handler = new NoteHandler { Outcome = outcome })
            using (var client = CreateClient(handler))
            {
                var parameters = CreateParameters(attachment.Path, "delivery note");
                parameters.ActivityType = "DRIVER_IMG";
                var manager = CreateManager(client);
                string error;
                var note = complex
                    ? manager.AddAddressNote(parameters, out error)
                    : manager.AddAddressNote(parameters, "delivery note", attachment.Path, out error);
                Assert.Null(note);
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.Equal("DRIVER_IMG", handler.Fields["strUpdateType"]);
                if (outcome == "not-added") Assert.Equal("Note not added", error);
                else Assert.Contains("fixture " + outcome + " failure", error);
                attachment.AssertReleased();
                await AssertDisposed(handler);
            }
        }

        [Fact]
        public void ConstructionFailureReleasesTheAlreadyOpenedAttachment()
        {
            using (var attachment = new TemporaryAttachment())
            using (var handler = new NoteHandler())
            using (var client = CreateClient(handler))
            {
                var parameters = CreateParameters(attachment.Path, "delivery note");
                parameters.ActivityType = "DRIVER_IMG";
                parameters.CustomNoteTypes = new Dictionary<string, string> { { "", "invalid field name" } };
                Assert.Throws<ArgumentException>(() => CreateManager(client).AddAddressNote(parameters, out _));
                Assert.Null(handler.Content);
                attachment.AssertReleased();
            }
        }

        [Fact]
        public async Task RuntimeDistinguishesStringContentFromNullFormValues()
        {
            Assert.Throws<ArgumentNullException>(() => new StringContent(null));
            using (var content = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("field", null) }))
                Assert.Equal("field=", await content.ReadAsStringAsync());
        }

        private static async Task AssertDisposed(NoteHandler handler)
        {
            await Assert.ThrowsAsync<ObjectDisposedException>(() => handler.Content.ReadAsByteArrayAsync());
            foreach (var part in handler.Parts)
                await Assert.ThrowsAsync<ObjectDisposedException>(() => part.ReadAsByteArrayAsync());
        }

        private static NoteParameters CreateParameters(string path, string noteText)
        {
            return new NoteParameters
            {
                RouteId = "fixture-route", AddressId = 42,
                StrFileName = path, StrNoteContents = noteText
            };
        }

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };
        }

        private static Route4MeManager CreateManager(HttpClient client)
        {
            return new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
        }

        private sealed class TemporaryAttachment : IDisposable
        {
            internal static readonly byte[] Bytes = Encoding.UTF8.GetBytes("offline attachment fixture");
            internal string Path { get; }

            internal TemporaryAttachment()
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "r4m-note-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllBytes(Path, Bytes);
            }

            internal void AssertReleased()
            {
                // The Windows CI runner rejects this exclusive open if the SDK
                // still owns a live upload stream for this file.
                using (var stream = new FileStream(Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Assert.Equal(Bytes.Length, stream.Length);
            }

            public void Dispose() { File.Delete(Path); }
        }

        private sealed class NoteHandler : HttpMessageHandler
        {
            internal string Outcome = "success";
            internal HttpMethod Method;
            internal Uri Uri;
            internal string ContentType;
            internal HttpContent Content;
            internal string FileName;
            internal byte[] FileBytes;
            internal readonly Dictionary<string, string> Fields = new Dictionary<string, string>();
            internal readonly List<HttpContent> Parts = new List<HttpContent>();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Method = request.Method;
                Uri = request.RequestUri;
                Content = request.Content;
                ContentType = request.Content.Headers.ContentType.MediaType;
                if (Content is MultipartFormDataContent multipart)
                {
                    foreach (var part in multipart)
                    {
                        Parts.Add(part);
                        var name = part.Headers.ContentDisposition.Name.Trim('"');
                        if (name == "strFilename")
                        {
                            FileName = part.Headers.ContentDisposition.FileName.Trim('"');
                            FileBytes = await part.ReadAsByteArrayAsync().ConfigureAwait(false);
                        }
                        else Fields[name] = await part.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
                else
                {
                    var form = HttpUtility.ParseQueryString(await Content.ReadAsStringAsync().ConfigureAwait(false));
                    foreach (var key in form.AllKeys) Fields[key] = form[key];
                }
                if (Outcome == "transport") throw new HttpRequestException("fixture transport failure");
                var body = Outcome == "http" ? "{\"errors\":[\"fixture http failure\"]}"
                    : Outcome == "not-added" ? "{\"status\":false}" : "{\"status\":true,\"note\":{\"note_id\":77}}";
                return new HttpResponseMessage(Outcome == "http" ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
                };
            }
        }
    }
}
