using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class CustomNoteTypesV5Tests
    {
        [Fact]
        public void ReadsTheBareArrayWithLargeIdsAndStringValues()
        {
            const string payload = "[{\"note_custom_type_id\":9007199254740993," +
                "\"note_custom_type\":\"Café delivery condition\",\"root_owner_member_id\":9223372036854775807," +
                "\"note_custom_type_values\":[\"Intact\",\"Needs \\\"review\\\"\",\"2026-12-03T00:00:00Z\",\"\"]},null]";
            using (var transport = new NoteTypeTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetAllCustomNoteTypes(out var error);
                Assert.Null(error);
                Assert.Equal(2, result.Length);
                Assert.Equal(9007199254740993L, result[0].NoteCustomTypeId);
                Assert.Equal(long.MaxValue, result[0].RootOwnerMemberId);
                Assert.Equal("Café delivery condition", result[0].NoteCustomType);
                Assert.Equal(new[] { "Intact", "Needs \"review\"", "2026-12-03T00:00:00Z", "" }, result[0].NoteCustomTypeValues);
                Assert.Null(result[1]);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("{\"note_custom_type_id\":0,\"root_owner_member_id\":0}", true)]
        [InlineData("{\"note_custom_type_id\":null,\"root_owner_member_id\":null}", false)]
        [InlineData("{}", false)]
        public void ZeroNullAndMissingIdsRemainDistinct(string row, bool hasIds)
        {
            using (var transport = new NoteTypeTransport("[" + row + "]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var noteType = Assert.Single(manager.GetAllCustomNoteTypes(out var error));
                Assert.Null(error);
                Assert.Equal(hasIds ? (long?)0 : null, noteType.NoteCustomTypeId);
                Assert.Equal(hasIds ? (long?)0 : null, noteType.RootOwnerMemberId);
                Assert.Null(noteType.NoteCustomType);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("{\"note_custom_type_values\":[]}")]
        [InlineData("{\"note_custom_type_values\":null}")]
        [InlineData("{}")]
        public void EmptyNullAndMissingValueArraysKeepTheirMeaning(string row)
        {
            using (var transport = new NoteTypeTransport("[" + row + "]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var noteType = Assert.Single(manager.GetAllCustomNoteTypes(out var error));
                Assert.Null(error);
                if (row.Contains("[]")) Assert.Empty(noteType.NoteCustomTypeValues);
                else Assert.Null(noteType.NoteCustomTypeValues);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("null")]
        public void EmptyAndNullListsArePreserved(string payload)
        {
            using (var transport = new NoteTypeTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetAllCustomNoteTypes(out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else Assert.Empty(result);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ResponseModelsRoundTripWithBothSdkSerializers(bool useNewtonsoft)
        {
            var original = new[]
            {
                new CustomNoteTypeResponse
                {
                    NoteCustomTypeId = 9007199254740993L,
                    NoteCustomType = "Condition",
                    RootOwnerMemberId = long.MaxValue,
                    NoteCustomTypeValues = new[] { "Intact", "2026-12-03T00:00:00Z" }
                },
                new CustomNoteTypeResponse { NoteCustomTypeId = 0, RootOwnerMemberId = 0, NoteCustomTypeValues = new string[0] },
                new CustomNoteTypeResponse(), null
            };
            var json = useNewtonsoft
                ? R4MeUtils.SerializeObjectToJson(original, true)
                : R4MeUtils.SerializeObjectToJson(original);
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var result = useNewtonsoft
                    ? stream.ReadObjectNew<CustomNoteTypeResponse[]>()
                    : stream.ReadObject<CustomNoteTypeResponse[]>();
                Assert.Equal(4, result.Length);
                Assert.Equal(9007199254740993L, result[0].NoteCustomTypeId);
                Assert.Equal(long.MaxValue, result[0].RootOwnerMemberId);
                Assert.Equal("Condition", result[0].NoteCustomType);
                Assert.Equal(original[0].NoteCustomTypeValues, result[0].NoteCustomTypeValues);
                Assert.Equal(0L, result[1].NoteCustomTypeId);
                Assert.Equal(0L, result[1].RootOwnerMemberId);
                Assert.Empty(result[1].NoteCustomTypeValues);
                Assert.Null(result[2].NoteCustomTypeId);
                Assert.Null(result[2].RootOwnerMemberId);
                Assert.Null(result[2].NoteCustomTypeValues);
                Assert.Null(result[3]);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("invalid-id")]
        public void FailuresUseTheExistingV5ErrorResponse(string failure)
        {
            var payload = failure == "malformed" ? "[broken" : failure == "invalid-id"
                ? "[{\"note_custom_type_id\":\"not-an-integer\"}]" : "[]";
            using (var transport = new NoteTypeTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAllCustomNoteTypes(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void LegacyListKeepsItsEndpointAndExistingModel()
        {
            using (var transport = new NoteTypeTransport("[{\"note_custom_type_id\":7," +
                "\"note_custom_type\":\"Legacy\",\"root_owner_member_id\":12,\"note_custom_type_values\":[\"Yes\"]}]"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var result = manager.GetAllCustomNoteTypes(out var error);
                Assert.Equal(string.Empty, error);
                var noteType = Assert.Single(Assert.IsType<CustomNoteType[]>(result));
                Assert.Equal(7, noteType.NoteCustomTypeID);
                Assert.Equal(12, noteType.RootOwnerMemberID);
                Assert.Equal("Legacy", noteType.NoteCustomType);
                Assert.Equal(new[] { "Yes" }, noteType.NoteCustomTypeValues);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api.v4/note_custom_types.php", transport.RequestUri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static void AssertRequest(NoteTypeTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/custom-note-type", transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.False(transport.HasBody);
        }

        private sealed class NoteTypeTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri RequestUri;
            internal int RequestCount;
            internal bool HasBody;

            internal NoteTypeTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-custom-note-types.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Task.FromResult(response);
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
