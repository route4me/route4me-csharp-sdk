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
    public class AddressBookExportIdsTests
    {
        private const string ExportPath = "/modules/api/v5.0/address-book/addresses/export";
        private const string JobLocation = "/modules/api/v5.0/address-book/addresses/job-tracker/status/fixture-job";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsOnlyNumericIdsWithoutChangingTheInput(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var ids = new[] { long.MaxValue, 0L, -1L, 42L, 42L };
                var original = (long[])ids.Clone();
                using (var transport = new ExportTransport("queued", location: JobLocation))
                {
                    var result = transport.Manager.ExportAddressBookContactsByIds(ids, out var error);
                    Assert.Null(error);
                    Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                    Assert.Equal(JobLocation, result.Location);
                    Assert.Equal("queued", result.RawBody);
                    AssertRequest(transport, original);
                    Assert.Equal(original, ids);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("/jobs/fixture%2Fjob?marker=%2f%2B")]
        [InlineData("https://EXAMPLE.invalid:443/a/../status?marker=%2f")]
        [InlineData("urn:fixture:export")]
        public void RetainsOriginalLocationWithoutFollowingIt(string location)
        {
            using (var transport = new ExportTransport(" \r\nqueued\n ", location: location))
            {
                var result = transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal(location, result.Location);
                Assert.Equal(" \r\nqueued\n ", result.RawBody);
                AssertRequest(transport, new[] { 17L });
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("{\"status\":false}")]
        [InlineData("not a JSON response")]
        [InlineData("{")]
        public void KeepsAcceptedBodiesUnparsed(string payload)
        {
            using (var transport = new ExportTransport(payload, streamContent: false))
            {
                var result = transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Null(result.Location);
                Assert.Equal(payload, result.RawBody);
                AssertRequest(transport, new[] { 17L });
            }
        }

        [Fact]
        public void MissingContentStillReturnsTheAcknowledgment()
        {
            using (var transport = new ExportTransport(null, location: JobLocation))
            {
                var result = transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal(JobLocation, result.Location);
                Assert.Equal(string.Empty, result.RawBody);
                AssertRequest(transport, new[] { 17L });
            }
        }

        [Theory]
        [InlineData(200)]
        [InlineData(204)]
        public void PreservesOtherSuccessfulHttpStatuses(int status)
        {
            using (var transport = new ExportTransport("", status))
            {
                var result = transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, out var error);
                Assert.Null(error);
                Assert.Equal((HttpStatusCode)status, result.StatusCode);
                Assert.Null(result.Location);
                Assert.Equal(string.Empty, result.RawBody);
                AssertRequest(transport, new[] { 17L });
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RejectsNullOrEmptyIdsBeforeTransport(bool nullInput)
        {
            using (var transport = new ExportTransport(""))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByIds(
                    nullInput ? null : Array.Empty<long>(), out var error));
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
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresRetainStructuredAndRawErrorConventions(int status, bool streamContent)
        {
            var payload = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"ids\":[\"Fixture rejected\"]}}"
                : "{\"errors\":[\"Fixture failure\"]}";
            using (var transport = new ExportTransport(payload, status, JobLocation, streamContent))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["ids"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertRequest(transport, new[] { 17L });
                if (streamContent) Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new ExportTransport("", failure: failure))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport, new[] { 17L });
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Fact]
        public void DisposesRequestAndResponseWithoutChangingTheClientTimeout()
        {
            using (var transport = new ExportTransport("{}"))
            {
                Assert.NotNull(transport.Manager.ExportAddressBookContactsByIds(new[] { 17L }, out var error));
                Assert.Null(error);
                AssertRequest(transport, new[] { 17L });
                Assert.False(transport.RequestStream.CanRead);
                Assert.True(transport.ResponseStream.IsDisposed);
                Assert.True(transport.RequestToken.CanBeCanceled);
                Assert.Equal(TimeSpan.FromMinutes(7), transport.Client.Timeout);
            }
        }

        private static void AssertRequest(ExportTransport transport, long[] ids)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(ExportPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            var body = JObject.Parse(transport.Body);
            Assert.Single(body);
            var sentIds = (JArray)body["ids"];
            Assert.Equal(ids.Length, sentIds.Count);
            for (var index = 0; index < ids.Length; index++)
            {
                Assert.Equal(JTokenType.Integer, sentIds[index].Type);
                Assert.Equal(ids[index], (long)sentIds[index]);
            }
            Assert.Equal(TimeSpan.FromMinutes(7), transport.Client.Timeout);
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
                Client.Timeout = TimeSpan.FromMinutes(7);
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(Client, "offline-address-book-export.invalid");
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

            public void Dispose()
            {
                response?.Dispose();
                Client.Dispose();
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
