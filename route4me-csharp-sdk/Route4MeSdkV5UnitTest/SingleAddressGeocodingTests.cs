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
    public class SingleAddressGeocodingTests
    {
        private const string Address = "Fixture address";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void RetainsDetailedRowsCoordinatesAndAdditionalValues(string cultureName)
        {
            const string payload = "[{\"key\":\"fixture-key-field\",\"name\":\"Fixture café 日本語\"," +
                "\"bbox\":[0,-180,90,180],\"lat\":0,\"lng\":-0.1234567890123456789012345678," +
                "\"confidence\":\"fixture-confidence\",\"type\":\"fixture-type\",\"postalCode\":\"00123\"," +
                "\"countryRegion\":\"fixture-country\",\"coordinates\":{\"lat\":0,\"lng\":0}," +
                "\"curbside_coordinates\":{\"lat\":0.125,\"lng\":-0.25},\"rooftop_coordinates\":null," +
                "\"future\":{\"timestamp\":\"2100-01-01T10:15:30+02:00\",\"id\":9007199254740993," +
                "\"values\":[false,0,null,{},[]]}},{\"name\":\"Second fixture\",\"lat\":null,\"lng\":null}]";
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new GeocodingTransport(payload))
                {
                    var result = transport.Manager.GeocodeAddressDetailed(Address, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.Equal(2, result.Count);
                    Assert.True(JToken.DeepEquals(Parse(payload), result));
                    Assert.Equal(-0.1234567890123456789012345678m, (decimal)result[0]["lng"]);
                    Assert.Equal(0, (int)result[0]["lat"]);
                    Assert.Equal("00123", (string)result[0]["postalCode"]);
                    Assert.Equal(9007199254740993L, (long)result[0]["future"]["id"]);
                    Assert.Equal(JTokenType.String, result[0]["future"]["timestamp"].Type);
                    Assert.Equal(JTokenType.Null, result[0]["rooftop_coordinates"].Type);
                    Assert.Equal(JTokenType.Null, result[1]["lat"].Type);
                    AssertRequest(transport, Address);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("Fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("  Fixture address  ")]
        public void EncodesAddressTextOnceWithoutTrimming(string address)
        {
            using (var transport = new GeocodingTransport("[]"))
            {
                Assert.Empty(transport.Manager.GeocodeAddressDetailed(address, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, address);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("\t")]
        [InlineData("\r\n")]
        public void MissingAddressFailsBeforeTransport(string address)
        {
            using (var transport = new GeocodingTransport("[]"))
            {
                Assert.Null(transport.Manager.GeocodeAddressDetailed(address, out var error));
                Assert.Equal("An address is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheApiKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new GeocodingTransport("[]", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.GeocodeAddressDetailed(Address, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, Address, apiKey);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("[null,{}]")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void KeepsEmptyNullAndRawArrayResponseMeanings(string payload)
        {
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.GeocodeAddressDetailed(Address, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertRequest(transport, Address);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("400")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("object")]
        [InlineData("scalar")]
        public void FailuresReturnFixedErrorsWithoutQueryOrResponseValues(string failure)
        {
            var payload = failure == "object" ? "{\"name\":\"fixture-private-response\"}" :
                failure == "scalar" ? "\"fixture-private-response\"" : "[{\"fixture-private-response\":]}";
            using (var transport = new GeocodingTransport(payload, failure: failure))
            {
                Assert.Null(transport.Manager.GeocodeAddressDetailed(Address, out var error));
                var parseFailure = failure == "malformed" || failure == "object" || failure == "scalar";
                Assert.Equal(parseFailure ? "Single-address geocoding response was not a JSON array." :
                    "Single-address geocoding request failed.", error);
                Assert.DoesNotContain(Address, error);
                Assert.DoesNotContain("fixture-key", error);
                Assert.DoesNotContain("fixture-private-response", error);
                AssertRequest(transport, Address);
                if (parseFailure) Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("xml", "<results />")]
        [InlineData("json", "{\"results\":[]}")]
        public void ExistingGeocodingKeepsItsPluralQueryAndTextResponse(string format, string payload)
        {
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.Geocoding(new GeocodingParameters
                {
                    Addresses = Address,
                    ExportFormat = format
                }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(payload, result);
                AssertCommon(transport);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api/geocoder.php", transport.Uri.AbsolutePath);
                Assert.False(transport.HasContent);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal(Address, query["addresses"]);
                Assert.Equal(format, query["format"]);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Null(query["detailed"]);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingBatchGeocodingKeepsItsPostAndFormBody()
        {
            const string payload = "{\"results\":[]}";
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.BatchGeocoding(new GeocodingParameters
                {
                    Addresses = Address,
                    ExportFormat = "json"
                }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(payload, result);
                AssertCommon(transport);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal("/api/geocoder.php", transport.Uri.AbsolutePath);
                Assert.Equal("application/x-www-form-urlencoded", transport.MediaType);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                var body = HttpUtility.ParseQueryString(transport.Body);
                Assert.Equal(2, body.Count);
                Assert.Equal(Address, body["addresses"]);
                Assert.Equal("json", body["strExportFormat"]);
            }
        }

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

        private static void AssertRequest(GeocodingTransport transport, string address, string apiKey = "fixture-key")
        {
            AssertCommon(transport);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/api/address.php", transport.Uri.AbsolutePath);
            Assert.False(transport.HasContent);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 3 : 4, query.Count);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? null : apiKey, query["api_key"]);
            if (!string.IsNullOrEmpty(apiKey)) Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            Assert.Equal(new[] { address }, query.GetValues("address"));
            Assert.Equal(new[] { "json" }, query.GetValues("format"));
            Assert.Equal(new[] { "true" }, query.GetValues("detailed"));
            Assert.Null(query["addresses"]);
            Assert.Null(query["strExportFormat"]);
        }

        private static void AssertCommon(GeocodingTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private sealed class GeocodingTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManager Manager;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Accept;
            internal bool HasContent;
            internal string MediaType;
            internal string Body;
            internal TrackingStream ResponseStream;

            internal GeocodingTransport(string payload, string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManager(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-single-address-geocoding.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                HasContent = request.Content != null;
                if (HasContent)
                {
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
                if (failure == "transport")
                    throw new HttpRequestException("fixture-key Fixture address fixture-private-response");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                var status = int.TryParse(failure, out var code) ? (HttpStatusCode)code : HttpStatusCode.OK;
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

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
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            internal bool IsDisposed;
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
