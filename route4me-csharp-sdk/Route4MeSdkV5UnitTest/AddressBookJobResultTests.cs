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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookJobResultTests
    {
        private const string JobId = "fixture-job";
        private const string ResultPath = "/modules/api/v5.0/address-book/addresses/job-tracker/result/";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReadsThePublishedBareStatusObject(bool status)
        {
            using (var transport = new JobTransport(status ? "{\"status\":true}" : "{\"status\":false}"))
            {
                var result = transport.Manager.GetAddressBookJobResult(JobId, out var error);
                Assert.Null(error);
                Assert.Single(result);
                Assert.Equal(status, (bool)result["status"]);
                AssertRequest(transport);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void RetainsCompleteMetadataAndOriginalValueTypes(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "{\"status\":false,\"count\":9007199254740993," +
                    "\"created_at\":\"2030-01-01T10:15:30+02:00\",\"future\":{\"enabled\":false," +
                    "\"ratio\":0.1234567890123456789012345678,\"values\":[null,0,{},[]]},\"nullable\":null}";
                using (var transport = new JobTransport(payload))
                {
                    var result = transport.Manager.GetAddressBookJobResult(JobId, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                    Assert.False((bool)result["status"]);
                    Assert.Equal(9007199254740993L, (long)result["count"]);
                    Assert.Equal(JTokenType.String, result["created_at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["ratio"]);
                    Assert.Equal(JTokenType.Null, result["nullable"].Type);
                    AssertRequest(transport);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("fixture-job")]
        [InlineData("job /?#+ café 日本語")]
        [InlineData("%2e%2e")]
        public void ReplacesThePlaceholderWithOneEscapedSegment(string jobId)
        {
            using (var transport = new JobTransport("{\"status\":true}"))
            {
                Assert.NotNull(transport.Manager.GetAddressBookJobResult(jobId, out var error));
                Assert.Null(error);
                AssertRequest(transport, jobId);
                Assert.DoesNotContain("/", transport.Uri.AbsolutePath.Substring(ResultPath.Length));
                Assert.Equal(jobId, Uri.UnescapeDataString(transport.Uri.AbsolutePath.Substring(ResultPath.Length)));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentIdsBeforeTransport(string jobId)
        {
            using (var transport = new JobTransport("{}"))
            {
                Assert.Null(transport.Manager.GetAddressBookJobResult(jobId, out var error));
                Assert.False(error.Status);
                Assert.Contains("job ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptyAndNullResponsesDoNotInventAStatus(string payload)
        {
            using (var transport = new JobTransport(payload))
            {
                var result = transport.Manager.GetAddressBookJobResult(JobId, out var error);
                Assert.Null(error);
                if (payload == "{}")
                {
                    Assert.Empty(result);
                    Assert.Null(result["status"]);
                }
                else Assert.Null(result);
                AssertRequest(transport);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("{\"broken\":]}")]
        [InlineData("[]")]
        [InlineData("false")]
        public void InvalidJsonUsesTheExistingErrorShape(string payload)
        {
            using (var transport = new JobTransport(payload))
            {
                Assert.Null(transport.Manager.GetAddressBookJobResult(JobId, out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertRequest(transport);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void FailuresKeepTheExistingGetErrorConvention(string failure)
        {
            using (var transport = new JobTransport("{\"errors\":[\"Fixture job failure\"]}", failure))
            {
                Assert.Null(transport.Manager.GetAddressBookJobResult(JobId, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                else if (failure != "canceled") Assert.Contains(failure, message);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExistingDepotLookupKeepsItsArrayAndEndpoint()
        {
            using (var transport = new JobTransport("[]"))
            {
                Assert.Empty(transport.Manager.GetDepotsFromAddressBook(out var error));
                Assert.Null(error);
                AssertWireRequest(transport, "/modules/api/v5.0/address-book/addresses/depots");
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingJobConstantsRemainDistinctAndUnchanged()
        {
            Assert.Equal("https://wh.route4me.com/modules/api/v5.0/address-book/addresses/job-tracker/result/{job_id}",
                R4MEInfrastructureSettingsV5.ContactsGetAsyncJobResult);
            Assert.Equal("https://wh.route4me.com/modules/api/v5.0/address-book/addresses/job-tracker/status/{job_id}",
                R4MEInfrastructureSettingsV5.ContactsGetAsyncJobStatus);
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            }) return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(JobTransport transport, string jobId = JobId) =>
            AssertWireRequest(transport, ResultPath + Uri.EscapeDataString(jobId));

        private static void AssertWireRequest(JobTransport transport, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.Equal("application/json", transport.Accept);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Null(query["job_id"]);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private sealed class JobTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal HttpClient Client { get; }
            internal TrackingStream ResponseStream;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal string Accept;

            internal JobTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", new FakeHandler(this));
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(Client, "offline-address-book-job-result.invalid");
            }

            private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable :
                    failure == "500" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK)
                {
                    Content = new StreamContent(ResponseStream)
                };
                return Task.FromResult(response);
            }

            public void Dispose()
            {
                response?.Dispose();
                Client.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly JobTransport owner;
                internal FakeHandler(JobTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request);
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
