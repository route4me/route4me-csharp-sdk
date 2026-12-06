using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TelematicsGatewayResyncTests
    {
        private const string ApiToken = "fixture-gateway-token";
        private const string ConnectionToken = "fixture-connection";
        private const string InvalidAcknowledgment = "Telematics gateway resync did not return a JSON acknowledgment.";

        [Theory]
        [InlineData(ApiToken, ConnectionToken)]
        [InlineData("fixture /?&=%26+# café", "connection /?%2F&=# 日本語")]
        public void SendsOneBodylessResyncAndPreservesAcknowledgment(string apiToken, string connectionToken)
        {
            const string payload = "{\"status\":\"OK\",\"future\":{\"count\":9007199254740993," +
                "\"ratio\":1.123456789012345678901234567,\"timestamp\":\"2026-12-04T10:15:30+00:00\",\"items\":[null]}}";
            using (var content = new TrackingContent(payload))
            using (var transport = new ResyncTransport(_ => new HttpResponseMessage(HttpStatusCode.OK)
                { Content = content }))
            {
                var acknowledgment = transport.Resync(apiToken, connectionToken, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal("OK", (string)acknowledgment["status"]);
                Assert.Equal(9007199254740993L, (long)acknowledgment["future"]["count"]);
                Assert.Equal(1.123456789012345678901234567m, (decimal)acknowledgment["future"]["ratio"]);
                Assert.Equal("2026-12-04T10:15:30+00:00", (string)acknowledgment["future"]["timestamp"]);
                Assert.Equal(JTokenType.String, acknowledgment["future"]["timestamp"].Type);
                Assert.Equal(JTokenType.Null, acknowledgment["future"]["items"][0].Type);
                Assert.True(content.IsDisposed);
                transport.AssertSingleRequest(apiToken, connectionToken);
            }
        }

        [Theory]
        [InlineData(null, ConnectionToken)]
        [InlineData("", ConnectionToken)]
        [InlineData(" \t", ConnectionToken)]
        [InlineData(ApiToken, null)]
        [InlineData(ApiToken, "")]
        [InlineData(ApiToken, " \t")]
        [InlineData(ApiToken, ".")]
        [InlineData(ApiToken, "..")]
        public void RejectsInvalidTokensBeforeAcquiringTransport(string apiToken, string connectionToken)
        {
            using (var transport = new ResyncTransport(_ => throw new InvalidOperationException()))
            {
                Assert.Null(transport.Resync(apiToken, connectionToken, out var error));
                Assert.Equal(string.IsNullOrWhiteSpace(apiToken)
                    ? "A telematics gateway API token is required."
                    : "A telematics connection token other than a dot segment is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(302)]
        [InlineData(403)]
        [InlineData(503)]
        public void RefusesRedirectsAndDoesNotRepeatFailedRequests(int status)
        {
            using (var content = new TrackingContent(ApiToken + ConnectionToken))
            using (var transport = new ResyncTransport(request => new HttpResponseMessage((HttpStatusCode)status)
            {
                Content = content,
                ReasonPhrase = ApiToken + " " + ConnectionToken,
                Headers = { Location = new Uri("https://redirect.invalid/?" + request.Query.TrimStart('?')) }
            }))
            {
                Assert.Null(transport.Resync(ApiToken, ConnectionToken, out var error));
                Assert.Equal("Telematics gateway resync request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                Assert.True(content.IsDisposed);
                transport.AssertSingleRequest(ApiToken, ConnectionToken);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData("null")]
        [InlineData("[{\"status\":\"OK\"}]")]
        [InlineData("{\"status\":\"" + ApiToken)]
        public void MissingOrInvalidAcknowledgmentIsAnError(string payload)
        {
            using (var transport = new ResyncTransport(_ => new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(payload) }))
            {
                Assert.Null(transport.Resync(ApiToken, ConnectionToken, out var error));
                Assert.Equal(InvalidAcknowledgment, error);
                transport.AssertSingleRequest(ApiToken, ConnectionToken);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TransportErrorsDoNotExposeDiagnosticsOrRepeatRequests(bool canceled)
        {
            using (var transport = new ResyncTransport(uri =>
            {
                if (canceled) throw new TaskCanceledException(uri.ToString());
                throw new HttpRequestException(uri.ToString());
            }))
            {
                Assert.Null(transport.Resync(ApiToken, ConnectionToken, out var error));
                Assert.Equal(canceled ? "Telematics gateway resync request was canceled or timed out." :
                    "Telematics gateway resync request failed.", error);
                transport.AssertSingleRequest(ApiToken, ConnectionToken);
            }
        }

        private sealed class ResyncTransport : HttpMessageHandler
        {
            private readonly Func<Uri, HttpResponseMessage> respond;
            private readonly HttpClient client;
            private Uri uri;
            private HttpMethod method;
            private bool hasBody;
            private bool hasCredentials;
            private string accept;

            internal int AcquireCount { get; private set; }
            internal int RequestCount { get; private set; }

            internal ResyncTransport(Func<Uri, HttpResponseMessage> respond)
            {
                this.respond = respond;
                client = new HttpClient(this, disposeHandler: false);
            }

            internal JObject Resync(string apiToken, string connectionToken, out string error)
            {
                return Route4MeManager.ResyncTelematicsGatewayConnectionVehicles(apiToken, connectionToken, () =>
                {
                    AcquireCount++;
                    return client;
                }, out error);
            }

            internal void AssertSingleRequest(string apiToken, string connectionToken)
            {
                Assert.Equal(1, AcquireCount);
                Assert.Equal(1, RequestCount);
                Assert.Equal(HttpMethod.Get, method);
                Assert.Equal("https://production-api-telematics.route4me.com", uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal("/api/connections/" + Uri.EscapeDataString(connectionToken) + "/vehicles/resync",
                    uri.AbsolutePath);
                Assert.Equal(string.Empty, uri.Fragment);
                Assert.Equal(string.Empty, uri.UserInfo);
                Assert.False(hasBody);
                Assert.False(hasCredentials);
                Assert.Equal("application/json", accept);
                var query = HttpUtility.ParseQueryString(uri.Query);
                Assert.Equal("api_token", Assert.Single(query.AllKeys));
                Assert.Equal(apiToken, Assert.Single(query.GetValues("api_token")));
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                uri = request.RequestUri;
                method = request.Method;
                hasBody = request.Content != null;
                hasCredentials = request.Headers.Authorization != null || request.Headers.Contains("Cookie");
                accept = request.Headers.Accept.ToString();
                return Task.FromResult(respond(uri));
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class TrackingContent : StreamContent
        {
            internal bool IsDisposed { get; private set; }

            internal TrackingContent(string payload) : base(new MemoryStream(Encoding.UTF8.GetBytes(payload))) { }

            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
