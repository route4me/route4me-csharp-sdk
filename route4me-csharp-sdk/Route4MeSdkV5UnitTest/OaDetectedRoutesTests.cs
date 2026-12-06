using System;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Numerics;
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
    public class OaDetectedRoutesTests
    {
        private const string ApiKey = "fixture +%2F/?&#= café 日本語";
        private const string RoutesPath = "/api/v1/audit/members/17/detected-routes";
        private const string InternalRouteId = "../id/?+%2F# café 日本語";
        private const string LargeInteger = "184467440737095516160";
        private const string RoutesJson = "{\"data\":[{\"internal_route_id\":\"row-one\",\"route_time\":" +
            LargeInteger + ",\"metadata\":{\"check\":false,\"date\":\"2030-01-02T03:04:05Z\"," +
            "\"precision\":0.1234567890123456789012345678,\"values\":[0,null]}},{\"internal_route_id\":\"row-two\"}]," +
            "\"future\":{\"total\":2}}";

        [Fact]
        public void ListSendsBothBoundsAndPreservesAllRowsAndMetadata()
        {
            var original = CultureInfo.CurrentCulture;
            var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
            culture.NumberFormat.NegativeSign = "minus";
            try
            {
                CultureInfo.CurrentCulture = culture;
                var memberId = BigInteger.Parse(LargeInteger, CultureInfo.InvariantCulture);
                using (var transport = new DetectedRoutesTransport(RoutesJson))
                {
                    var result = transport.Manager.ListOaDetectedRoutes(memberId, BigInteger.Zero, -memberId, out var error);

                    Assert.Equal(string.Empty, error);
                    AssertCompleteRoutes(result);
                    Assert.False(transport.ResponseStream.CanRead);
                    var path = "/api/v1/audit/members/" + LargeInteger + "/detected-routes";
                    var query = AssertGet(transport, path, 3);
                    Assert.Equal("0", Assert.Single(query.GetValues("timestamp_from")));
                    Assert.Equal("-" + LargeInteger, Assert.Single(query.GetValues("timestamp_to")));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void DetailEscapesTheIdOnceAndUsesEachOptionalBoundIndependently(bool withFrom, bool withTo)
        {
            using (var transport = new DetectedRoutesTransport(RoutesJson))
            {
                BigInteger? from = withFrom ? BigInteger.Zero : (BigInteger?)null;
                BigInteger? to = withTo ? new BigInteger(-5) : (BigInteger?)null;
                var result = transport.Manager.GetOaDetectedRoute(17, InternalRouteId, out var error, from, to);

                Assert.Equal(string.Empty, error);
                AssertCompleteRoutes(result);
                Assert.False(transport.ResponseStream.CanRead);
                var path = RoutesPath + "/" + Uri.EscapeDataString(InternalRouteId);
                var query = AssertGet(transport, path, 1 + (withFrom ? 1 : 0) + (withTo ? 1 : 0));
                if (withFrom) Assert.Equal("0", Assert.Single(query.GetValues("timestamp_from")));
                else Assert.Null(query.GetValues("timestamp_from"));
                if (withTo) Assert.Equal("-5", Assert.Single(query.GetValues("timestamp_to")));
                else Assert.Null(query.GetValues("timestamp_to"));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("..")]
        public void InvalidInternalIdsDoNotReachTheTransport(string internalRouteId)
        {
            using (var transport = new DetectedRoutesTransport(RoutesJson))
            {
                Assert.Null(transport.Manager.GetOaDetectedRoute(17, internalRouteId, out var error));
                Assert.Equal("An internal route ID other than a dot segment is required.", error);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void BothCallsRequireAnOaApiKey(string apiKey)
        {
            using (var transport = new DetectedRoutesTransport(RoutesJson, apiKey: apiKey))
            {
                Assert.Null(transport.Manager.GetOaDetectedRoute(17, "internal", out var detailError));
                Assert.Null(transport.Manager.ListOaDetectedRoutes(17, 0, 1, out var listError));
                Assert.Equal("An Operational Assessment API key is required.", detailError);
                Assert.Equal(detailError, listError);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("[]", 200, false, "OA detected routes response was not a JSON object.")]
        [InlineData("{\"fixture-secret\":]", 200, false, "OA detected routes response was not a JSON object.")]
        [InlineData("fixture-secret", 302, false, "OA detected routes request failed (HTTP 302).")]
        [InlineData("fixture-secret", 403, false, "OA detected routes request failed (HTTP 403).")]
        [InlineData("{}", 200, true, "OA detected routes request failed.")]
        public void FailuresDoNotExposeTheKeyOrResponseBody(string payload, int status, bool transportFailure, string expected)
        {
            using (var transport = new DetectedRoutesTransport(payload, status: (HttpStatusCode)status,
                transportFailure: transportFailure))
            {
                Assert.Null(transport.Manager.ListOaDetectedRoutes(17, 0, 0, out var error));
                Assert.Equal(expected, error);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
                AssertGet(transport, RoutesPath, 3);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void EmptyOrNullResponsesContinueToReturnNullWithoutAnError(string payload)
        {
            using (var transport = new DetectedRoutesTransport(payload))
            {
                Assert.Null(transport.Manager.GetOaDetectedRoute(17, "internal", out var error));
                Assert.Equal(string.Empty, error);
                AssertGet(transport, RoutesPath + "/internal", 1);
            }
        }

        private static void AssertCompleteRoutes(JObject result)
        {
            var data = Assert.IsType<JArray>(result["data"]);
            Assert.Equal(2, data.Count);
            Assert.Equal("row-one", (string)data[0]["internal_route_id"]);
            Assert.Equal(LargeInteger, data[0]["route_time"].ToString(Formatting.None));
            var metadata = data[0]["metadata"];
            Assert.Equal(JTokenType.String, metadata["date"].Type);
            Assert.Equal("2030-01-02T03:04:05Z", (string)metadata["date"]);
            Assert.False((bool)metadata["check"]);
            Assert.Equal(0.1234567890123456789012345678m, (decimal)metadata["precision"]);
            Assert.Equal(JTokenType.Null, metadata["values"][1].Type);
            Assert.Equal("row-two", (string)data[1]["internal_route_id"]);
            Assert.Equal(2, (int)result["future"]["total"]);
        }

        private static NameValueCollection AssertGet(DetectedRoutesTransport transport, string path, int queryCount)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://oa.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasBody);
            Assert.Null(transport.Authorization);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(queryCount, query.Count);
            Assert.Equal(ApiKey, Assert.Single(query.GetValues("api_key")));
            return query;
        }

        private sealed class DetectedRoutesTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly bool transportFailure;
            private readonly HttpClient readClient;
            private HttpClient client;
            private HttpResponseMessage response;

            internal DetectedRoutesTransport(string payload, string apiKey = ApiKey, HttpStatusCode status = HttpStatusCode.OK,
                bool transportFailure = false)
            {
                this.payload = payload;
                this.status = status;
                this.transportFailure = transportFailure;
                readClient = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(apiKey, Acquire, readClient);
            }

            internal Route4MeManager Manager { get; }
            internal int RequestCount { get; private set; }
            internal string Authority { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal string Authorization { get; private set; }
            internal bool HasBody { get; private set; }
            internal Stream ResponseStream { get; private set; }

            private HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri(authority) };
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
                return new HttpClientHolder(client, "offline-oa-detected-routes.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Authority = Uri.GetLeftPart(UriPartial.Authority);
                Accept = request.Headers.Accept.ToString();
                Authorization = request.Headers.Authorization?.ToString();
                HasBody = request.Content != null;
                if (transportFailure) throw new HttpRequestException("fixture-secret " + ApiKey);
                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                if (status == HttpStatusCode.Found)
                    response.Headers.Location = new Uri("https://example.invalid/");
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                    readClient.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
