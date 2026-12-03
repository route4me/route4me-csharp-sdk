using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LocationTypeDeleteTests
    {
        private const string TypeId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData(TypeId, true)]
        [InlineData("0123456789abcdef0123456789abcdef", false)]
        public void DeletesTheExactIdWithAnEmptyBodyAndReturnsTheApiStatus(string id, bool status)
        {
            using (var transport = new DeleteTransport(status ? "{\"status\":true}" : "{\"status\":false}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.DeleteLocationType(id, out var error);
                Assert.Null(error);
                Assert.Equal(status, result.status);
                AssertDeleteRequest(transport, id);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("0123456789ABCDEF0123456789ABCDE")]
        [InlineData("0123456789ABCDEF0123456789ABCDEF0")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData("../0123456789ABCDEF0123456789ABCDEF?api_key=other")]
        public void RejectsIdsOutsideTheDocumentedHex32FormatBeforeTransport(string id)
        {
            using (var transport = new DeleteTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.DeleteLocationType(id, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        public void PreservesExistingMissingAndNullStatusResponseSemantics(string payload)
        {
            using (var transport = new DeleteTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.DeleteLocationType(TypeId, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else Assert.False(result.status);
                AssertDeleteRequest(transport, TypeId);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ServerErrorsKeepTheExistingErrorResponse(bool stringContent)
        {
            var payload = stringContent
                ? "{\"status\":false,\"code\":500,\"exit_code\":1,\"error\":\"Fixture failure\",\"messages\":[\"Fixture rejected\"]}"
                : "{\"status\":false,\"code\":500,\"messages\":{\"location_type_id\":[\"Fixture rejected\"]}}";
            using (var transport = new DeleteTransport(payload, status: HttpStatusCode.InternalServerError, stringContent: stringContent))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.DeleteLocationType(TypeId, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (stringContent) Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    Assert.Equal(500, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["location_type_id"]));
                }
                AssertDeleteRequest(transport, TypeId);
            }
        }

        [Theory]
        [InlineData("transport", "{}")]
        [InlineData("canceled", "{}")]
        [InlineData("malformed", "{")]
        [InlineData("wrong-shape", "[]")]
        public void TransportAndParsingFailuresReturnErrors(string failure, string payload)
        {
            using (var transport = new DeleteTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.DeleteLocationType(TypeId, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertDeleteRequest(transport, TypeId);
            }
        }

        [Fact]
        public void ExistingLookupStillUsesGetWithoutARequestBody()
        {
            using (var transport = new DeleteTransport("{\"location_type_id\":\"" + TypeId + "\",\"name\":\"Fixture\"}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetLocationTypeById(TypeId, out var error);
                Assert.Null(error);
                Assert.Equal(TypeId, result.LocationTypeId);
                Assert.Equal("Fixture", result.Name);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/address-book/locations/types/" + TypeId, transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                Assert.Null(transport.ContentType);
            }
        }

        private static void AssertDeleteRequest(DeleteTransport transport, string id)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Delete, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-book/locations/types/" + id, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.NotNull(transport.Body);
            Assert.Empty(transport.Body);
            Assert.Equal(0L, transport.ContentLength);
            Assert.Null(transport.ContentType);
        }

        private sealed class DeleteTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly HttpStatusCode status;
            private readonly bool stringContent;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal byte[] Body;
            internal long? ContentLength;
            internal string ContentType;

            internal DeleteTransport(string payload, string failure = null, HttpStatusCode status = HttpStatusCode.OK,
                bool stringContent = false)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                this.stringContent = stringContent;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-location-type-delete.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = request.Content == null ? null : await request.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                ContentLength = request.Content?.Headers.ContentLength;
                ContentType = request.Content?.Headers.ContentType?.ToString();
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(status)
                {
                    Content = stringContent ? (HttpContent)new StringContent(payload)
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
