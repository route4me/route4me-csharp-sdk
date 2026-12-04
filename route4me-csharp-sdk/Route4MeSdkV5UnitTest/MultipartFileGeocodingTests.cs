using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class MultipartFileGeocodingTests
    {
        private const string UploadId = "fixture-upload-id";
        private const string FileName = "Rapport été 日本語.xlsx";
        private const string Path = "/actions/upload/csv-xls-geocode.php";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsOnlyThePublishedQueryAndSingleFilePart(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var contents = FileBytes();
                var before = (byte[])contents.Clone();
                var response = ResponseBytes("binary");
                using (var transport = new GeocodingTransport(response))
                {
                    var result = transport.Manager.UploadFileForGeocoding(UploadId, contents, FileName,
                        out var status, out var error);
                    Assert.Equal((HttpStatusCode?)HttpStatusCode.OK, status);
                    Assert.Equal(string.Empty, error);
                    Assert.Equal(response, result);
                    Assert.Equal(before, contents);
                    AssertRequest(transport, UploadId, contents, FileName);
                    AssertDisposed(transport);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("opaque /?&=+# café 日本語")]
        [InlineData("%2F%3F%23")]
        [InlineData("ABCdef-123")]
        [InlineData(" leading and trailing ")]
        public void EncodesTheUploadIdWithoutChangingItsValue(string uploadId)
        {
            using (var transport = new GeocodingTransport(Array.Empty<byte>()))
            {
                var bytes = FileBytes();
                Assert.Empty(transport.Manager.UploadFileForGeocoding(uploadId, bytes, FileName,
                    out var status, out var error));
                Assert.Equal((HttpStatusCode?)HttpStatusCode.OK, status);
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, uploadId, bytes, FileName);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesConfiguredKeysOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new GeocodingTransport(Array.Empty<byte>(), apiKey: apiKey))
            {
                var bytes = FileBytes();
                Assert.Empty(transport.Manager.UploadFileForGeocoding(UploadId, bytes, FileName,
                    out var status, out var error));
                Assert.Equal((HttpStatusCode?)HttpStatusCode.OK, status);
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, UploadId, bytes, FileName);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                if (string.IsNullOrEmpty(apiKey)) Assert.DoesNotContain("api_key", query.AllKeys);
                else Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            }
        }

        [Theory]
        [InlineData("null-id")]
        [InlineData("empty-id")]
        [InlineData("blank-id")]
        [InlineData("null-file")]
        [InlineData("empty-file")]
        [InlineData("null-name")]
        [InlineData("empty-name")]
        [InlineData("blank-name")]
        [InlineData("dot")]
        [InlineData("dot-dot")]
        [InlineData("slash")]
        [InlineData("backslash")]
        [InlineData("quote")]
        [InlineData("carriage-return")]
        [InlineData("line-feed")]
        public void RejectsInvalidInputsWithoutReportingAnHttpStatus(string invalid)
        {
            var uploadId = UploadId;
            var bytes = FileBytes();
            var fileName = FileName;
            switch (invalid)
            {
                case "null-id": uploadId = null; break;
                case "empty-id": uploadId = ""; break;
                case "blank-id": uploadId = " \t\r\n"; break;
                case "null-file": bytes = null; break;
                case "empty-file": bytes = Array.Empty<byte>(); break;
                case "null-name": fileName = null; break;
                case "empty-name": fileName = ""; break;
                case "blank-name": fileName = " \t"; break;
                case "dot": fileName = "."; break;
                case "dot-dot": fileName = ".."; break;
                case "slash": fileName = "folder/fixture.csv"; break;
                case "backslash": fileName = "folder\\fixture.csv"; break;
                case "quote": fileName = "fi\"xture.csv"; break;
                case "carriage-return": fileName = "fixture\r.csv"; break;
                case "line-feed": fileName = "fixture\n.csv"; break;
            }
            using (var transport = new GeocodingTransport(Array.Empty<byte>()))
            {
                Assert.Null(transport.Manager.UploadFileForGeocoding(uploadId, bytes, fileName,
                    out var status, out var error));
                Assert.Null(status);
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(200, "json")]
        [InlineData(200, "bad-json")]
        [InlineData(200, "binary")]
        [InlineData(200, "zero")]
        [InlineData(201, "text")]
        [InlineData(202, "binary")]
        [InlineData(204, "empty")]
        [InlineData(206, "binary")]
        [InlineData(302, "text")]
        [InlineData(400, "json")]
        [InlineData(403, "binary")]
        [InlineData(500, "html")]
        public void PreservesEveryResponseByteAndTheActualHttpStatus(int code, string kind)
        {
            var body = ResponseBytes(kind);
            using (var transport = new GeocodingTransport(body, code))
            {
                var bytes = FileBytes();
                var result = transport.Manager.UploadFileForGeocoding(UploadId, bytes, FileName,
                    out var status, out var error);
                Assert.Equal((HttpStatusCode?)code, status);
                Assert.NotNull(result);
                Assert.Equal(body, result);
                Assert.Equal(code >= 200 && code < 300 ? string.Empty : "File geocoding request failed.", error);
                AssertRequest(transport, UploadId, bytes, FileName);
                AssertDisposed(transport);
            }
        }

        [Fact]
        public void MissingResponseContentRemainsEmptyWithItsStatus()
        {
            using (var transport = new GeocodingTransport(null, 204))
            {
                Assert.Empty(transport.Manager.UploadFileForGeocoding(UploadId, FileBytes(), FileName,
                    out var status, out var error));
                Assert.Equal((HttpStatusCode?)HttpStatusCode.NoContent, status);
                Assert.Equal(string.Empty, error);
                Assert.False(transport.FileStream.CanRead);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresUseFixedErrorsAndNoInventedHttpStatus(string failure)
        {
            using (var transport = new GeocodingTransport(Array.Empty<byte>(), failure: failure))
            {
                var bytes = FileBytes();
                Assert.Null(transport.Manager.UploadFileForGeocoding(UploadId, bytes, FileName,
                    out var status, out var error));
                Assert.Null(status);
                Assert.Equal("File geocoding request failed.", error);
                AssertRequest(transport, UploadId, bytes, FileName);
                Assert.False(transport.FileStream.CanRead);
                Assert.Null(transport.ResponseStream);
            }
        }

        [Fact]
        public void HandlesResponsesWithoutAnAttachedRequest()
        {
            using (var transport = new GeocodingTransport(Array.Empty<byte>(), attachRequest: false))
            {
                Assert.Empty(transport.Manager.UploadFileForGeocoding(UploadId, FileBytes(), FileName,
                    out var status, out var error));
                Assert.Equal((HttpStatusCode?)HttpStatusCode.OK, status);
                Assert.Equal(string.Empty, error);
                AssertDisposed(transport);
            }
        }

        [Fact]
        public void WrapsTheCallerArrayWithoutAnAdditionalSnapshot()
        {
            var bytes = FileBytes();
            using (var transport = new GeocodingTransport(Array.Empty<byte>()))
            {
                // A transport-side mutation before serialization distinguishes wrapping from copying.
                transport.BeforeFileRead = () => bytes[0] = 0x42;
                Assert.Empty(transport.Manager.UploadFileForGeocoding(UploadId, bytes, FileName,
                    out var status, out var error));
                Assert.Equal((HttpStatusCode?)HttpStatusCode.OK, status);
                Assert.Equal(string.Empty, error);
                Assert.Equal(0x42, transport.SentBytes[0]);
                AssertRequest(transport, UploadId, bytes, FileName);
                AssertDisposed(transport);
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallersSynchronizationContext()
        {
            using (var transport = new GeocodingTransport(Array.Empty<byte>()))
            {
                var work = Task.Run(() =>
                {
                    SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                    try
                    {
                        var bytes = transport.Manager.UploadFileForGeocoding(UploadId, FileBytes(), FileName,
                            out var status, out var error);
                        return Tuple.Create(bytes, status, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(null); }
                });
                Assert.True(work.Wait(TimeSpan.FromSeconds(5)), "The request must not require the caller's context.");
                Assert.Empty(work.Result.Item1);
                Assert.Equal((HttpStatusCode?)HttpStatusCode.OK, work.Result.Item2);
                Assert.Equal(string.Empty, work.Result.Item3);
                AssertDisposed(transport);
            }
        }

        [Fact]
        public void ExistingPreviewKeepsItsBodylessGetAndJsonFormat()
        {
            const string json = "{\"csv_header\":[],\"sample_csv_data\":[],\"address_count\":0}";
            using (var transport = new GeocodingTransport(Encoding.UTF8.GetBytes(json)))
            {
                var result = transport.Manager.GetFilePreview(UploadId, out var error);
                Assert.Equal(string.Empty, error);
                Assert.True(JToken.DeepEquals(JObject.Parse(json), result));
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/actions/upload/csv-xls-preview.php", transport.Uri.AbsolutePath);
                Assert.Null(transport.Multipart);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(UploadId, query["strUploadID"]);
                Assert.Equal("json", query["format"]);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingBatchGeocodingKeepsItsFormAndEndpoint()
        {
            const string json = "{\"fixture\":\"batch-response\"}";
            using (var transport = new GeocodingTransport(Encoding.UTF8.GetBytes(json)))
            {
                var result = transport.Manager.BatchGeocoding(new GeocodingParameters
                {
                    Addresses = "Fixture address", ExportFormat = "json"
                }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(json, result);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal("/api/geocoder.php", transport.Uri.AbsolutePath);
                Assert.Null(transport.Multipart);
                Assert.Equal("application/x-www-form-urlencoded", transport.MediaType);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Single(query.AllKeys);
                Assert.Equal("fixture-key", query["api_key"]);
                var form = HttpUtility.ParseQueryString(transport.FormBody);
                Assert.Equal(2, form.Count);
                Assert.Equal("Fixture address", form["addresses"]);
                Assert.Equal("json", form["strExportFormat"]);
            }
        }

        private static byte[] FileBytes() => new byte[] { 0x50, 0x4b, 0x03, 0x04, 0, 0xff };

        private static byte[] ResponseBytes(string kind)
        {
            if (kind == "empty") return Array.Empty<byte>();
            if (kind == "zero") return new byte[] { 0 };
            if (kind == "binary") return new byte[] { 0xef, 0xbb, 0xbf, 0, 0xff, 0xc3, 0x28, 0x80, 13, 10 };
            if (kind == "json") return Encoding.UTF8.GetBytes("{\"status\":false,\"fixture-private-response\":null}");
            if (kind == "bad-json") return Encoding.UTF8.GetBytes("{\"fixture-private-response\":]}");
            if (kind == "html") return Encoding.UTF8.GetBytes("<html>fixture-private-response</html>");
            return Encoding.UTF8.GetBytes("fixture-private-response café\r\n");
        }

        private static void AssertRequest(GeocodingTransport transport, string uploadId, byte[] bytes, string fileName)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(Path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? 1 : 2, query.Count);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? null : transport.ApiKey, query["api_key"]);
            Assert.Equal(new[] { uploadId }, query.GetValues("strUploadID"));
            Assert.Null(query["format"]);
            Assert.Null(query["strFilename"]);
            Assert.Equal("multipart/form-data", transport.MediaType);
            Assert.False(string.IsNullOrWhiteSpace(transport.Boundary));
            Assert.Equal(new[] { "strFilename" }, transport.PartNames);
            Assert.Equal(fileName, transport.FileNameStar);
            Assert.False(string.IsNullOrEmpty(transport.FileName));
            Assert.Equal("application/octet-stream", transport.FileMediaType);
            Assert.Equal(bytes, transport.SentBytes);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertDisposed(GeocodingTransport transport)
        {
            Assert.False(transport.FileStream.CanRead);
            Assert.True(transport.ResponseStream.IsDisposed);
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class GeocodingTransport : IDisposable
        {
            private readonly byte[] payload;
            private readonly int status;
            private readonly string failure;
            private readonly bool attachRequest;
            private HttpResponseMessage response;
            internal readonly string ApiKey;
            internal readonly Route4MeManager Manager;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Accept;
            internal bool CanBeCanceled;
            internal MultipartFormDataContent Multipart;
            internal string MediaType;
            internal string Boundary;
            internal string[] PartNames;
            internal string FileName;
            internal string FileNameStar;
            internal string FileMediaType;
            internal byte[] SentBytes;
            internal Stream FileStream;
            internal TrackingStream ResponseStream;
            internal string FormBody;
            internal Action BeforeFileRead;

            internal GeocodingTransport(byte[] payload, int status = 200, string failure = null,
                string apiKey = "fixture-key", bool attachRequest = true)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                this.attachRequest = attachRequest;
                ApiKey = apiKey;
                Manager = new Route4MeManager(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-multipart-geocoding.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                await Task.Yield();
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                CanBeCanceled = token.CanBeCanceled;
                if (request.Content != null)
                {
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Multipart = request.Content as MultipartFormDataContent;
                    if (Multipart != null)
                    {
                        Boundary = Multipart.Headers.ContentType.Parameters.Single(p => p.Name == "boundary").Value;
                        var parts = Multipart.ToArray();
                        PartNames = parts.Select(part => part.Headers.ContentDisposition.Name.Trim('"')).ToArray();
                        var file = Assert.Single(parts);
                        FileName = file.Headers.ContentDisposition.FileName;
                        FileNameStar = file.Headers.ContentDisposition.FileNameStar;
                        FileMediaType = file.Headers.ContentType.MediaType;
                        BeforeFileRead?.Invoke();
                        SentBytes = await file.ReadAsByteArrayAsync().ConfigureAwait(false);
                        FileStream = await file.ReadAsStreamAsync().ConfigureAwait(false);
                    }
                    else FormBody = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
                if (failure == "transport")
                    throw new HttpRequestException("fixture-key fixture-upload-id fixture-private-response");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    RequestMessage = attachRequest ? request : null
                };
                if (payload != null)
                {
                    ResponseStream = new TrackingStream(payload);
                    response.Content = new StreamContent(ResponseStream);
                    // The raw API must not use this declared character set to decode/re-encode bytes.
                    response.Content.Headers.ContentType = new MediaTypeHeaderValue("text/plain")
                    {
                        CharSet = "iso-8859-1"
                    };
                }
                return response;
            }

            public void Dispose() { response?.Dispose(); Client?.Dispose(); }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly GeocodingTransport owner;
                internal FakeHandler(GeocodingTransport owner) { this.owner = owner; }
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
