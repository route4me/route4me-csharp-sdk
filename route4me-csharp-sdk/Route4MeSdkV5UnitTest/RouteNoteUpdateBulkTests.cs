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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteNoteUpdateBulkTests
    {
        private const string NotesPath = "/modules/api/v5.0/notes";
        private const string NoteId = "fixture-note-id";
        private const string NoteResponse = @"{
            'note_id':9007199254740993,'note_uuid':'fixture-uuid','route_id':'fixture-route',
            'route_destination_id':42,'destination_uuid':'fixture-destination','contents':'Updated café',
            'upload_id':null,'device_type':'web','lat':0,'lng':-73.12345678901234567890123456,
            'ts_added':'2030-01-01T10:15:30+02:00','custom_types':[{'id':0,'value':null}],
            'future':{'enabled':false,'values':[null,0,[],{}]}
        }";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void UpdatePreservesThePublishedPayloadAndCompleteNote(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var note = (JObject)Parse(@"{
                    'strNoteContents':'Updated café 日本語','strUpdateType':'dropoff','device_type':'web',
                    'custom_note_type':[7,0,7],'file':null,
                    'future':{'zero':0,'enabled':false,'missing':null,'at':'2030-01-01T10:15:30+02:00',
                        'precision':0.1234567890123456789012345678}
                }");
                var owner = new JObject { ["note"] = note };
                var parent = note.Parent;
                var types = note["custom_note_type"];
                var before = note.ToString(Formatting.None);
                using (var transport = new NoteTransport(NoteResponse))
                {
                    var result = transport.Manager.UpdateNote(NoteId, note, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(NoteResponse), result));
                    Assert.Equal(9007199254740993L, (long)result["note_id"]);
                    Assert.Equal(JTokenType.String, result["ts_added"].Type);
                    Assert.Equal(-73.12345678901234567890123456m, (decimal)result["lng"]);
                    Assert.Equal(JTokenType.Null, result["upload_id"].Type);
                    Assert.False((bool)result["future"]["enabled"]);
                    AssertPost(transport, false);
                    Assert.Equal(before, transport.Body);
                    Assert.Same(parent, note.Parent);
                    Assert.Same(note, owner["note"]);
                    Assert.Same(types, note["custom_note_type"]);
                    Assert.Equal(before, note.ToString(Formatting.None));
                    Assert.False(transport.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"strNoteContents\":\"Only content\"}")]
        [InlineData("{\"strNoteContents\":null,\"device_type\":null,\"custom_note_type\":null}")]
        [InlineData("{\"strNoteContents\":\"\",\"device_type\":\"\",\"custom_note_type\":[],\"extra\":false}")]
        public void UpdatePreservesOmissionNullAndEmptyFields(string json)
        {
            var note = (JObject)Parse(json);
            using (var transport = new NoteTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateNote(NoteId, note, out var error));
                Assert.Null(error);
                AssertPost(transport, false);
                Assert.True(JToken.DeepEquals(note, Parse(transport.Body)));
            }
        }

        [Theory]
        [InlineData("42")]
        [InlineData("0123456789abcdef0123456789ABCDEF")]
        [InlineData("note /?#+ café 日本語")]
        [InlineData("%2F%3F%23")]
        [InlineData("A\\B:C;D")]
        public void UpdateEscapesTheIdAsOnePathSegment(string noteId)
        {
            using (var transport = new NoteTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateNote(noteId, new JObject(), out var error));
                Assert.Null(error);
                AssertPost(transport, false, noteId);
                Assert.Equal("{}", transport.Body);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void UpdateRejectsMissingAndDotIdsBeforeTransport(string noteId)
        {
            using (var transport = new NoteTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateNote(noteId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Contains("note ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RejectsNullPayloadBeforeTransport(bool bulk)
        {
            using (var transport = new NoteTransport("{}"))
            {
                Assert.Null(Invoke(transport.Manager, bulk, null, out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void BulkPreservesDestinationSelectorsRouteNotesAndOrder(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var request = (JObject)Parse(@"{
                    'notes':[
                        {'route_id':'route-a','address_id':9007199254740993,'strNoteContents':'Delivered café',
                            'strUpdateType':'dropoff','device_type':'web','dev_lat':0,
                            'dev_lng':-73.12345678901234567890123456,'remote_speed':0,
                            'remote_altitude':null,'custom_note_type':[1,0,1],'utc_time':0,'file':null},
                        {'route_id':'route-a','destination_uuid':'destination-b','strNoteContents':'Collected',
                            'strUpdateType':'pickup','upload_id':null},
                        {'route_id':'route-b','strNoteContents':'Route-level note','device_type':'api'}
                    ],
                    'device_type':'web','future':{'at':'2030-01-01T10:15:30+02:00','enabled':false}
                }");
                var owner = new JObject { ["request"] = request };
                var parent = request.Parent;
                var notes = request["notes"];
                var first = notes[0];
                var before = request.ToString(Formatting.None);
                const string response = "{\"status\":true,\"async\":false,\"future\":{\"count\":3,\"missing\":null}}";
                using (var transport = new NoteTransport(response))
                {
                    var result = transport.Manager.BulkCreateNotes(request, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(response), result));
                    Assert.True((bool)result["status"]);
                    Assert.False((bool)result["async"]);
                    AssertPost(transport, true);
                    Assert.Equal(before, transport.Body);
                    var sent = Parse(transport.Body);
                    Assert.Equal(3, ((JArray)sent["notes"]).Count);
                    Assert.Equal(9007199254740993L, (long)sent["notes"][0]["address_id"]);
                    Assert.Equal("destination-b", (string)sent["notes"][1]["destination_uuid"]);
                    Assert.Null(sent["notes"][2]["address_id"]);
                    Assert.Null(sent["notes"][2]["destination_uuid"]);
                    Assert.Equal(0m, (decimal)sent["notes"][0]["dev_lat"]);
                    Assert.Same(parent, request.Parent);
                    Assert.Same(request, owner["request"]);
                    Assert.Same(notes, request["notes"]);
                    Assert.Same(first, request["notes"][0]);
                    Assert.Equal(before, request.ToString(Formatting.None));
                    Assert.False(transport.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void BulkKeepsStatusAndAsyncIndependent(bool status, bool asynchronous)
        {
            var response = new JObject { ["status"] = status, ["async"] = asynchronous };
            using (var transport = new NoteTransport(response.ToString(Formatting.None)))
            {
                var result = transport.Manager.BulkCreateNotes(ValidBulk(), out var error);
                Assert.Null(error);
                Assert.Equal(status, (bool)result["status"]);
                Assert.Equal(asynchronous, (bool)result["async"]);
                AssertPost(transport, true);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"notes\":null}")]
        [InlineData("{\"notes\":{}}")]
        [InlineData("{\"notes\":[]}")]
        [InlineData("{\"notes\":[null]}")]
        [InlineData("{\"notes\":[42]}")]
        public void BulkRejectsMissingOrInvalidNoteCollectionsBeforeTransport(string json)
        {
            using (var transport = new NoteTransport("{}"))
            {
                Assert.Null(transport.Manager.BulkCreateNotes((JObject)Parse(json), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData("{\"strNoteContents\":\"Text\"}")]
        [InlineData("{\"route_id\":\"route\"}")]
        [InlineData("{\"route_id\":null,\"strNoteContents\":\"Text\"}")]
        [InlineData("{\"route_id\":\"route\",\"strNoteContents\":null}")]
        [InlineData("{\"route_id\":\" \\t\",\"strNoteContents\":\"Text\"}")]
        [InlineData("{\"route_id\":\"route\",\"strNoteContents\":\" \\r\\n\"}")]
        [InlineData("{\"route_id\":42,\"strNoteContents\":\"Text\"}")]
        [InlineData("{\"route_id\":\"route\",\"strNoteContents\":false}")]
        public void BulkRejectsMissingRequiredStringsBeforeTransport(string json)
        {
            var request = new JObject { ["notes"] = new JArray(Parse(json)) };
            using (var transport = new NoteTransport("{}"))
            {
                Assert.Null(transport.Manager.BulkCreateNotes(request, out var error));
                Assert.False(error.Status);
                Assert.Contains("route_id and strNoteContents", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData(false, "{}")]
        [InlineData(true, "{}")]
        [InlineData(false, "")]
        [InlineData(true, "")]
        [InlineData(false, "null")]
        [InlineData(true, "null")]
        [InlineData(false, " \t\r\n")]
        [InlineData(true, " \t\r\n")]
        public void PreservesEmptyAndNullResponseMeanings(bool bulk, string payload)
        {
            using (var transport = new NoteTransport(payload))
            {
                var result = Invoke(transport.Manager, bulk, ValidPayload(bulk), out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertPost(transport, bulk);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false, "{\"status\":]}")]
        [InlineData(true, "{\"status\":]}")]
        [InlineData(false, "[]")]
        [InlineData(true, "[]")]
        [InlineData(false, "true")]
        [InlineData(true, "true")]
        public void InvalidResponseJsonUsesTheExistingErrorShape(bool bulk, string payload)
        {
            using (var transport = new NoteTransport(payload))
            {
                Assert.Null(Invoke(transport.Manager, bulk, ValidPayload(bulk), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertPost(transport, bulk);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false, 404, true)]
        [InlineData(true, 404, true)]
        [InlineData(false, 406, true)]
        [InlineData(true, 406, true)]
        [InlineData(false, 500, false)]
        [InlineData(true, 500, false)]
        public void HttpFailuresKeepStructuredAndRawErrors(bool bulk, int status, bool streamContent)
        {
            var payload = status == 404 ? "{\"status\":false,\"code\":404}" :
                "{\"status\":false,\"code\":" + status.ToString(CultureInfo.InvariantCulture) +
                ",\"messages\":{\"note\":[\"Fixture rejected\"]}}";
            using (var transport = new NoteTransport(payload, status, streamContent))
            {
                Assert.Null(Invoke(transport.Manager, bulk, ValidPayload(bulk), out var error));
                Assert.False(error.Status);
                if (!streamContent) Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else if (status == 404) Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                else
                {
                    Assert.Equal(status, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["note"]));
                }
                AssertPost(transport, bulk);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false, "transport")]
        [InlineData(true, "transport")]
        [InlineData(false, "canceled")]
        [InlineData(true, "canceled")]
        public void TransportFailuresDisposeRequestContent(bool bulk, string failure)
        {
            using (var transport = new NoteTransport("{}", failure: failure))
            {
                Assert.Null(Invoke(transport.Manager, bulk, ValidPayload(bulk), out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrWhiteSpace(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertPost(transport, bulk);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingNoteReadAndDeleteKeepTheirRequests(bool delete)
        {
            var payload = delete ? "{\"status\":false,\"note_id\":42}" : NoteResponse;
            using (var transport = new NoteTransport(payload))
            {
                ResultResponse error;
                var result = delete
                    ? transport.Manager.DeleteNote("42", out error)
                    : transport.Manager.GetNote(42, out error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.Equal(delete ? HttpMethod.Delete : HttpMethod.Get, transport.Method);
                Assert.Equal(NotesPath + "/42", transport.Uri.AbsolutePath);
                Assert.Equal(delete ? string.Empty : null, transport.Body);
                Assert.Null(transport.MediaType);
                AssertCommonRequest(transport);
            }
        }

        private static JObject ValidBulk() => (JObject)Parse(
            "{\"notes\":[{\"route_id\":\"fixture-route\",\"strNoteContents\":\"Fixture note\"}]}");

        private static JObject ValidPayload(bool bulk) => bulk
            ? ValidBulk() : new JObject { ["strNoteContents"] = "Fixture update" };

        private static JObject Invoke(Route4MeManagerV5 manager, bool bulk, JObject request,
            out ResultResponse error) => bulk
            ? manager.BulkCreateNotes(request, out error)
            : manager.UpdateNote(NoteId, request, out error);

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertPost(NoteTransport transport, bool bulk, string noteId = NoteId)
        {
            AssertCommonRequest(transport);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(NotesPath + (bulk ? "/bulk-create" : "/" + Uri.EscapeDataString(noteId)),
                transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertCommonRequest(NoteTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class NoteTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool streamContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Body;
            internal string MediaType;
            internal string Charset;
            internal string Accept;
            internal bool CanBeCanceled;
            internal Stream RequestStream;

            internal NoteTransport(string payload, int status = 200, bool streamContent = true, string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.streamContent = streamContent;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-route-note-update-bulk.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                CanBeCanceled = token.CanBeCanceled;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = streamContent
                        ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                        : new StringContent(payload, Encoding.UTF8, "application/json")
                };
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly NoteTransport owner;
                internal FakeHandler(NoteTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
