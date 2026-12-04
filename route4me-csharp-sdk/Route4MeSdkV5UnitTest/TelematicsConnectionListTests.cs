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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TelematicsConnectionListTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DefaultPaginationSendsOnlyTheManagerApiKey(bool nullParameters)
        {
            using (var transport = new ConnectionTransport("[]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.ListTelematicsConnections(nullParameters ? null : new TelematicsConnectionListParameters(), out var error);
                Assert.Null(error);
                Assert.Empty(result);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("en-US", 1L, 1)]
        [InlineData("fr-FR", 2L, 100)]
        [InlineData("ar-SA", 2147483648L, 25)]
        public void PaginationUsesInvariantQueryValuesWithoutMutatingParameters(string cultureName, long page, int perPage)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var parameters = new TelematicsConnectionListParameters { Page = page, PerPage = perPage };
                using (var transport = new ConnectionTransport("[]"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.Empty(manager.ListTelematicsConnections(parameters, out var error));
                    Assert.Null(error);
                    AssertRequest(transport, page, perPage);
                    Assert.Equal(page, parameters.Page);
                    Assert.Equal(perPage, parameters.PerPage);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void IndividualPaginationSettingsRemainOptional(bool pageOnly)
        {
            var parameters = new TelematicsConnectionListParameters
            {
                Page = pageOnly ? 7L : (long?)null,
                PerPage = pageOnly ? (int?)null : 50
            };
            using (var transport = new ConnectionTransport("[]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Empty(manager.ListTelematicsConnections(parameters, out var error));
                Assert.Null(error);
                AssertRequest(transport, parameters.Page, parameters.PerPage);
            }
        }

        [Theory]
        [InlineData(0L, null)]
        [InlineData(-1L, null)]
        [InlineData(null, 0)]
        [InlineData(null, -1)]
        [InlineData(null, 101)]
        public void RejectsPaginationOutsideDocumentedLimitsBeforeTransport(long? page, int? perPage)
        {
            var parameters = new TelematicsConnectionListParameters { Page = page, PerPage = perPage };
            using (var transport = new ConnectionTransport("[]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.ListTelematicsConnections(parameters, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains(page.HasValue ? "Page must be at least 1" : "PerPage must be between 1 and 100",
                    Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
                Assert.Equal(page, parameters.Page);
                Assert.Equal(perPage, parameters.PerPage);
            }
        }

        [Fact]
        public void PreservesCompleteRowsWithMetadataSynchronizationFieldsAndLiteralDates()
        {
            const string row = "{\"id\":9007199254740993,\"user_id\":null,\"root_member_id\":37," +
                "\"name\":\"Dépôt east\",\"vendor_id\":42,\"is_enabled\":false," +
                "\"synced_vehicles_count\":0,\"synced_addresses_count\":null,\"total_vehicles_count\":12," +
                "\"enable_vehicles_sync\":false,\"enable_addresses_sync\":null,\"connection_status\":true," +
                "\"last_vehicles_reload\":\"2026-12-03T10:15:30+02:00\",\"last_addresses_reload\":null," +
                "\"created_at\":\"2026-12-01T09:00:00Z\",\"updated_at\":\"2026-12-03T10:15:30Z\"," +
                "\"metadata\":{\"calibration\":0.1234567890123456789012345678,\"nested\":[null,false,0,[],{}]}," +
                "\"sync_entities\":[{\"id\":\"vehicles\",\"alias\":\"fleet\",\"title\":\"Vehicles\"," +
                "\"default_value\":false,\"total_items\":12,\"synced_items\":0,\"last_sync_timestamp\":null}]," +
                "\"future_field\":{\"enabled\":false,\"description\":\"unchanged\"}}";
            using (var transport = new ConnectionTransport("[" + row + ",null]"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.ListTelematicsConnections(null, out var error);
                Assert.Null(error);
                Assert.Equal(2, result.Length);
                Assert.Null(result[1]);
                Assert.True(JToken.DeepEquals(ParseJson(row), result[0]));
                Assert.Equal(9007199254740993L, result[0]["id"].Value<long>());
                Assert.Equal("Dépôt east", result[0]["name"].Value<string>());
                Assert.False(result[0]["is_enabled"].Value<bool>());
                Assert.Equal(JTokenType.Null, result[0]["user_id"].Type);
                Assert.Equal(0.1234567890123456789012345678m, result[0]["metadata"]["calibration"].Value<decimal>());
                Assert.Equal(JTokenType.String, result[0]["last_vehicles_reload"].Type);
                Assert.Equal("2026-12-03T10:15:30+02:00", result[0]["last_vehicles_reload"].Value<string>());
                Assert.Equal(JTokenType.String, result[0]["created_at"].Type);
                Assert.Equal(JTokenType.String, result[0]["updated_at"].Type);
                Assert.False(result[0]["sync_entities"][0]["default_value"].Value<bool>());
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        public void EmptyAndNullResponsesKeepTheirMeaning(string payload)
        {
            using (var transport = new ConnectionTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.ListTelematicsConnections(null, out var error);
                Assert.Null(error);
                if (payload == "[]") Assert.Empty(result);
                else Assert.Null(result);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("http400")]
        [InlineData("http404")]
        [InlineData("http406")]
        [InlineData("http500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("object")]
        [InlineData("scalar-item")]
        public void RequestAndParsingFailuresUseTheExistingErrorShape(string failure)
        {
            var payload = failure == "malformed" ? "[" : failure == "object" ? "{}" :
                failure == "scalar-item" ? "[42]" : "[]";
            using (var transport = new ConnectionTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.ListTelematicsConnections(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure.StartsWith("http", StringComparison.Ordinal)) Assert.Contains(failure.Substring(4), message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("gateway")]
        [InlineData("legacy")]
        public void HistoricalConnectionMethodsKeepTheirExistingPaths(string method)
        {
            using (var transport = new ConnectionTransport("[]"))
            {
                if (method == "gateway")
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.Empty(manager.GetTelematicsConnections(out var error));
                    Assert.Null(error);
                    Assert.Equal("https://virtserver.swaggerhub.com", transport.Authority);
                    Assert.Equal("/Route4Me/telematics-gateway/1.0.0/connections", transport.Uri.AbsolutePath);
                }
                else
                {
                    var manager = new Route4MeManager("fixture-key", transport.Acquire);
                    Assert.Empty(manager.GetTelematicsConnections(new TelematicsVendorParameters(), out var error));
                    Assert.True(string.IsNullOrEmpty(error));
                    Assert.Equal("https://api.route4me.com", transport.Authority);
                    Assert.Equal("/api.v4/telematics/connections.php", transport.Uri.AbsolutePath);
                }
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(ConnectionTransport transport, long? page = null, int? perPage = null)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/telematics/connections", transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1 + (page.HasValue ? 1 : 0) + (perPage.HasValue ? 1 : 0), query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(page?.ToString(CultureInfo.InvariantCulture), query["page"]);
            Assert.Equal(perPage?.ToString(CultureInfo.InvariantCulture), query["per_page"]);
            Assert.Null(query["connection_token"]);
            if (page.HasValue) Assert.Single(query.GetValues("page"));
            if (perPage.HasValue) Assert.Single(query.GetValues("per_page"));
        }

        private sealed class ConnectionTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;

            internal ConnectionTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-telematics-list.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport") return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure != null && failure.StartsWith("http", StringComparison.Ordinal)
                    ? (HttpStatusCode)int.Parse(failure.Substring(4), CultureInfo.InvariantCulture) : HttpStatusCode.OK;
                response = new HttpResponseMessage(status)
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
