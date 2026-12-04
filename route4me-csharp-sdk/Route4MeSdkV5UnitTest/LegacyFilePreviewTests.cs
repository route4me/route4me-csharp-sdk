using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyFilePreviewTests
    {
        private const string UploadId = "fixture-upload-id";
        private const string Payload = "{\"csv_header\":[\"Address\",\"Alias\"]," +
            "\"sample_csv_data\":[[\"Fixture street\",\"Café 日本語\"],[\"Other fixture\",\"\"]]," +
            "\"sample_parsed_data\":[{\"route_destination_id\":9007199254740993,\"alias\":\"Fixture\"," +
            "\"address\":\"Fixture street\",\"is_depot\":false,\"lat\":0,\"lng\":-1.23456789," +
            "\"priority\":null,\"geocodings\":[],\"custom_fields\":{\"flag\":false,\"count\":0}," +
            "\"future\":{\"at\":\"2100-01-01T12:34:56+02:00\",\"amount\":0.1234567890123456789012345678}}]," +
            "\"address_count\":9007199254740993,\"extra\":[null,false,0,{},[]]}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void PreservesThePublishedPreviewShapeAndAdditionalValues(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new PreviewTransport(Payload))
                {
                    var result = transport.Manager.GetFilePreview(UploadId, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.True(JToken.DeepEquals(Parse(Payload), result));
                    Assert.Equal(2, Assert.IsType<JArray>(result["csv_header"]).Count);
                    Assert.Equal(2, Assert.IsType<JArray>(result["sample_csv_data"]).Count);
                    Assert.Equal("Café 日本語", (string)result["sample_csv_data"][0][1]);
                    var row = Assert.Single(Assert.IsType<JArray>(result["sample_parsed_data"]));
                    Assert.Equal(9007199254740993L, (long)row["route_destination_id"]);
                    Assert.False((bool)row["is_depot"]);
                    Assert.Equal(JTokenType.Null, row["priority"].Type);
                    Assert.Equal(JTokenType.String, row["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)row["future"]["amount"]);
                    Assert.Equal(9007199254740993L, (long)result["address_count"]);
                    Assert.Null(result["data"]);
                    AssertPreviewRequest(transport, UploadId);
                    Assert.True(transport.Handler.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("opaque-upload-id")]
        [InlineData("upload /?&=+# café 日本語")]
        [InlineData("%2F%3F%23")]
        [InlineData(".")]
        public void EscapesOneUploadIdInTheCaseSensitiveQuery(string uploadId)
        {
            using (var transport = new PreviewTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetFilePreview(uploadId, out var error));
                Assert.Equal(string.Empty, error);
                AssertPreviewRequest(transport, uploadId);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RejectsMissingUploadIdsBeforeTransport(string uploadId)
        {
            using (var transport = new PreviewTransport("{}"))
            {
                Assert.Null(transport.Manager.GetFilePreview(uploadId, out var error));
                Assert.Equal("An upload ID is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.Handler.RequestCount);
            }
        }

        [Theory]
        [InlineData("{\"csv_header\":[],\"sample_csv_data\":[],\"sample_parsed_data\":[],\"address_count\":0}")]
        [InlineData("{\"csv_header\":null,\"sample_csv_data\":null,\"sample_parsed_data\":null,\"address_count\":null}")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RetainsEmptyAndNullResponseMeanings(string payload)
        {
            using (var transport = new PreviewTransport(payload))
            {
                var result = transport.Manager.GetFilePreview(UploadId, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertPreviewRequest(transport, UploadId);
                Assert.True(transport.Handler.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void ReturnsFixedErrorsWithoutRequestOrResponseValues(string failure)
        {
            var payload = failure == "malformed" ? "{\"fixture-private-response\":]" :
                failure == "array" ? "[\"fixture-private-response\"]" :
                failure == "scalar" ? "\"fixture-private-response\"" : "{\"error\":\"fixture-private-response\"}";
            using (var transport = new PreviewTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetFilePreview(UploadId, out var error));
                var parseFailure = failure == "malformed" || failure == "array" || failure == "scalar";
                Assert.Equal(parseFailure ? "Uploaded file preview response was not a JSON object." :
                    "Uploaded file preview request failed.", error);
                Assert.DoesNotContain(UploadId, error);
                Assert.DoesNotContain("fixture-key", error);
                Assert.DoesNotContain("fixture-private-response", error);
                AssertPreviewRequest(transport, UploadId);
                if (parseFailure) Assert.True(transport.Handler.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingBatchGeocodingKeepsItsPostEndpointAndFormBody()
        {
            const string payload = "{\"fixture\":\"geocoding response\"}";
            using (var transport = new PreviewTransport(payload))
            {
                var result = transport.Manager.BatchGeocoding(new GeocodingParameters
                {
                    Addresses = "Fixture address",
                    ExportFormat = "json"
                }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(payload, result);
                Assert.Equal(HttpMethod.Post, transport.Handler.Method);
                Assert.Equal("/api/geocoder.php", transport.Handler.RequestUri.AbsolutePath);
                Assert.Equal("application/x-www-form-urlencoded", transport.Handler.MediaType);
                var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                var form = HttpUtility.ParseQueryString(transport.Handler.Body);
                Assert.Equal(2, form.Count);
                Assert.Equal("Fixture address", form["addresses"]);
                Assert.Equal("json", form["strExportFormat"]);
                AssertCommonRequest(transport);
            }
        }

        private static void AssertPreviewRequest(PreviewTransport transport, string uploadId)
        {
            AssertCommonRequest(transport);
            Assert.Equal(HttpMethod.Get, transport.Handler.Method);
            Assert.Equal("/actions/upload/csv-xls-preview.php", transport.Handler.RequestUri.AbsolutePath);
            Assert.Null(transport.Handler.Body);
            Assert.Null(transport.Handler.MediaType);
            var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
            Assert.Equal(3, query.Count);
            Assert.Contains("strUploadID", query.AllKeys);
            Assert.Equal(uploadId, query["strUploadID"]);
            Assert.Equal("json", query["format"]);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private static void AssertCommonRequest(PreviewTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.Handler.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Handler.RequestUri.Fragment);
            Assert.Equal("application/json", transport.Handler.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Timeout);
        }

        private static JToken Parse(string payload)
        {
            using (var text = new StringReader(payload))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class PreviewTransport : IDisposable
        {
            private readonly HttpClient client;
            internal RecordingHandler Handler { get; }
            internal Route4MeManager Manager { get; }
            internal int AcquireCount { get; private set; }
            internal string Authority { get; private set; }
            internal TimeSpan Timeout => client.Timeout;

            internal PreviewTransport(string payload, string failure = null)
            {
                Handler = new RecordingHandler(payload, failure);
                client = HttpClientHolderManager.CreateHttpClient("https://api.route4me.com", Handler);
                Manager = new Route4MeManager("fixture-key", authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-legacy-file-preview.invalid");
                });
            }

            public void Dispose()
            {
                Handler.Response?.Dispose();
                client.Dispose();
            }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            internal int RequestCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }
            internal string Accept { get; private set; }
            internal HttpResponseMessage Response { get; private set; }
            internal TrackingStream ResponseStream { get; private set; }

            internal RecordingHandler(string payload, string failure)
            {
                this.payload = payload;
                this.failure = failure;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                }
                if (failure == "transport")
                    throw new HttpRequestException("fixture-key fixture-upload-id fixture-private-response");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                var status = failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable :
                    failure == "500" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                Response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return Response;
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed { get; private set; }
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
