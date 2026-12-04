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
    public class AddressBookExportFilenameTests
    {
        [Theory]
        [InlineData("example-addresses.csv")]
        [InlineData("")]
        [InlineData(" \t ")]
        [InlineData("Café 日本語 /?&=+#% file")]
        [InlineData("folder\\quoted\"name\r\n.tsv")]
        public void SendsTheExactFilenameOnlyInTheJsonBody(string filename)
        {
            using (var transport = new ExportTransport("queued"))
            {
                var result = transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, filename, out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal("queued", result.RawBody);
                AssertRequest(transport, new[] { 17L }, filename);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void RetainsNumericIdsOrderDuplicatesAndCallerArray(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var ids = new[] { long.MaxValue, 0L, -1L, 42L, 42L };
                var original = (long[])ids.Clone();
                using (var transport = new ExportTransport(""))
                {
                    Assert.NotNull(transport.Manager.ExportAddressBookContactsByIds(ids, "fixture.csv", out var error));
                    Assert.Null(error);
                    AssertRequest(transport, original, "fixture.csv");
                    Assert.Equal(original, ids);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("/jobs/fixture%2Fjob?marker=%2f%2B")]
        [InlineData("https://EXAMPLE.invalid:443/a/../status?marker=%2f")]
        public void PreservesTheQueuedStatusOriginalLocationAndUnparsedBody(string location)
        {
            const string payload = " \r\n{not-json\n ";
            using (var transport = new ExportTransport(payload, location: location))
            {
                var result = transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, "fixture.csv", out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal(location, result.Location);
                Assert.Equal(payload, result.RawBody);
                AssertRequest(transport, new[] { 17L }, "fixture.csv");
                Assert.True(transport.ResponseStream.IsDisposed);
                Assert.False(transport.RequestStream.CanRead);
                Assert.True(transport.RequestToken.CanBeCanceled);
            }
        }

        [Theory]
        [InlineData(200)]
        [InlineData(204)]
        public void RetainsOtherSuccessfulHttpStatuses(int status)
        {
            using (var transport = new ExportTransport("", status: status))
            {
                var result = transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, "fixture.csv", out var error);
                Assert.Null(error);
                Assert.Equal((HttpStatusCode)status, result.StatusCode);
                Assert.Null(result.Location);
                Assert.Equal("", result.RawBody);
                AssertRequest(transport, new[] { 17L }, "fixture.csv");
            }
        }

        [Fact]
        public void RejectsANullFilenameBeforeTransport()
        {
            using (var transport = new ExportTransport(""))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("filename", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RetainsTheNonemptyIdsRequirement(bool nullIds)
        {
            using (var transport = new ExportTransport(""))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByIds(
                    nullIds ? null : Array.Empty<long>(), "fixture.csv", out var error));
                Assert.False(error.Status);
                Assert.Contains("nonempty array of address IDs", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(404, true)]
        [InlineData(404, false)]
        [InlineData(406, true)]
        [InlineData(406, false)]
        public void RetainsStructuredAndRawHttpErrors(int status, bool streamContent)
        {
            var payload = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"filename\":[\"Fixture rejected\"]}}"
                : "{\"errors\":[\"Fixture failure\"]}";
            using (var transport = new ExportTransport(payload, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, "fixture.csv", out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["filename"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertRequest(transport, new[] { 17L }, "fixture.csv");
                Assert.False(transport.RequestStream.CanRead);
                if (streamContent) Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void RetainsTransportErrorsAndReleasesRequestContent(string failure)
        {
            using (var transport = new ExportTransport("", failure: failure))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, "fixture.csv", out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport, new[] { 17L }, "fixture.csv");
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Fact]
        public void OriginalOverloadStillSendsOnlyIds()
        {
            using (var transport = new ExportTransport("queued"))
            {
                Assert.NotNull(transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, out var error));
                Assert.Null(error);
                AssertRequest(transport, new[] { 17L }, null);
            }
        }

        [Fact]
        public void MissingResponseContentStillReturnsTheAcknowledgment()
        {
            using (var transport = new ExportTransport(null, location: "/jobs/fixture"))
            {
                var result = transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, "fixture.csv", out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal("/jobs/fixture", result.Location);
                Assert.Equal("", result.RawBody);
                AssertRequest(transport, new[] { 17L }, "fixture.csv");
            }
        }

        private static void AssertRequest(ExportTransport transport, long[] ids, string filename)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-book/addresses/export", transport.Uri.AbsolutePath);
            Assert.Equal("", transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Null(query["filename"]);
            Assert.Null(query["extension"]);
            var body = JObject.Parse(transport.Body);
            Assert.Equal(filename == null ? 1 : 2, body.Count);
            if (filename == null) Assert.Null(body["filename"]);
            else
            {
                Assert.Equal(JTokenType.String, body["filename"].Type);
                Assert.Equal(filename, (string)body["filename"]);
            }
            var actualIds = (JArray)body["ids"];
            Assert.Equal(ids.Length, actualIds.Count);
            for (var index = 0; index < ids.Length; index++)
            {
                Assert.Equal(JTokenType.Integer, actualIds[index].Type);
                Assert.Equal(ids[index], (long)actualIds[index]);
            }
        }

        private sealed class ExportTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly string location;
            private readonly bool streamContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal readonly HttpClient Client;
            internal readonly Route4MeManagerV5 Manager;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string Accept;
            internal string MediaType;
            internal string Charset;
            internal Stream RequestStream;
            internal TrackingStream ResponseStream;
            internal CancellationToken RequestToken;

            internal ExportTransport(string payload, int status = 202, string location = null,
                bool streamContent = true, string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.location = location;
                this.streamContent = streamContent;
                this.failure = failure;
                Client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", new FakeHandler(this));
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(Client, "offline-export-filename.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                Accept = request.Headers.Accept.ToString();
                MediaType = request.Content.Headers.ContentType?.MediaType;
                Charset = request.Content.Headers.ContentType?.CharSet;
                RequestToken = token;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload == null) response.Content = null;
                else if (streamContent)
                {
                    ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
                }
                else response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                if (location != null) response.Headers.TryAddWithoutValidation("Location", location);
                return response;
            }

            public void Dispose() { response?.Dispose(); Client.Dispose(); }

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
