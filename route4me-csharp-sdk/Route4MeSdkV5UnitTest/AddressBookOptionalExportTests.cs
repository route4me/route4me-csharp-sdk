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
    public class AddressBookOptionalExportTests
    {
        [Theory]
        [InlineData("omitted", null, "{}")]
        [InlineData("omitted", "optional.csv", "{\"filename\":\"optional.csv\"}")]
        [InlineData("empty", null, "{\"ids\":[]}")]
        [InlineData("empty", "", "{\"ids\":[],\"filename\":\"\"}")]
        [InlineData("values", "addresses – 東京.csv",
            "{\"ids\":[9007199254740993,-1,9007199254740993],\"filename\":\"addresses – 東京.csv\"}")]
        public void SendsTheSuppliedOptionsWithoutChangingOmissionOrOrder(string kind, string filename, string expected)
        {
            var values = new[] { 9007199254740993L, -1L, 9007199254740993L };
            var ids = kind == "omitted" ? null : kind == "empty" ? Array.Empty<long>() : values;
            using (var transport = new ExportTransport())
            {
                var response = transport.Manager.ExportAddressBookContacts(ids, filename, out var error);

                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
                Assert.Equal("/fixture/status/42", response.Location);
                AssertRequest(transport, expected);
                Assert.Equal(new[] { 9007199254740993L, -1L, 9007199254740993L }, values);
            }
        }

        [Theory]
        [InlineData(200, "{\"status\":true}", null)]
        [InlineData(201, "fixture-response", "/fixture/created")]
        [InlineData(202, "", "/fixture/wait?next=%2Ftest")]
        [InlineData(204, "", null)]
        public void RetainsTheReturnedStatusLocationAndBody(int status, string body, string location)
        {
            using (var transport = new ExportTransport(status, body, location))
            {
                var response = transport.Manager.ExportAddressBookContacts(null, null, out var error);

                Assert.Null(error);
                Assert.Equal((HttpStatusCode)status, response.StatusCode);
                Assert.Equal(location, response.Location);
                Assert.Equal(body, response.RawBody);
                AssertRequest(transport, "{}");
            }
        }

        [Theory]
        [InlineData(404)]
        [InlineData(406)]
        [InlineData(500)]
        [InlineData(0)]
        public void ReportsHttpAndTransportFailures(int status)
        {
            using (var transport = new ExportTransport(status, "{}"))
            {
                var result = transport.Manager.ExportAddressBookContacts(null, "test.csv", out var error);

                Assert.Null(result);
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertRequest(transport, "{\"filename\":\"test.csv\"}");
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void ExistingIdOverloadsStillRejectMissingIds(bool withFilename, bool empty)
        {
            using (var transport = new ExportTransport())
            {
                var ids = empty ? Array.Empty<long>() : null;
                Route4MeSDK.DataTypes.V5.ResultResponse error;
                var response = withFilename
                    ? transport.Manager.ExportAddressBookContactsByIds(ids, "fixture.csv", out error)
                    : transport.Manager.ExportAddressBookContactsByIds(ids, out error);

                Assert.Null(response);
                Assert.NotNull(error);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData(false, "{\"ids\":[9,3,9]}")]
        [InlineData(true, "{\"ids\":[9,3,9],\"filename\":\"fixture.csv\"}")]
        public void ExistingIdOverloadsStillSendTheirOriginalPayload(bool withFilename, string expected)
        {
            using (var transport = new ExportTransport())
            {
                var ids = new[] { 9L, 3L, 9L };
                var response = withFilename
                    ? transport.Manager.ExportAddressBookContactsByIds(ids, "fixture.csv", out _)
                    : transport.Manager.ExportAddressBookContactsByIds(ids, out _);

                Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
                AssertRequest(transport, expected);
            }
        }

        private static void AssertRequest(ExportTransport transport, string expected)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("wh.route4me.com", transport.Uri.Host);
            Assert.Equal("/modules/api/v5.0/address-book/addresses/export", transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.True(JToken.DeepEquals(JToken.Parse(expected), JToken.Parse(transport.Body)));
        }

        private sealed class ExportTransport : HttpMessageHandler
        {
            private readonly int status;
            private readonly string payload;
            private readonly string location;
            private readonly HttpClient client;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }

            internal ExportTransport(int status = 202, string payload = "", string location = "/fixture/status/42")
            {
                this.status = status;
                this.payload = payload;
                this.location = location;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline-address-book-optional-export.invalid"));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                MediaType = request.Content?.Headers.ContentType?.MediaType;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (status == 0) throw new HttpRequestException("Fixture transport failure.");

                var response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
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
