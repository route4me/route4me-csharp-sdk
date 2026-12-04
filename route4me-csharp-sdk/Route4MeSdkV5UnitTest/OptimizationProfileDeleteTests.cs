using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OptimizationProfileDeleteTests
    {
        private const string ProfileId = "00000000-0000-0000-0000-000000000001";
        private const string ProfilePath = "/modules/api/v5.0/optimization-profiles/";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DeletesWithoutAPayloadAndReturnsTheExistingTypedStatus(bool status)
        {
            using (var transport = new ProfileTransport(status ? "{\"status\":true}" : "{\"status\":false}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.DeleteOptimizationProfile(ProfileId, out var error);
                Assert.Null(error);
                Assert.IsType<StatusResponse>(response);
                Assert.Equal(status, response.status);
                AssertRequest(transport, ProfileId);
            }
        }

        [Theory]
        [InlineData("profile /?#+%&=日本語", "profile%20%2F%3F%23%2B%25%26%3D%E6%97%A5%E6%9C%AC%E8%AA%9E")]
        [InlineData("%2e%2e", "%252e%252e")]
        [InlineData(" profile ", "%20profile%20")]
        public void EncodesTheUnchangedIdAsOnePathSegment(string id, string encodedId)
        {
            using (var transport = new ProfileTransport("{\"status\":true}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.True(manager.DeleteOptimizationProfile(id, out var error).status);
                Assert.Null(error);
                AssertRequest(transport, encodedId);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentIdsBeforeTransport(string id)
        {
            using (var transport = new ProfileTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.DeleteOptimizationProfile(id, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("optimization profile ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        public void MissingStatusAndJsonNullKeepExistingModelBehavior(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.DeleteOptimizationProfile(ProfileId, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(response);
                else Assert.False(response.status);
                AssertRequest(transport, ProfileId);
            }
        }

        [Theory]
        [InlineData("not-found")]
        [InlineData("validation")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("invalid-status")]
        public void RequestAndParsingFailuresReturnTheExistingErrorShape(string failure)
        {
            var status = failure == "not-found" ? 404 : failure == "validation" ? 406 : 200;
            var payload = status != 200
                ? "{\"status\":false,\"code\":" + status + ",\"messages\":{\"optimization_profile_id\":[\"Fixture rejected\"]}}"
                : failure == "malformed" ? "{broken" : failure == "invalid-status" ? "{\"status\":\"not-a-bool\"}" : "{}";
            using (var transport = new ProfileTransport(payload, failure, (HttpStatusCode)status))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.DeleteOptimizationProfile(ProfileId, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (status != 200)
                {
                    Assert.Equal(status, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["optimization_profile_id"]));
                }
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                AssertRequest(transport, ProfileId);
            }
        }

        [Fact]
        public void NonStreamHttpFailuresKeepTheExistingBodyFallback()
        {
            const string payload = "{\"status\":false,\"code\":500,\"messages\":{\"profile\":[\"Fixture failure\"]}}";
            using (var transport = new ProfileTransport(payload, status: HttpStatusCode.InternalServerError, stringContent: true))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.DeleteOptimizationProfile(ProfileId, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                AssertRequest(transport, ProfileId);
            }
        }

        [Fact]
        public void ExistingProfileLookupStillUsesGetAndReturnsItsWholeObject()
        {
            using (var transport = new ProfileTransport("{\"optimization_profile_id\":\"" + ProfileId + "\",\"profile_name\":\"Existing\"}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var profile = manager.GetOptimizationProfileById(ProfileId, out var error);
                Assert.Null(error);
                Assert.Equal(ProfileId, (string)profile["optimization_profile_id"]);
                Assert.Equal("Existing", (string)profile["profile_name"]);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(ProfilePath + ProfileId, transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static void AssertRequest(ProfileTransport transport, string encodedId)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Delete, transport.Method);
            Assert.Equal(ProfilePath + encodedId, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.NotNull(transport.Body);
            Assert.Empty(transport.Body);
            Assert.Equal(0L, transport.ContentLength);
            Assert.Null(transport.ContentType);
        }

        private sealed class ProfileTransport : HttpMessageHandler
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

            internal ProfileTransport(string payload, string failure = null,
                HttpStatusCode status = HttpStatusCode.OK, bool stringContent = false)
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
                return new HttpClientHolder(client, "offline-optimization-profile-delete.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    ContentLength = request.Content.Headers.ContentLength;
                    ContentType = request.Content.Headers.ContentType?.ToString();
                }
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
