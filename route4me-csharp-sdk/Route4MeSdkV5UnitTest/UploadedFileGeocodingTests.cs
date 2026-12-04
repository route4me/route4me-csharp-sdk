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
    public class UploadedFileGeocodingTests
    {
        private const string UploadId = "fixture-upload-id";
        private const string Payload = "{\"optimization_problem_id\":\"fixture-optimization\",\"address_count\":9007199254740993," +
            "\"status\":true,\"future\":{\"at\":\"2100-01-01T12:34:56+02:00\",\"amount\":0.1234567890123456789012345678," +
            "\"values\":[null,0,false,{},[]]}}";

        [Theory]
        [InlineData("en-US", false)]
        [InlineData("en-US", true)]
        [InlineData("fr-FR", false)]
        [InlineData("fr-FR", true)]
        [InlineData("ar-SA", false)]
        [InlineData("ar-SA", true)]
        public void RetainsTheCompletePublishedObjectAndUsesABodylessPost(string cultureName, bool stringContent)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new GeocodingTransport(Payload, stringContent: stringContent))
                {
                    var result = transport.Manager.GeocodeUploadedFile(UploadId, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.True(JToken.DeepEquals(Parse(Payload), result));
                    Assert.Equal("fixture-optimization", (string)result["optimization_problem_id"]);
                    Assert.Equal(9007199254740993L, (long)result["address_count"]);
                    Assert.True((bool)result["status"]);
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                    AssertGeocodingRequest(transport, UploadId);
                    Assert.False(transport.RequestStream.CanRead);
                    Assert.True(transport.RequestToken.CanBeCanceled);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("opaque /?&=+# café 日本語")]
        [InlineData("%2F%3F%23")]
        [InlineData("ABCdef-123")]
        [InlineData(" leading and trailing ")]
        public void EncodesTheUploadIdWithoutChangingItsValue(string uploadId)
        {
            using (var transport = new GeocodingTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GeocodeUploadedFile(uploadId, out var error));
                Assert.Equal(string.Empty, error);
                AssertGeocodingRequest(transport, uploadId);
            }
        }

        [Theory]
        [InlineData("key /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void ConfiguredApiKeyIsOneEncodedValueOrOmittedWhenAbsent(string apiKey)
        {
            using (var transport = new GeocodingTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.GeocodeUploadedFile(UploadId, out var error));
                Assert.Equal(string.Empty, error);
                AssertGeocodingRequest(transport, UploadId);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                if (string.IsNullOrEmpty(apiKey)) Assert.DoesNotContain("api_key", query.AllKeys);
                else Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RejectsMissingUploadIdsBeforeTransport(string uploadId)
        {
            using (var transport = new GeocodingTransport("{}"))
            {
                Assert.Null(transport.Manager.GeocodeUploadedFile(uploadId, out var error));
                Assert.Equal("An upload ID is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"optimization_problem_id\":null,\"address_count\":0,\"status\":false}")]
        [InlineData("{\"optimization_problem_id\":\"\",\"address_count\":null,\"status\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptyNullAndFalseResultsKeepTheirMeaning(string payload)
        {
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.GeocodeUploadedFile(UploadId, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertGeocodingRequest(transport, UploadId);
            }
        }

        [Theory]
        [InlineData(400, false)]
        [InlineData(400, true)]
        [InlineData(403, false)]
        [InlineData(403, true)]
        [InlineData(500, false)]
        [InlineData(500, true)]
        [InlineData(201, false)]
        [InlineData(204, false)]
        public void PreservesLegacyPostStatusHandlingWithoutExposingResponseData(int status, bool stringContent)
        {
            const string payload = "{\"Errors\":[\"fixture-key fixture-upload-id fixture-private-response\"]}";
            using (var transport = new GeocodingTransport(payload, status, stringContent))
            {
                Assert.Null(transport.Manager.GeocodeUploadedFile(UploadId, out var error));
                Assert.Equal("Uploaded file geocoding request failed.", error);
                AssertGeocodingRequest(transport, UploadId);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresReturnFixedErrorsAndReleaseRequestContent(string failure)
        {
            using (var transport = new GeocodingTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.GeocodeUploadedFile(UploadId, out var error));
                Assert.Equal("Uploaded file geocoding request failed.", error);
                AssertGeocodingRequest(transport, UploadId);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("{\"fixture-private-response\":]}")]
        [InlineData("[]")]
        [InlineData("\"fixture-private-response\"")]
        public void InvalidJsonReturnsAFixedParsingError(string payload)
        {
            using (var transport = new GeocodingTransport(payload))
            {
                Assert.Null(transport.Manager.GeocodeUploadedFile(UploadId, out var error));
                Assert.Equal("Uploaded file geocoding response was not a JSON object.", error);
                AssertGeocodingRequest(transport, UploadId);
            }
        }

        [Fact]
        public void ExistingPreviewKeepsItsGetAndJsonFormatQuery()
        {
            const string payload = "{\"csv_header\":[\"address\"],\"sample_csv_data\":[],\"address_count\":0}";
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.GetFilePreview(UploadId, out var error);
                Assert.Equal(string.Empty, error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertCommonRequest(transport);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/actions/upload/csv-xls-preview.php", transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal(UploadId, query["strUploadID"]);
                Assert.Equal("json", query["format"]);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        [Fact]
        public void ExistingBatchGeocodingKeepsItsEndpointAndFormBody()
        {
            const string payload = "{\"fixture\":\"geocoding response\"}";
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.BatchGeocoding(new GeocodingParameters
                {
                    Addresses = "Fixture address", ExportFormat = "json"
                }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(payload, result);
                AssertCommonRequest(transport);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal("/api/geocoder.php", transport.Uri.AbsolutePath);
                Assert.Equal("application/x-www-form-urlencoded", transport.MediaType);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Single(query.AllKeys);
                Assert.Equal("fixture-key", query["api_key"]);
                var form = HttpUtility.ParseQueryString(transport.Body);
                Assert.Equal(2, form.Count);
                Assert.Equal("Fixture address", form["addresses"]);
                Assert.Equal("json", form["strExportFormat"]);
            }
        }

        private static void AssertGeocodingRequest(GeocodingTransport transport, string uploadId)
        {
            AssertCommonRequest(transport);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("/actions/upload/csv-xls-geocode.php", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Body);
            Assert.Null(transport.MediaType);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? 1 : 2, query.Count);
            Assert.Contains("strUploadID", query.AllKeys);
            Assert.Equal(uploadId, query["strUploadID"]);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? null : transport.ApiKey, query["api_key"]);
            Assert.Null(query["format"]);
            Assert.Null(query["strFilename"]);
        }

        private static void AssertCommonRequest(GeocodingTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class GeocodingTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool stringContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal readonly HttpClient Client;
            internal readonly Route4MeManager Manager;
            internal readonly string ApiKey;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string MediaType;
            internal string Accept;
            internal Stream RequestStream;
            internal CancellationToken RequestToken;

            internal GeocodingTransport(string payload, int status = 200, bool stringContent = false,
                string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.status = status;
                this.stringContent = stringContent;
                this.failure = failure;
                ApiKey = apiKey;
                Client = HttpClientHolderManager.CreateHttpClient("https://api.route4me.com", new FakeHandler(this));
                Manager = new Route4MeManager(apiKey, authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(Client, "offline-uploaded-file-geocoding.invalid");
                });
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                RequestToken = token;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                }
                if (failure == "transport")
                    throw new HttpRequestException("fixture-key fixture-upload-id fixture-private-response");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = stringContent ? (HttpContent)new StringContent(payload, Encoding.UTF8, "application/json") :
                        new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return response;
            }

            public void Dispose() { response?.Dispose(); Client.Dispose(); }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly GeocodingTransport owner;
                internal FakeHandler(GeocodingTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
