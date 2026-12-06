using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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
    public class OrderGroupProfileAssignmentTests
    {
        private const string GroupId = "group /?&=+# 例";
        private const string ProfileId = "profile%2F + café";
        private const string AssignmentPath = "/modules/api/v5.0/orders/aggregation/assign-optimization-profile";

        [Theory]
        [InlineData(200, "application/json", " {\r\n  \"data\": {\"id\": 9007199254740993, \"date\": \"2026-12-06T10:15:30+02:00\"}\r\n}\t")]
        [InlineData(200, "application/json", "[false, 0, null]")]
        [InlineData(200, "application/json", "null")]
        [InlineData(200, "text/plain", "  Accepted: café 日本語\r\n")]
        [InlineData(200, "text/plain", "{text that resembles JSON")]
        [InlineData(200, "text/plain", " \t\r\n")]
        [InlineData(204, "text/plain", "")]
        public void PreservesCompleteJsonAndPlainSuccessText(int status, string mediaType, string body)
        {
            using (var transport = new AssignmentTransport(status, body, mediaType))
            {
                var response = transport.Manager.AssignOptimizationProfileToOrderGroup(GroupId, ProfileId, out var error);

                Assert.Null(error);
                Assert.Equal(body, response);
                AssertAssignmentRequest(transport);
            }
        }

        [Theory]
        [InlineData(null, ProfileId)]
        [InlineData("", ProfileId)]
        [InlineData(" \t", ProfileId)]
        [InlineData(GroupId, null)]
        [InlineData(GroupId, "")]
        [InlineData(GroupId, " \t")]
        public void RejectsMissingIdsBeforeAcquiringTransport(string groupId, string profileId)
        {
            using (var transport = new AssignmentTransport())
            {
                Assert.Null(transport.Manager.AssignOptimizationProfileToOrderGroup(groupId, profileId, out var error));
                Assert.False(error.Status);
                Assert.Contains("group ID", Assert.Single(error.Messages["Error"]));
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("")]
        [InlineData(null)]
        public void EncodesConfiguredKeysOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new AssignmentTransport(apiKey: apiKey))
            {
                Assert.Equal("{}", transport.Manager.AssignOptimizationProfileToOrderGroup(GroupId, ProfileId,
                    out var error));
                Assert.Null(error);
                AssertAssignmentRequest(transport, apiKey);
            }
        }

        [Fact]
        public void PreservesStructuredHttpErrors()
        {
            using (var transport = new AssignmentTransport(406,
                "{\"status\":false,\"code\":406,\"messages\":{\"group_id\":[\"Fixture rejected\"]}}"))
            {
                Assert.Null(transport.Manager.AssignOptimizationProfileToOrderGroup(GroupId, ProfileId, out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["group_id"]));
                AssertAssignmentRequest(transport);
            }
        }

        [Theory]
        [InlineData("unavailable")]
        [InlineData("canceled")]
        public void PreservesTransportErrorsAndDisposesTheRequest(string failure)
        {
            using (var transport = new AssignmentTransport(failure: failure))
            {
                Assert.Null(transport.Manager.AssignOptimizationProfileToOrderGroup(GroupId, ProfileId, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertAssignmentRequest(transport);
            }
        }

        private static void AssertAssignmentRequest(AssignmentTransport transport, string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(AssignmentPath, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.MediaType);
            var body = JObject.Parse(transport.RequestBody);
            Assert.Equal(2, body.Count);
            Assert.Equal(GroupId, (string)body["group_id"]);
            Assert.Equal(ProfileId, (string)body["optimization_profile_id"]);
            Assert.False(transport.RequestStream.CanRead);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey))
                Assert.Empty(query.AllKeys);
            else
            {
                Assert.Single(query.AllKeys);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class AssignmentTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly int status;
            private readonly string body;
            private readonly string responseMediaType;
            private readonly string failure;
            private HttpResponseMessage response;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string RequestBody { get; private set; }
            internal string MediaType { get; private set; }
            internal Stream RequestStream { get; private set; }

            internal AssignmentTransport(int status = 200, string body = "{}", string responseMediaType = "application/json",
                string apiKey = "fixture-key", string failure = null)
            {
                this.status = status;
                this.body = body;
                this.responseMediaType = responseMediaType;
                this.failure = failure;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5(apiKey, authority =>
                {
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-order-assignment.invalid");
                });
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                MediaType = request.Content.Headers.ContentType?.MediaType;
                RequestBody = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                if (failure == "unavailable") throw new HttpRequestException("Fixture transport failure.");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);

                var content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)));
                content.Headers.ContentType = new MediaTypeHeaderValue(responseMediaType);
                response = new HttpResponseMessage((HttpStatusCode)status) { Content = content };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
