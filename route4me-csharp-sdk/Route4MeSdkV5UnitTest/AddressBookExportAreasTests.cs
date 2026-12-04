using System;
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
    public class AddressBookExportAreasTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SendsOnlyTheOriginalAreaFilterAndReturnsTheQueuedAcknowledgment(bool stream)
        {
            const string location = "/modules/api/v5.0/address-book/addresses/job-tracker/status/export%2Fjob";
            const string body = " {\"queued\": true, \"future\": 0}\r\n";
            using (var transport = new ExportTransport(HttpStatusCode.Accepted, body, location, stream))
            {
                var filter = CreateFilter();
                var expected = filter.DeepClone();
                var queued = transport.Manager.ExportAddressBookContactsByAreas(filter, out var error);

                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
                Assert.Equal(location, queued.Location);
                Assert.Equal(body, queued.RawBody);
                Assert.Null(filter.Parent);
                Assert.True(JToken.DeepEquals(expected, filter));
                Assert.True(JToken.DeepEquals(expected, Assert.IsType<JObject>(AssertRequest(transport,
                    "/modules/api/v5.0/address-book/addresses/export-by-areas")["filter"])));
                Assert.Equal(1, JObject.Parse(transport.Body).Count);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{\"selected_areas\":null}")]
        [InlineData("{\"selected_areas\":\"circle\"}")]
        [InlineData("{\"selected_areas\":[]}")]
        public void RejectsFiltersWithoutSelectedAreas(string json)
        {
            using (var transport = new ExportTransport(HttpStatusCode.Accepted, null))
            {
                var filter = json == null ? null : JObject.Parse(json);
                Assert.Null(transport.Manager.ExportAddressBookContactsByAreas(filter, out var error));
                Assert.Contains("selected_areas", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData(" \r\n")]
        public void PreservesAnEmptyAcknowledgmentWithoutInventingALocation(string body)
        {
            using (var transport = new ExportTransport(HttpStatusCode.Accepted, body))
            {
                var queued = transport.Manager.ExportAddressBookContactsByAreas(CreateFilter(), out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
                Assert.Null(queued.Location);
                Assert.Equal(body ?? string.Empty, queued.RawBody);
                AssertRequest(transport, "/modules/api/v5.0/address-book/addresses/export-by-areas");
            }
        }

        [Theory]
        [InlineData(404)]
        [InlineData(406)]
        [InlineData(500)]
        public void ReportsHttpFailuresAsErrors(int status)
        {
            using (var transport = new ExportTransport((HttpStatusCode)status, "{}"))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByAreas(CreateFilter(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertRequest(transport, "/modules/api/v5.0/address-book/addresses/export-by-areas");
            }
        }

        [Fact]
        public void ReportsCancellationThroughTheExistingPostTransport()
        {
            using (var transport = new ExportTransport(HttpStatusCode.Accepted, null, canceled: true))
            {
                Assert.Null(transport.Manager.ExportAddressBookContactsByAreas(CreateFilter(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertRequest(transport, "/modules/api/v5.0/address-book/addresses/export-by-areas");
            }
        }

        [Fact]
        public void ExistingIdExportRetainsItsOriginalEndpointAndBody()
        {
            using (var transport = new ExportTransport(HttpStatusCode.Accepted, "{}"))
            {
                Assert.NotNull(transport.Manager.ExportAddressBookContactsByIds(new[] { 8L, 8L, 12L }, out var error));
                Assert.Null(error);
                var body = AssertRequest(transport, "/modules/api/v5.0/address-book/addresses/export");
                Assert.Equal(1, body.Count);
                Assert.True(JToken.DeepEquals(JArray.Parse("[8,8,12]"), body["ids"]));
            }
        }

        private static JObject CreateFilter()
        {
            return JObject.Parse("{\"selected_areas\":[{\"type\":\"circle\",\"value\":{\"center\":{\"lat\":37.25," +
                "\"lng\":-122.5},\"distance\":250}}],\"query\":null,\"filename\":\"fixture\",\"future\":false}");
        }

        private static JObject AssertRequest(ExportTransport transport, string path)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("wh.route4me.com", transport.Uri.Host);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("application/json", transport.ContentType);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            return JObject.Parse(transport.Body);
        }

        private sealed class ExportTransport : HttpMessageHandler
        {
            private readonly HttpStatusCode status;
            private readonly string body;
            private readonly string location;
            private readonly bool stream;
            private readonly bool canceled;
            private readonly HttpClient client;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string ContentType { get; private set; }
            internal string Body { get; private set; }

            internal ExportTransport(HttpStatusCode status, string body, string location = null,
                bool stream = false, bool canceled = false)
            {
                this.status = status;
                this.body = body;
                this.location = location;
                this.stream = stream;
                this.canceled = canceled;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline-address-export-areas.invalid"));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (canceled)
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);

                var response = new HttpResponseMessage(status);
                if (body != null)
                    response.Content = stream
                        ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
                        : new StringContent(body, Encoding.UTF8, "application/json");
                if (location != null) response.Headers.TryAddWithoutValidation("Location", location);
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
