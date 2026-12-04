using System;
using System.IO;
using System.Linq;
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
    public class TeamFileUploadTests
    {
        private static readonly byte[] WorkbookBytes = { 0x50, 0x4b, 0x03, 0x04, 0, 0xff };
        private const string UploadTag = "fixture-tag-é";

        [Theory]
        [InlineData("upload.xlsx")]
        [InlineData("Rapport été.xlsx")]
        public void SendsTheFileAndTagAndReturnsTheFullUploadRecord(string fileName)
        {
            const string payload = "{\"id\":9007199254740993,\"name\":\"Fixture workbook\"," +
                "\"started_at\":\"2026-12-04T10:15:30+02:00\",\"finished_at\":null," +
                "\"is_finished\":false,\"is_failed\":null,\"error\":null,\"tags\":[\"fixture-tag\"]," +
                "\"additional\":{\"amount\":0.1234567890123456789012345678}}";
            using (var transport = new UploadTransport(payload))
            {
                var upload = transport.Manager.UploadTeamFile(WorkbookBytes, fileName, UploadTag, out var error);

                Assert.Null(error);
                Assert.Equal(9007199254740993L, (long)upload["id"]);
                Assert.Equal("Fixture workbook", (string)upload["name"]);
                Assert.Equal(JTokenType.String, upload["started_at"].Type);
                Assert.Equal("2026-12-04T10:15:30+02:00", (string)upload["started_at"]);
                Assert.Equal(JTokenType.Null, upload["finished_at"].Type);
                Assert.Equal(JTokenType.Null, upload["is_failed"].Type);
                Assert.False((bool)upload["is_finished"]);
                Assert.Single((JArray)upload["tags"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)upload["additional"]["amount"]);
                AssertUploadRequest(transport, fileName);
            }
        }

        [Theory]
        [InlineData("null-file")]
        [InlineData("empty-file")]
        [InlineData("blank-name")]
        [InlineData("forward-slash")]
        [InlineData("backslash")]
        [InlineData("line-break")]
        [InlineData("quote")]
        [InlineData("blank-tag")]
        public void RejectsInvalidInputsWithoutIssuingARequest(string invalid)
        {
            var bytes = WorkbookBytes;
            var name = "upload.xlsx";
            var tag = UploadTag;
            switch (invalid)
            {
                case "null-file": bytes = null; break;
                case "empty-file": bytes = Array.Empty<byte>(); break;
                case "blank-name": name = " "; break;
                case "forward-slash": name = "one/upload.xlsx"; break;
                case "backslash": name = "one\\upload.xlsx"; break;
                case "line-break": name = "upload\r\n.xlsx"; break;
                case "quote": name = "up\"load.xlsx"; break;
                case "blank-tag": tag = "\t"; break;
            }

            using (var transport = new UploadTransport("{}"))
            {
                Assert.Null(transport.Manager.UploadTeamFile(bytes, name, tag, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void KeepsTheExistingEmptyAndNullBodyConvention(string payload)
        {
            using (var transport = new UploadTransport(payload))
            {
                Assert.Null(transport.Manager.UploadTeamFile(WorkbookBytes, "upload.xlsx", UploadTag, out var error));
                Assert.Null(error);
                AssertUploadRequest(transport, "upload.xlsx");
            }
        }

        [Theory]
        [InlineData(404, "{}")]
        [InlineData(406, "{}")]
        [InlineData(500, "{}")]
        [InlineData(200, "{\"bad\": ]}")]
        [InlineData(200, "[]")]
        [InlineData(0, "{}")]
        [InlineData(-1, "{}")]
        public void ReportsHttpTransportCancellationAndJsonFailures(int statusCode, string payload)
        {
            using (var transport = new UploadTransport(payload, statusCode))
            {
                Assert.Null(transport.Manager.UploadTeamFile(WorkbookBytes, "upload.xlsx", UploadTag, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertUploadRequest(transport, "upload.xlsx");
            }
        }

        private static void AssertUploadRequest(UploadTransport transport, string fileName)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("wh.route4me.com", transport.Uri.Host);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("/modules/api/v5.0/team/files", transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("multipart/form-data", transport.MediaType);
            Assert.False(string.IsNullOrEmpty(transport.Boundary));
            Assert.Equal(2, transport.PartCount);
            Assert.Equal(fileName, transport.FileName);
            Assert.Equal("application/octet-stream", transport.FileMediaType);
            Assert.Equal(WorkbookBytes, transport.FileBytes);
            Assert.Equal(UploadTag, transport.Tag);
        }

        private sealed class UploadTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int statusCode;
            private readonly HttpClient client;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string MediaType { get; private set; }
            internal string Boundary { get; private set; }
            internal int PartCount { get; private set; }
            internal string FileName { get; private set; }
            internal string FileMediaType { get; private set; }
            internal byte[] FileBytes { get; private set; }
            internal string Tag { get; private set; }

            internal UploadTransport(string payload, int statusCode = 200)
            {
                this.payload = payload;
                this.statusCode = statusCode;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline-team-file-upload.invalid"));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                MediaType = request.Content?.Headers.ContentType?.MediaType;
                Boundary = request.Content?.Headers.ContentType?.Parameters.FirstOrDefault(p => p.Name == "boundary")?.Value;
                if (request.Content is MultipartFormDataContent multipart)
                {
                    foreach (var part in multipart)
                    {
                        PartCount++;
                        var disposition = part.Headers.ContentDisposition;
                        switch (disposition?.Name?.Trim('"'))
                        {
                            case "upload_file":
                                FileName = (disposition.FileNameStar ?? disposition.FileName)?.Trim('"');
                                FileMediaType = part.Headers.ContentType?.MediaType;
                                FileBytes = await part.ReadAsByteArrayAsync().ConfigureAwait(false);
                                break;
                            case "tags":
                                Tag = await part.ReadAsStringAsync().ConfigureAwait(false);
                                break;
                        }
                    }
                }

                if (statusCode == 0) throw new HttpRequestException("Fixture transport exception.");
                if (statusCode == -1)
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);

                return new HttpResponseMessage((HttpStatusCode)statusCode)
                {
                    Content = statusCode == 200
                        ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                        : new StringContent(payload, Encoding.UTF8, "application/json")
                };
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
