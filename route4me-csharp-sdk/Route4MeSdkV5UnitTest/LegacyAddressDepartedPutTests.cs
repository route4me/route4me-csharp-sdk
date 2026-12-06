using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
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
    public class LegacyAddressDepartedPutTests
    {
        private const string RouteId = "route +/#%2F&= café 日本語";
        private const string ApiKey = "fixture+/%2F?&#= café";
        private const long AddressId = 9007199254740993;
        private const long MemberId = 9007199254740995;
        private const string DepartedPath = "/api/route/mark_address_departed.php";
        private const string VisitedPath = "/actions/address/update_address_visited.php";

        [Theory]
        [InlineData(true, true)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void SendsOneBodylessPutAndPreservesTheReply(bool isDeparted, bool status)
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                var payload = "{\"status\":" + (status ? "true" : "false") + ",\"metadata\":{" +
                    "\"updated\":\"2030-01-02T03:04:05Z\",\"exact\":0.1234567890123456789012345678," +
                    "\"member_id\":9007199254740995,\"unknown\":null}}";
                using (var transport = new DepartureTransport(payload))
                {
                    var result = transport.Manager.MarkAddressDepartedViaPut(RouteId, AddressId, MemberId,
                        isDeparted, out var error);

                    Assert.Equal(string.Empty, error);
                    Assert.Equal(status, (bool)result["status"]);
                    var metadata = result["metadata"];
                    Assert.Equal(JTokenType.String, metadata["updated"].Type);
                    Assert.Equal("2030-01-02T03:04:05Z", (string)metadata["updated"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)metadata["exact"]);
                    Assert.Equal(MemberId, (long)metadata["member_id"]);
                    Assert.Equal(JTokenType.Null, metadata["unknown"].Type);
                    Assert.False(transport.ResponseStream.CanRead);
                    AssertPut(transport, isDeparted);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void EmptyAndNullRepliesRemainUnavailableWithoutAnError(string payload)
        {
            using (var transport = new DepartureTransport(payload))
            {
                Assert.Null(transport.Manager.MarkAddressDepartedViaPut(RouteId, AddressId, MemberId, false,
                    out var error));
                Assert.Equal(string.Empty, error);
                AssertPut(transport, false);
            }
        }

        [Theory]
        [InlineData(null, 1L, 1L)]
        [InlineData(" ", 1L, 1L)]
        [InlineData("route", 0L, 1L)]
        [InlineData("route", 1L, 0L)]
        public void InvalidIdentifiersDoNotReachTheTransport(string routeId, long addressId, long memberId)
        {
            using (var transport = new DepartureTransport("{}"))
            {
                Assert.Null(transport.Manager.MarkAddressDepartedViaPut(routeId, addressId, memberId, false,
                    out var error));
                Assert.Equal("A route ID and positive address and member IDs are required.", error);
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void MissingKeysDoNotReachTheTransport(string apiKey)
        {
            using (var transport = new DepartureTransport("{}", apiKey: apiKey))
            {
                Assert.Null(transport.Manager.MarkAddressDepartedViaPut(RouteId, AddressId, MemberId, true,
                    out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"fixture-secret\":]")]
        public void InvalidJsonDoesNotExposeResponseContent(string payload)
        {
            using (var transport = new DepartureTransport(payload))
            {
                Assert.Null(transport.Manager.MarkAddressDepartedViaPut(RouteId, AddressId, MemberId, true,
                    out var error));
                Assert.Equal("Address departure response was not a JSON object.", error);
                Assert.False(transport.ResponseStream.CanRead);
                AssertPut(transport, true);
            }
        }

        [Theory]
        [InlineData(401)]
        [InlineData(406)]
        [InlineData(503)]
        public void HttpFailuresReportOnlyTheStatusCode(int status)
        {
            using (var transport = new DepartureTransport("fixture-secret " + ApiKey, status: (HttpStatusCode)status))
            {
                Assert.Null(transport.Manager.MarkAddressDepartedViaPut(RouteId, AddressId, MemberId, true,
                    out var error));
                Assert.Equal($"Address departure request failed (HTTP {status}).", error);
                Assert.False(transport.ResponseStream.CanRead);
                AssertPut(transport, true);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TransportFailuresDoNotExposeCredentials(bool canceled)
        {
            Exception exception = canceled
                ? (Exception)new OperationCanceledException(ApiKey)
                : new HttpRequestException(ApiKey);
            using (var transport = new DepartureTransport("{}", exception: exception))
            {
                Assert.Null(transport.Manager.MarkAddressDepartedViaPut(RouteId, AddressId, MemberId, true,
                    out var error));
                Assert.Equal("Address departure request failed.", error);
                AssertPut(transport, true);
            }
        }

        [Theory]
        [InlineData("{\"status\":true}", 1, true)]
        [InlineData("{\"status\":false}", 0, false)]
        public void ExistingAddressDepartureRetainsItsGetContract(string payload, int expected, bool isDeparted)
        {
            using (var transport = new DepartureTransport(payload, apiKey: "legacy-fixture-key"))
            {
                var parameters = new AddressParameters { RouteId = "legacy-route", AddressId = 42,
                    IsDeparted = isDeparted };
                Assert.Equal(expected, transport.Manager.MarkAddressDeparted(parameters, out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(HttpMethod.Get, transport.Method);
                var query = AssertCommonRequest(transport);
                Assert.Equal("legacy-fixture-key", query["api_key"]);
                Assert.Equal("legacy-route", query["route_id"]);
                Assert.Equal("42", query["address_id"]);
                Assert.Equal(isDeparted ? "1" : "0", query["is_departed"]);
                Assert.Null(query["member_id"]);
            }
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void SendsTheVisitedPutAndPreservesItsCompleteReply(bool isVisited, bool status)
        {
            var payload = "{\"status\":" + (status ? "true" : "false") + ",\"future\":{\"time\":\"2030-01-02T03:04:05Z\"}}";
            using (var transport = new DepartureTransport(payload))
            {
                var result = transport.Manager.MarkAddressVisitedViaPut(RouteId, AddressId, MemberId,
                    isVisited, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(status, (bool)result["status"]);
                Assert.Equal(JTokenType.String, result["future"]["time"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", (string)result["future"]["time"]);
                Assert.False(transport.ResponseStream.CanRead);
                AssertPut(transport, isVisited, "is_visited", VisitedPath);
            }
        }

        [Theory]
        [InlineData("1", 1, true)]
        [InlineData("0", 0, false)]
        public void ExistingVisitedGetKeepsItsQueryAndScalarResult(string payload, int expected, bool isVisited)
        {
            using (var transport = new DepartureTransport(payload, apiKey: "legacy-fixture-key"))
            {
                var parameters = new AddressParameters { RouteId = "legacy-route", AddressId = 42,
                    IsVisited = isVisited };
                Assert.Equal(expected, transport.Manager.MarkAddressVisited(parameters, out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(HttpMethod.Get, transport.Method);
                var query = AssertCommonRequest(transport, VisitedPath);
                Assert.Equal("legacy-fixture-key", query["api_key"]);
                Assert.Equal("legacy-route", query["route_id"]);
                Assert.Equal("42", query["address_id"]);
                Assert.Equal("1", query["member_id"]);
                Assert.Equal(isVisited ? "1" : "0", query["is_visited"]);
            }
        }

        [Theory]
        [InlineData("{\"fixture-secret\":]", 200, false, "Address visit response was not a JSON object.")]
        [InlineData("{\"message\":\"fixture-secret\"}", 406, false, "Address visit request failed (HTTP 406).")]
        [InlineData("{}", 200, true, "Address visit request failed.")]
        public void VisitedPutFailuresReturnFixedErrors(string payload, int status, bool transportFailure, string expected)
        {
            var exception = transportFailure ? new HttpRequestException(ApiKey) : null;
            using (var transport = new DepartureTransport(payload, status: (HttpStatusCode)status, exception: exception))
            {
                Assert.Null(transport.Manager.MarkAddressVisitedViaPut(RouteId, AddressId, MemberId, true,
                    out var error));
                Assert.Equal(expected, error);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
                AssertPut(transport, true, "is_visited", VisitedPath);
            }
        }

        [Fact]
        public void TheVisitedPutRequiresAMemberIdBeforeSending()
        {
            using (var transport = new DepartureTransport("{}"))
            {
                Assert.Null(transport.Manager.MarkAddressVisitedViaPut(RouteId, AddressId, 0, true, out var error));
                Assert.Equal("A route ID and positive address and member IDs are required.", error);
                Assert.Equal(0, transport.SendCount);
            }
        }

        private static void AssertPut(DepartureTransport transport, bool isMarked, string flag = "is_departed",
            string path = DepartedPath)
        {
            Assert.Equal(HttpMethod.Put, transport.Method);
            var query = AssertCommonRequest(transport, path);
            Assert.Equal(5, query.Count);
            Assert.Equal(ApiKey, Assert.Single(query.GetValues("api_key")));
            Assert.Equal(RouteId, Assert.Single(query.GetValues("route_id")));
            Assert.Equal("9007199254740993", Assert.Single(query.GetValues("address_id")));
            Assert.Equal("9007199254740995", Assert.Single(query.GetValues("member_id")));
            Assert.Equal(isMarked ? "1" : "0", Assert.Single(query.GetValues(flag)));
        }

        private static System.Collections.Specialized.NameValueCollection AssertCommonRequest(DepartureTransport transport,
            string path = DepartedPath)
        {
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Null(transport.Authorization);
            Assert.False(transport.HasContent);
            return HttpUtility.ParseQueryString(transport.Uri.Query);
        }

        private sealed class DepartureTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly Exception exception;
            private HttpClient client;
            private HttpResponseMessage response;

            internal DepartureTransport(string payload, string apiKey = ApiKey, HttpStatusCode status = HttpStatusCode.OK,
                Exception exception = null)
            {
                this.payload = payload;
                this.status = status;
                this.exception = exception;
                Manager = new Route4MeManager(apiKey, Acquire);
            }

            internal Route4MeManager Manager { get; }
            internal int SendCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Authority { get; private set; }
            internal string Accept { get; private set; }
            internal string Authorization { get; private set; }
            internal bool HasContent { get; private set; }
            internal Stream ResponseStream { get; private set; }

            private HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri(authority) };
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
                return new HttpClientHolder(client, "offline-address-departed.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                SendCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                Authorization = request.Headers.Authorization?.ToString();
                HasContent = request.Content != null;
                if (exception != null) throw exception;
                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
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
