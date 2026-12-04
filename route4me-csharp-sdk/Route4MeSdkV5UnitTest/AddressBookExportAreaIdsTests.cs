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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookExportAreaIdsTests
    {
        private const string ExportPath = "/modules/api/v5.0/address-book/addresses/export-by-area-ids";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsTheExactStringListAndFilenameWithoutChangingTheCaller(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var ids = new[] { "fixture-territory", "with/escaped?&\"\\ café 日本語", "fixture-territory" };
                var original = (string[])ids.Clone();
                const string filename = "  café & 日本語 \"export\".csv  ";
                using (var transport = new ExportTransport(200, "{\"status\":false}"))
                {
                    var result = transport.Manager.ExportAddressBookContactsByAreaIds(ids, filename, out var error);
                    Assert.Null(error);
                    Assert.Equal(HttpStatusCode.OK, result.StatusCode);
                    Assert.Equal("{\"status\":false}", result.RawBody);
                    Assert.Equal(original, ids);
                    AssertAreaRequest(transport, original, filename);
                    Assert.False(transport.RequestStream.CanRead);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(200, "{}")]
        [InlineData(202, "{\"status\":false}")]
        [InlineData(200, "")]
        [InlineData(202, "null")]
        [InlineData(202, "not JSON")]
        [InlineData(200, " \t\r\n")]
        [InlineData(204, null)]
        public void PreservesActualSuccessStatusAndUnparsedBody(int status, string body)
        {
            using (var transport = new ExportTransport(status, body, streamContent: false))
            {
                var result = transport.Manager.ExportAddressBookContactsByAreaIds(new[] { "fixture" }, "file.csv",
                    out var error);
                Assert.Null(error);
                Assert.Equal((HttpStatusCode)status, result.StatusCode);
                Assert.Null(result.Location);
                Assert.Equal(body ?? string.Empty, result.RawBody);
                AssertAreaRequest(transport, new[] { "fixture" }, "file.csv");
            }
        }

        [Theory]
        [InlineData("/jobs/fixture%2Fjob?marker=%2f%2B")]
        [InlineData("https://EXAMPLE.invalid:443/a/../status?marker=%2f")]
        [InlineData("urn:fixture:export")]
        public void RetainsOriginalOptionalLocationWithoutFollowingIt(string location)
        {
            using (var transport = new ExportTransport(202, " raw body\r\n", location: location))
            {
                var result = transport.Manager.ExportAddressBookContactsByAreaIds(new[] { "fixture" }, "file.csv",
                    out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal(location, result.Location);
                Assert.Equal(" raw body\r\n", result.RawBody);
                AssertAreaRequest(transport, new[] { "fixture" }, "file.csv");
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RejectsNullArgumentsBeforeTransport(bool nullIds)
        {
            using (var transport = new ExportTransport(200, "{}"))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByAreaIds(
                    nullIds ? null : new[] { "fixture" }, nullIds ? "file.csv" : null, out var error));
                Assert.False(error.Status);
                Assert.Contains(nullIds ? "territoryIds" : "filename", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(true, "")]
        [InlineData(true, "file.csv")]
        [InlineData(false, " \t ")]
        public void PreservesEmptyValuesForServerValidation(bool emptyIds, string filename)
        {
            var ids = emptyIds ? new string[0] : new[] { "" };
            using (var transport = new ExportTransport(200, "{}"))
            {
                Assert.NotNull(transport.Manager.ExportAddressBookContactsByAreaIds(ids, filename, out var error));
                Assert.Null(error);
                AssertAreaRequest(transport, ids, filename);
            }
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void ForbiddenResponsesKeepStructuredAndRawErrorConventions(bool streamContent, bool structured)
        {
            var payload = structured
                ? "{\"status\":false,\"code\":403,\"messages\":{\"territory_ids\":[\"Fixture forbidden\"]}}"
                : "{\"error\":\"Fixture forbidden\"}";
            using (var transport = new ExportTransport(403, payload, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByAreaIds(new[] { "fixture" }, "file.csv",
                    out var error));
                Assert.False(error.Status);
                if (streamContent && structured)
                {
                    Assert.Equal(403, error.Code);
                    Assert.Equal("Fixture forbidden", Assert.Single(error.Messages["territory_ids"]));
                }
                else
                    Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertAreaRequest(transport, new[] { "fixture" }, "file.csv");
                Assert.False(transport.RequestStream.CanRead);
                if (streamContent) Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new ExportTransport(200, "{}", failure: failure))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByAreaIds(new[] { "fixture" }, "file.csv",
                    out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertAreaRequest(transport, new[] { "fixture" }, "file.csv");
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Fact]
        public void ExistingContactIdExportKeepsItsNumericPayloadAndEndpoint()
        {
            using (var transport = new ExportTransport(202, "queued"))
            {
                var result = transport.Manager.ExportAddressBookContactsByIds(new[] { 8L, 8L, long.MaxValue }, out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal("queued", result.RawBody);
                var body = AssertRequest(transport, "/modules/api/v5.0/address-book/addresses/export");
                Assert.Equal(1, body.Count);
                Assert.True(JToken.DeepEquals(new JArray(8L, 8L, long.MaxValue), body["ids"]));
                Assert.Null(body["territory_ids"]);
            }
        }

        private static void AssertAreaRequest(ExportTransport transport, string[] ids, string filename)
        {
            var body = AssertRequest(transport, ExportPath);
            Assert.Equal(2, body.Count);
            Assert.True(JToken.DeepEquals(new JArray(ids), body["territory_ids"]));
            Assert.Equal(JTokenType.String, body["filename"].Type);
            Assert.Equal(filename, (string)body["filename"]);
            Assert.Null(body["filter"]);
            Assert.Null(body["ids"]);
        }

        private static JObject AssertRequest(ExportTransport transport, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.True(transport.CanBeCanceled);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            return JObject.Parse(transport.Body);
        }

        private sealed class ExportTransport : IDisposable
        {
            private readonly int status;
            private readonly string payload;
            private readonly string location;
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
            internal TrackingStream ResponseStream;

            internal ExportTransport(int status, string payload, string location = null,
                bool streamContent = true, string failure = null)
            {
                this.status = status;
                this.payload = payload;
                this.location = location;
                this.streamContent = streamContent;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-address-export-area-ids.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                CanBeCanceled = token.CanBeCanceled;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                MediaType = request.Content.Headers.ContentType?.MediaType;
                Charset = request.Content.Headers.ContentType?.CharSet;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload != null)
                {
                    ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = streamContent
                        ? (HttpContent)new StreamContent(ResponseStream)
                        : new StringContent(payload, Encoding.UTF8, "application/json");
                }
                if (location != null) response.Headers.TryAddWithoutValidation("Location", location);
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                ResponseStream?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly ExportTransport owner;
                internal FakeHandler(ExportTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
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
