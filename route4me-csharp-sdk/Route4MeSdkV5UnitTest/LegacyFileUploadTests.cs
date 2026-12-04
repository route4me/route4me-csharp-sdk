using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyFileUploadTests
    {
        private const string UploadPath = "/actions/upload/upload.php";
        private const string Payload = @"{
            'status':true,'upload_id':'fixture-upload','type':'csv','uploaded_url':'fixture-location',
            'encodings':{'csv':'utf-8','future':null},
            'default_map':{'address':'Address','alias':null},
            'future':{'count':9007199254740993,'enabled':false,'missing':null,
                'at':'2030-01-01T10:15:30+02:00','amount':0.1234567890123456789012345678}
        }";

        [Theory]
        [InlineData("en-US", "fixture.csv")]
        [InlineData("fr-FR", "fixture.csv")]
        [InlineData("ar-SA", "fixture.csv")]
        [InlineData("en-US", "Rapport été 日本語.xlsx")]
        [InlineData("fr-FR", "Rapport été 日本語.xlsx")]
        [InlineData("ar-SA", "Rapport été 日本語.xlsx")]
        public void SendsOneFilePartAndRetainsTheCompleteUploadObject(string cultureName, string fileName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var contents = FileBytes();
                var before = (byte[])contents.Clone();
                using (var transport = new UploadTransport(Payload))
                {
                    var result = transport.Manager.UploadFile(contents, fileName, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.True(JToken.DeepEquals(Parse(Payload), result));
                    Assert.True((bool)result["status"]);
                    Assert.Equal("fixture-upload", (string)result["upload_id"]);
                    Assert.Equal("csv", (string)result["type"]);
                    Assert.Equal("fixture-location", (string)result["uploaded_url"]);
                    Assert.IsType<JObject>(result["encodings"]);
                    Assert.IsType<JObject>(result["default_map"]);
                    Assert.Equal(9007199254740993L, (long)result["future"]["count"]);
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(JTokenType.Null, result["future"]["missing"].Type);
                    Assert.False((bool)result["future"]["enabled"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                    Assert.Null(result["data"]);
                    Assert.Equal(before, contents);
                    AssertUploadRequest(transport, contents, fileName);
                    AssertDisposed(transport);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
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
        public void RejectsMissingFilesAndNonBasenamesBeforeTransport(string invalid)
        {
            var contents = FileBytes();
            var fileName = "fixture.csv";
            switch (invalid)
            {
                case "null-file": contents = null; break;
                case "empty-file": contents = Array.Empty<byte>(); break;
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
            using (var transport = new UploadTransport("{}"))
            {
                Assert.Null(transport.Manager.UploadFile(contents, fileName, out var error));
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"status\":false}")]
        [InlineData("{\"status\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesStatusFalseNullAndEmptyResponseMeanings(string payload)
        {
            using (var transport = new UploadTransport(payload))
            {
                var bytes = FileBytes();
                var result = transport.Manager.UploadFile(bytes, "fixture.csv", out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertUploadRequest(transport, bytes, "fixture.csv");
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData(400)]
        [InlineData(403)]
        [InlineData(406)]
        [InlineData(500)]
        public void HttpErrorsAreFixedAndDisposeAllContent(int status)
        {
            using (var transport = new UploadTransport("{\"errors\":[\"fixture-key fixture.csv uploaded-content\"]}", status))
            {
                var bytes = FileBytes();
                Assert.Null(transport.Manager.UploadFile(bytes, "fixture.csv", out var error));
                Assert.Equal("File upload request failed.", error);
                AssertUploadRequest(transport, bytes, "fixture.csv");
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("{\"upload_id\":]}")]
        [InlineData("[]")]
        [InlineData("true")]
        public void InvalidJsonUsesAFixedErrorAndDisposesAllContent(string payload)
        {
            using (var transport = new UploadTransport(payload))
            {
                var bytes = FileBytes();
                Assert.Null(transport.Manager.UploadFile(bytes, "fixture.csv", out var error));
                Assert.Equal("File upload response was not a JSON object.", error);
                AssertUploadRequest(transport, bytes, "fixture.csv");
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresUseAFixedErrorAndDisposeTheFile(string failure)
        {
            using (var transport = new UploadTransport("{}", failure: failure))
            {
                var bytes = FileBytes();
                Assert.Null(transport.Manager.UploadFile(bytes, "fixture.csv", out var error));
                Assert.Equal("File upload request failed.", error);
                AssertUploadRequest(transport, bytes, "fixture.csv");
                Assert.False(transport.FileStream.CanRead);
                Assert.Null(transport.ResponseStream);
            }
        }

        [Fact]
        public void WrapsTheCallerBytesWithoutAnAdditionalSnapshot()
        {
            var bytes = FileBytes();
            using (var transport = new UploadTransport("{}"))
            {
                // The fake transport changes one byte before serialization to distinguish
                // a wrapper over the caller's array from a second snapshot of that array.
                transport.BeforeFileRead = () => bytes[0] = 0x42;
                Assert.NotNull(transport.Manager.UploadFile(bytes, "fixture.csv", out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(0x42, transport.SentBytes[0]);
                AssertUploadRequest(transport, bytes, "fixture.csv");
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%2F%3F%26")]
        public void EscapesTheApiKeyOnlyInTheQuery(string key)
        {
            using (var transport = new UploadTransport("{}", apiKey: key))
            {
                var bytes = FileBytes();
                Assert.NotNull(transport.Manager.UploadFile(bytes, "fixture.csv", out var error));
                Assert.Equal(string.Empty, error);
                AssertUploadRequest(transport, bytes, "fixture.csv", key);
                AssertDisposed(transport);
            }
        }

        [Fact]
        public void CompletesWithANonPumpingSynchronizationContext()
        {
            using (var transport = new UploadTransport("{}"))
            {
                var work = Task.Run(() =>
                {
                    SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                    try
                    {
                        var result = transport.Manager.UploadFile(FileBytes(), "fixture.csv", out var error);
                        return Tuple.Create(result, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(null); }
                });
                Assert.True(work.Wait(TimeSpan.FromSeconds(5)), "The upload must not need the caller's context.");
                Assert.NotNull(work.Result.Item1);
                Assert.Equal(string.Empty, work.Result.Item2);
                AssertDisposed(transport);
            }
        }

        [Fact]
        public void HandlesResponsesWithoutAnAttachedRequestMessage()
        {
            using (var transport = new UploadTransport("{}", attachRequest: false))
            {
                Assert.NotNull(transport.Manager.UploadFile(FileBytes(), "fixture.csv", out var error));
                Assert.Equal(string.Empty, error);
                AssertDisposed(transport);
            }
        }

        [Fact]
        public void ExistingPreviewKeepsItsBodylessQueryAndResponse()
        {
            const string payload = "{\"csv_header\":[],\"sample_csv_data\":[],\"sample_parsed_data\":[],\"address_count\":0}";
            using (var transport = new UploadTransport(payload))
            {
                var result = transport.Manager.GetFilePreview("fixture /?&=+# café", out var error);
                Assert.Equal(string.Empty, error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/actions/upload/csv-xls-preview.php", transport.Uri.AbsolutePath);
                Assert.Null(transport.Multipart);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("json", query["format"]);
                Assert.Equal("fixture /?&=+# café", query["strUploadID"]);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingTeamFileUploadKeepsItsDifferentHostAndParts()
        {
            using (var transport = new UploadTransport("{\"id\":42,\"tags\":[\"fixture-tag\"]}"))
            {
                var result = transport.V5Manager.UploadTeamFile(FileBytes(), "fixture.xlsx", "fixture-tag", out var error);
                Assert.Null(error);
                Assert.Equal(42, (int)result["id"]);
                Assert.Equal("wh.route4me.com", transport.Uri.Host);
                Assert.Equal("/modules/api/v5.0/team/files", transport.Uri.AbsolutePath);
                Assert.Equal(new[] { "upload_file", "tags" }, transport.PartNames);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Null(query["format"]);
            }
        }

        private static byte[] FileBytes() => new byte[] { 0x50, 0x4b, 0x03, 0x04, 0, 0xff };

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertUploadRequest(UploadTransport transport, byte[] bytes, string fileName,
            string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(UploadPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(2, query.Count);
            Assert.Equal(apiKey, query["api_key"]);
            Assert.Equal("json", query["format"]);
            Assert.Equal("multipart/form-data", transport.MediaType);
            Assert.False(string.IsNullOrWhiteSpace(transport.Boundary));
            Assert.Equal(new[] { "strFilename" }, transport.PartNames);
            Assert.Equal(fileName, transport.FileNameStar);
            Assert.False(string.IsNullOrEmpty(transport.FileName));
            Assert.Equal("application/octet-stream", transport.FileMediaType);
            Assert.Equal(bytes, transport.SentBytes);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertDisposed(UploadTransport transport)
        {
            Assert.False(transport.FileStream.CanRead);
            Assert.True(transport.ResponseStream.IsDisposed);
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class UploadTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly string failure;
            private readonly bool attachRequest;
            private HttpResponseMessage response;
            internal Route4MeManager Manager;
            internal Route4MeManagerV5 V5Manager;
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
            internal Action BeforeFileRead;

            internal UploadTransport(string payload, int status = 200, string failure = null,
                string apiKey = "fixture-key", bool attachRequest = true)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                this.attachRequest = attachRequest;
                Manager = new Route4MeManager(apiKey, Acquire);
                V5Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-legacy-file-upload.invalid");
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
                    Multipart = Assert.IsType<MultipartFormDataContent>(request.Content);
                    MediaType = Multipart.Headers.ContentType.MediaType;
                    Boundary = Multipart.Headers.ContentType.Parameters.Single(p => p.Name == "boundary").Value;
                    var parts = Multipart.ToArray();
                    PartNames = parts.Select(p => p.Headers.ContentDisposition.Name.Trim('"')).ToArray();
                    var file = parts[0];
                    FileName = file.Headers.ContentDisposition.FileName;
                    FileNameStar = file.Headers.ContentDisposition.FileNameStar;
                    FileMediaType = file.Headers.ContentType.MediaType;
                    BeforeFileRead?.Invoke();
                    SentBytes = await file.ReadAsByteArrayAsync().ConfigureAwait(false);
                    FileStream = await file.ReadAsStreamAsync().ConfigureAwait(false);
                }
                if (failure == "transport")
                    throw new HttpRequestException("Fixture failure containing fixture-key and fixture.csv");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StreamContent(ResponseStream),
                    RequestMessage = attachRequest ? request : null
                };
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly UploadTransport owner;
                internal FakeHandler(UploadTransport owner) { this.owner = owner; }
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
