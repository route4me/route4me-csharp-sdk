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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TelematicsConnectionTokenTests
    {
        [Theory]
        [InlineData("fixture%2F&other=value+ #/é")]
        [InlineData("")]
        [InlineData(" \t")]
        public void TokenValuesAreEncodedOnceWithoutChangingCallerOptions(string token)
        {
            var options = new TelematicsConnectionListParameters { ConnectionToken = token };
            using (var transport = new TokenTransport("[]"))
            {
                Assert.Empty(transport.Manager().ListTelematicsConnections(options, out var error));
                Assert.Null(error);
                AssertStrictRequest(transport, token);
                Assert.Equal(token, options.ConnectionToken);
                Assert.Null(options.Page);
                Assert.Null(options.PerPage);
            }
        }

        [Theory]
        [InlineData("en-US", null, null)]
        [InlineData("fr-FR", 2147483648L, null)]
        [InlineData("ar-SA", null, 100)]
        [InlineData("fr-FR", 1L, 1)]
        public void TokenPaginationKeepsOptionalAndInvariantValues(string culture, long? page, int? perPage)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var options = new TelematicsConnectionListParameters
                    { ConnectionToken = "fixture-token", Page = page, PerPage = perPage };
                using (var transport = new TokenTransport("[]"))
                {
                    Assert.Empty(transport.Manager().ListTelematicsConnections(options, out var error));
                    Assert.Null(error);
                    AssertStrictRequest(transport, options.ConnectionToken, page: page, perPage: perPage);
                    Assert.Equal(page, options.Page);
                    Assert.Equal(perPage, options.PerPage);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("fixture%2F&extra=value+ #/é")]
        [InlineData("fixture%2526=+?")]
        public void ConfiguredKeyIsEncodedExactlyOnce(string key)
        {
            using (var transport = new TokenTransport("[]"))
            {
                Assert.Empty(transport.Manager(key).ListTelematicsConnections(
                    new TelematicsConnectionListParameters { ConnectionToken = "fixture%26&token=value" }, out var error));
                Assert.Null(error);
                AssertStrictRequest(transport, "fixture%26&token=value", key);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void MissingKeyRejectsTheTokenBeforeEitherTransport(string key)
        {
            using (var transport = new TokenTransport("[]"))
            {
                Assert.Null(transport.Manager(key).ListTelematicsConnections(TokenOptions(), out var error));
                Assert.False(error.Status);
                Assert.Single(error.Messages);
                Assert.Equal("An API key is required for a token-filtered telematics connection lookup.",
                    Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void CompleteRowsRetainNestedNullFalseNumbersAndDateStrings()
        {
            const string payload = "[{\"id\":9007199254740993,\"is_enabled\":false,\"user_id\":null," +
                "\"created_at\":\"2026-12-03T10:15:30+02:00\",\"metadata\":{\"decimal\":0.1234567890123456789012345678," +
                "\"nested\":[null,false,0,[],{}]},\"sync_entities\":[{\"default_value\":false}]," +
                "\"future_field\":{\"value\":\"unchanged\"}},null]";
            using (var transport = new TokenTransport(payload))
            {
                var rows = transport.Manager().ListTelematicsConnections(TokenOptions(), out var error);
                Assert.Null(error);
                Assert.Equal(2, rows.Length);
                Assert.Null(rows[1]);
                var row = rows[0];
                Assert.Equal(9007199254740993L, row["id"].Value<long>());
                Assert.False(row["is_enabled"].Value<bool>());
                Assert.Equal(JTokenType.Null, row["user_id"].Type);
                Assert.Equal(JTokenType.String, row["created_at"].Type);
                Assert.Equal("2026-12-03T10:15:30+02:00", row["created_at"].Value<string>());
                Assert.Equal(0.1234567890123456789012345678m, row["metadata"]["decimal"].Value<decimal>());
                Assert.Equal(5, ((JArray)row["metadata"]["nested"]).Count);
                Assert.False(row["sync_entities"][0]["default_value"].Value<bool>());
                Assert.Equal("unchanged", row["future_field"]["value"].Value<string>());
                AssertStrictRequest(transport, "fixture-token");
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(null)]
        public void EmptyAndNullReceiptsKeepTheirMeaning(string payload)
        {
            using (var transport = new TokenTransport(payload))
            {
                var rows = transport.Manager().ListTelematicsConnections(TokenOptions(), out var error);
                Assert.Null(error);
                if (payload == "[]") Assert.Empty(rows);
                else Assert.Null(rows);
                AssertStrictRequest(transport, "fixture-token");
            }
        }

        [Theory]
        [InlineData(201)]
        [InlineData(204)]
        [InlineData(302)]
        [InlineData(400)]
        [InlineData(406)]
        [InlineData(500)]
        public void HttpFailuresExposeOnlyFixedMessageAndStatus(int status)
        {
            using (var transport = new TokenTransport("untrusted response fixture", status))
            {
                Assert.Null(transport.Manager().ListTelematicsConnections(TokenOptions(), out var error));
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Single(error.Messages);
                Assert.Equal("Telematics connection lookup failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", Assert.Single(error.Messages["Error"]));
                AssertStrictRequest(transport, "fixture-token");
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("[42]")]
        [InlineData("{\"invalid\":]}")]
        [InlineData("false")]
        public void InvalidResponsesUseFixedDiagnostics(string payload)
        {
            using (var transport = new TokenTransport(payload))
            {
                Assert.Null(transport.Manager().ListTelematicsConnections(TokenOptions(), out var error));
                Assert.False(error.Status);
                Assert.Single(error.Messages);
                Assert.Equal("Telematics connection lookup response was not a JSON object array.",
                    Assert.Single(error.Messages["Error"]));
                AssertStrictRequest(transport, "fixture-token");
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresDoNotExposeTheRequestOrException(string failure)
        {
            using (var transport = new TokenTransport("[]", failure: failure))
            {
                Assert.Null(transport.Manager().ListTelematicsConnections(TokenOptions(), out var error));
                Assert.False(error.Status);
                Assert.Single(error.Messages);
                Assert.Equal(failure == "canceled"
                    ? "Telematics connection lookup was canceled or timed out."
                    : "Telematics connection lookup failed.", Assert.Single(error.Messages["Error"]));
                AssertStrictRequest(transport, "fixture-token");
            }
        }

        [Theory]
        [InlineData(0L, null)]
        [InlineData(-1L, null)]
        [InlineData(null, 0)]
        [InlineData(null, -1)]
        [InlineData(null, 101)]
        public void InvalidPaginationStillFailsBeforeEitherTransport(long? page, int? perPage)
        {
            using (var transport = new TokenTransport("[]"))
            {
                Assert.Null(transport.Manager().ListTelematicsConnections(new TelematicsConnectionListParameters
                    { ConnectionToken = "fixture-token", Page = page, PerPage = perPage }, out var error));
                Assert.False(error.Status);
                Assert.Contains(page.HasValue ? "Page must be at least 1" : "PerPage must be between 1 and 100",
                    Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.RequestCount);
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NullTokenKeepsTheOriginalListingTransport(bool nullOptions)
        {
            using (var transport = new TokenTransport("[]"))
            {
                Assert.Empty(transport.Manager().ListTelematicsConnections(nullOptions ? null :
                    new TelematicsConnectionListParameters { Page = 2, PerPage = 25 }, out var error));
                Assert.Null(error);
                Assert.Equal(1, transport.AcquireCount);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal("/modules/api/v5.0/telematics/connections", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(nullOptions ? 1 : 3, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Null(query["connection_token"]);
                Assert.Equal(nullOptions ? null : "2", query["page"]);
                Assert.Equal(nullOptions ? null : "25", query["per_page"]);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.False(transport.HadContent);
            }
        }

        [Fact]
        public void HistoricalByTokenLookupKeepsItsExistingRoute()
        {
            using (var transport = new TokenTransport("{}"))
            {
                Assert.NotNull(transport.Manager().GetTelematicsConnectionByToken(
                    new ConnectionParameters { ConnectionToken = "fixture-token" }, out var error));
                Assert.Null(error);
                Assert.Equal(1, transport.AcquireCount);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://virtserver.swaggerhub.com", transport.Authority);
                Assert.Equal("/Route4Me/telematics-gateway/1.0.0/connections/fixture-token", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.False(transport.HadContent);
            }
        }

        [Fact]
        public void AsyncTransportCompletesWithoutPostingToTheCallingContext()
        {
            var previous = SynchronizationContext.Current;
            var context = new RejectingContext();
            try
            {
                SynchronizationContext.SetSynchronizationContext(context);
                using (var transport = new TokenTransport("[]"))
                {
                    Assert.Empty(transport.Manager().ListTelematicsConnections(TokenOptions(), out var error));
                    Assert.Null(error);
                    AssertStrictRequest(transport, "fixture-token");
                }
                Assert.Equal(0, context.PostCount);
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }

        private static TelematicsConnectionListParameters TokenOptions() =>
            new TelematicsConnectionListParameters { ConnectionToken = "fixture-token" };

        private static void AssertStrictRequest(TokenTransport transport, string token, string key = "fixture-key",
            long? page = null, int? perPage = null)
        {
            Assert.Equal(0, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/modules/api/v5.0/telematics/connections", transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HadContent);
            Assert.Equal("application/json", transport.Accept);
            Assert.Null(transport.Authorization);
            Assert.Null(transport.Cookie);
            Assert.True(transport.CanBeCanceled);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.StrictClient.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(2 + (page.HasValue ? 1 : 0) + (perPage.HasValue ? 1 : 0), query.Count);
            Assert.Equal(token, query["connection_token"]);
            Assert.Single(query.GetValues("connection_token"));
            Assert.Equal(key, query["api_key"]);
            Assert.Single(query.GetValues("api_key"));
            Assert.Equal(page?.ToString(CultureInfo.InvariantCulture), query["page"]);
            Assert.Equal(perPage?.ToString(CultureInfo.InvariantCulture), query["per_page"]);
            Assert.Throws<ObjectDisposedException>(() => transport.Request.Content = null);
            if (transport.ResponseContent != null) Assert.True(transport.ResponseContent.IsDisposed);
        }

        private sealed class RejectingContext : SynchronizationContext
        {
            internal int PostCount;
            public override void Post(SendOrPostCallback callback, object state)
            {
                PostCount++;
                throw new InvalidOperationException("The calling context must not be used.");
            }
        }

        private sealed class TrackedContent : StringContent
        {
            internal bool IsDisposed;
            internal TrackedContent(string payload) : base(payload, Encoding.UTF8, "application/json") { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class TokenTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly string failure;
            private readonly Handler handler;
            private HttpClient legacyClient;
            private HttpResponseMessage response;
            internal readonly HttpClient StrictClient;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal HttpRequestMessage Request;
            internal bool HadContent;
            internal bool CanBeCanceled;
            internal string Accept;
            internal string Authorization;
            internal string Cookie;
            internal TrackedContent ResponseContent;

            internal TokenTransport(string payload, int status = 200, string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                handler = new Handler(this);
                StrictClient = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", handler);
            }

            internal Route4MeManagerV5 Manager(string key = "fixture-key") =>
                new Route4MeManagerV5(key, Acquire, null, StrictClient);

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                legacyClient = new HttpClient(handler, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(legacyClient, "offline-token-list.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Request = request;
                Uri = request.RequestUri;
                Method = request.Method;
                HadContent = request.Content != null;
                CanBeCanceled = cancellationToken.CanBeCanceled;
                Accept = request.Headers.Accept.ToString();
                Authorization = request.Headers.Authorization?.ToString();
                Cookie = request.Headers.Contains("Cookie") ? string.Join(",", request.Headers.GetValues("Cookie")) : null;
                await Task.Yield();
                if (failure == "transport") throw new HttpRequestException("Untrusted exception fixture: " + request.RequestUri);
                if (failure == "canceled") throw new OperationCanceledException("Untrusted cancellation fixture: " + request.RequestUri);
                ResponseContent = payload == null ? null : new TrackedContent(payload);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = ResponseContent,
                    ReasonPhrase = "Untrusted reason fixture"
                };
                if (status == 302) response.Headers.Location = new Uri("https://offline-redirect.invalid/");
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                legacyClient?.Dispose();
                StrictClient.Dispose();
            }

            private sealed class Handler : HttpMessageHandler
            {
                private readonly TokenTransport owner;
                internal Handler(TokenTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                    owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
