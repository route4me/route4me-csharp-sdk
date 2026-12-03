using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBarcodeExamplesTests
    {
        private const string RouteId = "00000000000000000000000000000001";

        [Theory]
        [InlineData("true")]
        [InlineData("\"true\"")]
        public void FirstPageReturnsScanFieldsAndCursorWithEitherStatusRepresentation(string statusJson)
        {
            var payload = "{\"status\":" + statusJson + ",\"data\":[{" +
                "\"route_id\":\"" + RouteId + "\",\"route_destination_id\":42," +
                "\"barcode\":\"BOX + café / 123\",\"scan_type\":\"QR-code\"," +
                "\"scanned_at\":\"2026-12-03 10:15:30\"},null],\"next_page_cursor\":\"next+/=\"}";
            using (var transport = new BarcodeTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAddressBarcodes(Parameters(), out var error);

                Assert.Null(error);
                Assert.Equal("true", response.Status);
                Assert.Equal("next+/=", response.NextPageData);
                Assert.Equal(2, response.Data.Length);
                var scan = response.Data[0];
                Assert.Equal(RouteId, scan.RouteId);
                Assert.Equal(42, scan.RouteDestinationId);
                Assert.Equal("BOX + café / 123", scan.Barcode);
                Assert.Equal("QR-code", scan.ScanType);
                Assert.Equal("2026-12-03 10:15:30", scan.ScannedAt);
                Assert.Null(response.Data[1]);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void NextPageSendsTheReturnedCursorAsOneQueryValue()
        {
            const string cursor = "next +/=?&api_key=other%#日本語";
            using (var transport = new BarcodeTransport("{\"status\":true,\"data\":[],\"next_page_cursor\":null}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAddressBarcodes(Parameters(cursor), out var error);

                Assert.Null(error);
                Assert.Equal("true", response.Status);
                Assert.Empty(response.Data);
                Assert.Null(response.NextPageData);
                AssertRequest(transport, cursor);
                Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            }
        }

        [Theory]
        [InlineData("{\"status\":true,\"data\":[]}")]
        [InlineData("{\"status\":true,\"data\":null}")]
        [InlineData("null")]
        public void EmptyAndNullResponsesRemainAvailableToTheExample(string payload)
        {
            using (var transport = new BarcodeTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAddressBarcodes(Parameters(), out var error);

                Assert.Null(error);
                if (payload == "null") Assert.Null(response);
                else
                {
                    Assert.Equal("true", response.Status);
                    Assert.Null(response.NextPageData);
                    if (payload.Contains("[]")) Assert.Empty(response.Data);
                    else Assert.Null(response.Data);
                }
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        public void RequestFailuresReturnTheExistingErrorResponse(string failure)
        {
            using (var transport = new BarcodeTransport("{}", failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBarcodes(Parameters(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.Contains(failure == "http" ? "406" : "Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        private static GetAddressBarcodesParameters Parameters(string cursor = null)
        {
            return new GetAddressBarcodesParameters
            {
                RouteId = RouteId, RouteDestinationId = 42, Limit = 10, Cursor = cursor
            };
        }

        private static void AssertRequest(BarcodeTransport transport, string cursor = null)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-barcodes", transport.RequestUri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            Assert.Equal(cursor == null ? 4 : 5, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(RouteId, query["route_id"]);
            Assert.Equal("42", query["route_destination_id"]);
            Assert.Equal("10", query["limit"]);
            Assert.Equal(cursor, query["cursor"]);
            if (cursor != null) Assert.Single(query.GetValues("cursor"));
            Assert.False(transport.HasBody);
        }

        private sealed class BarcodeTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri RequestUri;
            internal int RequestCount;
            internal bool HasBody;

            internal BarcodeTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-barcode-example.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
