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
    public class DestinationNotesListTests
    {
        private const string DestinationId = "fixture-destination";
        private const string ListPath = "/modules/api/v5.0/notes/destination/";
        private const string Payload = "{\"data\":[{\"note_id\":9007199254740993,\"route_destination_id\":9007199254740995," +
            "\"contents\":\"Fixture café 日本語\"," +
            "\"upload_url\":null,\"custom_types\":[{\"value\":false}],\"future\":{\"amount\":0.1234567890123456789012345678," +
            "\"at\":\"2030-01-01T10:15:30+02:00\"}},null],\"total\":9007199254740994,\"current_page\":1," +
            "\"last_page\":2147483647,\"per_page\":2,\"extra\":{\"next\":null,\"enabled\":false}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void RetainsCompleteNotesAndPaginationInEveryCulture(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new NotesTransport(Payload))
                {
                    var result = transport.Manager.GetNotesByDestination(DestinationId, 1, 2, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(Payload), result));
                    Assert.Equal(2, Assert.IsType<JArray>(result["data"]).Count);
                    Assert.Equal(9007199254740993L, (long)result["data"][0]["note_id"]);
                    Assert.Equal(9007199254740995L, (long)result["data"][0]["route_destination_id"]);
                    Assert.Equal(9007199254740994L, (long)result["total"]);
                    Assert.Equal(1, (int)result["current_page"]);
                    Assert.Equal(int.MaxValue, (int)result["last_page"]);
                    Assert.Equal(2, (int)result["per_page"]);
                    Assert.Equal(JTokenType.Null, result["data"][1].Type);
                    Assert.Equal(JTokenType.Null, result["data"][0]["upload_url"].Type);
                    Assert.False((bool)result["data"][0]["custom_types"][0]["value"]);
                    Assert.Equal(0.1234567890123456789012345678m,
                        (decimal)result["data"][0]["future"]["amount"]);
                    Assert.Equal(JTokenType.String, result["data"][0]["future"]["at"].Type);
                    Assert.Null(result["note_id"]);
                    AssertRequest(transport, DestinationId, 1, 2);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData(1, null)]
        [InlineData(null, 1)]
        [InlineData(1, int.MaxValue)]
        [InlineData(int.MaxValue, 1)]
        public void SendsOnlySuppliedPaginationWithoutAdditionalRequests(int? page, int? perPage)
        {
            using (var transport = new NotesTransport("{\"data\":[],\"last_page\":2147483647}"))
            {
                Assert.NotNull(transport.Manager.GetNotesByDestination(DestinationId, page, perPage, out var error));
                Assert.Null(error);
                AssertRequest(transport, DestinationId, page, perPage);
            }
        }

        [Theory]
        [InlineData("9223372036854775807")]
        [InlineData("0123456789ABCDEF0123456789abcdef")]
        [InlineData("opaque-destination-id")]
        [InlineData("destination /?#+ café 日本語")]
        [InlineData("%2F%3F%23")]
        [InlineData("A\\B:C;D")]
        public void EncodesTheOpaqueDestinationIdAsOneSegment(string destinationId)
        {
            using (var transport = new NotesTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetNotesByDestination(destinationId, null, null, out var error));
                Assert.Null(error);
                AssertRequest(transport, destinationId, null, null);
                Assert.Equal(ListPath + Uri.EscapeDataString(destinationId), transport.Uri.AbsolutePath);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotIdsBeforeTransport(string destinationId)
        {
            using (var transport = new NotesTransport("{}"))
            {
                Assert.Null(transport.Manager.GetNotesByDestination(destinationId, null, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("destination ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(0, null)]
        [InlineData(-1, null)]
        [InlineData(null, 0)]
        [InlineData(null, -1)]
        public void RejectsPaginationBelowOneBeforeTransport(int? page, int? perPage)
        {
            using (var transport = new NotesTransport("{}"))
            {
                Assert.Null(transport.Manager.GetNotesByDestination(DestinationId, page, perPage, out var error));
                Assert.False(error.Status);
                Assert.Contains("at least one", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null,\"total\":0}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesEmptyAndNullResponseMeanings(string payload)
        {
            using (var transport = new NotesTransport(payload))
            {
                var result = transport.Manager.GetNotesByDestination(DestinationId, null, null, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertRequest(transport, DestinationId, null, null);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void UsesExistingGetAndJsonErrorConventions(string failure)
        {
            var payload = failure == "malformed" ? "{\"data\":]}" :
                failure == "array" ? "[]" : failure == "scalar" ? "true" : "{}";
            using (var transport = new NotesTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetNotesByDestination(DestinationId, 1, 2, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrWhiteSpace(message));
                if (failure == "404" || failure == "406" || failure == "500") Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, DestinationId, 1, 2);
            }
        }

        [Fact]
        public void ExistingSingleNoteReadKeepsItsNumericPathAndBareResponse()
        {
            const string payload = "{\"note_id\":42,\"contents\":\"Single fixture\",\"upload_url\":null}";
            using (var transport = new NotesTransport(payload))
            {
                var result = transport.Manager.GetNote(42L, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.Equal("/modules/api/v5.0/notes/42", transport.Uri.AbsolutePath);
                Assert.Null(result["data"]);
                AssertCommonRequest(transport, 1);
            }
        }

        [Fact]
        public void ExistingRouteNoteListKeepsItsDistinctPathAndPagination()
        {
            const string routeId = "fixture-route /?#+ café";
            using (var transport = new NotesTransport(Payload))
            {
                var result = transport.Manager.GetNotesByRoute(routeId, 2, 10, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(Payload), result));
                Assert.Equal("/modules/api/v5.0/notes/route/" + Uri.EscapeDataString(routeId),
                    transport.Uri.AbsolutePath);
                AssertCommonRequest(transport, 3);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("2", query["page"]);
                Assert.Equal("10", query["per_page"]);
                Assert.Null(query["route_id"]);
                Assert.Null(query["route_destination_id"]);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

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

        private static void AssertRequest(NotesTransport transport, string destinationId, int? page, int? perPage)
        {
            AssertCommonRequest(transport, 1 + (page.HasValue ? 1 : 0) + (perPage.HasValue ? 1 : 0));
            Assert.StartsWith(ListPath, transport.Uri.AbsolutePath);
            Assert.Equal(destinationId, Uri.UnescapeDataString(transport.Uri.AbsolutePath.Substring(ListPath.Length)));
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(page?.ToString(CultureInfo.InvariantCulture), query["page"]);
            Assert.Equal(perPage?.ToString(CultureInfo.InvariantCulture), query["per_page"]);
            Assert.Null(query["route_id"]);
            Assert.Null(query["route_destination_id"]);
        }

        private static void AssertCommonRequest(NotesTransport transport, int queryCount)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HasBody);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(queryCount, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class NotesTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal bool HasBody;
            internal string Accept;
            internal TrackingStream ResponseStream;

            internal NotesTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-destination-notes-list.invalid");
            }

            private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable :
                    failure == "500" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return Task.FromResult(response);
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly NotesTransport owner;
                internal FakeHandler(NotesTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request);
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
