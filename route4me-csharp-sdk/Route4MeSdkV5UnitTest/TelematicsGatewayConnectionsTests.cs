using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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
    public class TelematicsGatewayConnectionsTests
    {
        private const string ApiToken = "fixture-gateway-token";
        private const string ManagerKey = "fixture-manager-key";
        private const string InventoryPath = "/api/connections";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void RetainsCompleteConnectionRows(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "[{\"id\":9007199254740993,\"user_id\":4102444800," +
                    "\"name\":\"Fixture account\",\"host\":null,\"api_key\":null,\"account_id\":\"fixture-account\"," +
                    "\"password\":\"fixture-account-password\",\"username\":\"fixture-user\"," +
                    "\"connection_token\":\"fixture-connection\",\"created_at\":\"2030-01-01T10:15:30+02:00\"," +
                    "\"updated_at\":\"2030-01-02T10:15:30Z\",\"vehicle_position_refresh_rate\":0," +
                    "\"total_vehicles_count\":4102444801,\"vendor_id\":7,\"max_idle_time\":0,\"is_enabled\":1," +
                    "\"last_vehicles_reload\":\"2030-01-03 10:15:30\",\"last_position_reload\":null," +
                    "\"vendor\":\"fixture-vendor\",\"synced_vehicles_count\":0,\"metadata\":{\"enabled\":false," +
                    "\"ratio\":0.1234567890123456789012345678,\"items\":[null,0,{},[]]}}," +
                    "{\"id\":0,\"is_enabled\":false,\"name\":null,\"future_field\":[1,\"two\"]},null]";
                using (var transport = new InventoryTransport(payload))
                {
                    var rows = transport.Manager.ListTelematicsGatewayConnections(ApiToken, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.Equal(3, rows.Length);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), new JArray(rows)));
                    Assert.Equal(9007199254740993L, (long)rows[0]["id"]);
                    Assert.Equal(4102444801L, (long)rows[0]["total_vehicles_count"]);
                    Assert.Equal(JTokenType.Integer, rows[0]["is_enabled"].Type);
                    Assert.Equal(JTokenType.Boolean, rows[1]["is_enabled"].Type);
                    Assert.Equal(JTokenType.Null, rows[0]["api_key"].Type);
                    Assert.Equal(JTokenType.String, rows[0]["created_at"].Type);
                    Assert.Equal("fixture-account-password", (string)rows[0]["password"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)rows[0]["metadata"]["ratio"]);
                    Assert.Null(rows[2]);
                    AssertRequest(transport);
                    Assert.True(transport.Content.IsDisposed);
                    Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("fixture-gateway-token")]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("fixture%26token%2F")]
        public void EscapesOnlyTheGatewayToken(string apiToken)
        {
            using (var transport = new InventoryTransport("[]"))
            {
                Assert.Empty(transport.Manager.ListTelematicsGatewayConnections(apiToken, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, apiToken: apiToken);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RejectsMissingTokensBeforeTransport(string apiToken)
        {
            using (var transport = new InventoryTransport("[]"))
            {
                Assert.Null(transport.Manager.ListTelematicsGatewayConnections(apiToken, out var error));
                Assert.Equal("A telematics gateway API token is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("[]")]
        [InlineData("[null]")]
        [InlineData("[{}]")]
        public void KeepsEmptyAndNullArrayMeanings(string payload)
        {
            using (var transport = new InventoryTransport(payload))
            {
                var rows = transport.Manager.ListTelematicsGatewayConnections(ApiToken, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(rows);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), new JArray(rows)));
                AssertRequest(transport);
                Assert.True(transport.Content.IsDisposed);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("[42]")]
        [InlineData("false")]
        [InlineData("[{\"credential\":\"" + ApiToken + "\",\"invalid\":]}]")]
        public void InvalidJsonUsesAFixedError(string payload)
        {
            using (var transport = new InventoryTransport(payload))
            {
                Assert.Null(transport.Manager.ListTelematicsGatewayConnections(ApiToken, out var error));
                Assert.Equal("Legacy telematics gateway returned invalid connection inventory JSON.", error);
                AssertNoCredentials(error);
                AssertRequest(transport);
                Assert.True(transport.Content.IsDisposed);
            }
        }

        [Theory]
        [InlineData(400)]
        [InlineData(403)]
        [InlineData(500)]
        public void HttpFailuresDoNotExposeResponseValues(int status)
        {
            using (var transport = new InventoryTransport(CredentialText(), status: status))
            {
                Assert.Null(transport.Manager.ListTelematicsGatewayConnections(ApiToken, out var error));
                Assert.Equal("Legacy telematics gateway request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                AssertNoCredentials(error);
                AssertRequest(transport);
                Assert.True(transport.Content.IsDisposed);
            }
        }

        [Theory]
        [InlineData("acquire")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("read")]
        public void TransportAndReadFailuresDoNotExposeCredentials(string failure)
        {
            using (var transport = new InventoryTransport("[]", failure))
            {
                Assert.Null(transport.Manager.ListTelematicsGatewayConnections(ApiToken, out var error));
                Assert.Equal(failure == "canceled"
                    ? "Legacy telematics gateway request was canceled or timed out."
                    : "Legacy telematics gateway request failed.", error);
                AssertNoCredentials(error);
                Assert.Equal(1, transport.AcquireCount);
                if (failure == "acquire") Assert.Equal(0, transport.RequestCount);
                else AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("v4")]
        [InlineData("swagger")]
        [InlineData("v5")]
        public void ExistingConnectionListsKeepTheirContracts(string operation)
        {
            using (var transport = new InventoryTransport("[]"))
            {
                if (operation == "v4")
                {
                    var parameters = new TelematicsVendorParameters { ApiToken = ApiToken };
                    Assert.Empty(transport.Manager.GetTelematicsConnections(parameters, out var error));
                    Assert.Equal(string.Empty, error);
                    Assert.Equal("https://api.route4me.com", transport.Authority);
                    Assert.Equal("/api.v4/telematics/connections.php", transport.Uri.AbsolutePath);
                }
                else
                {
                    var manager = new Route4MeManagerV5(ManagerKey, transport.Acquire);
                    if (operation == "swagger")
                    {
                        Assert.Empty(manager.GetTelematicsConnections(out var error));
                        Assert.Null(error);
                        Assert.Equal("https://virtserver.swaggerhub.com", transport.Authority);
                        Assert.Equal("/Route4Me/telematics-gateway/1.0.0/connections", transport.Uri.AbsolutePath);
                    }
                    else
                    {
                        Assert.Empty(manager.ListTelematicsConnections(null, out var error));
                        Assert.Null(error);
                        Assert.Equal("https://wh.route4me.com", transport.Authority);
                        Assert.Equal("/modules/api/v5.0/telematics/connections", transport.Uri.AbsolutePath);
                    }
                }
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(ManagerKey, query["api_key"]);
                Assert.Equal(operation == "v4" ? 2 : 1, query.Count);
                Assert.Equal(operation == "v4" ? ApiToken : null, query["api_token"]);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingGatewayReadsKeepTheirContracts(bool errors)
        {
            using (var transport = new InventoryTransport(errors ? "{}" : "[]"))
            {
                if (errors)
                {
                    Assert.Empty(transport.Manager.GetTelematicsGatewayErrors(ApiToken, null, null, out var error));
                    Assert.Equal(string.Empty, error);
                    AssertRequest(transport, "/api/errors");
                }
                else
                {
                    Assert.Empty(transport.Manager.GetTelematicsGatewayVehicleLocations(ApiToken, "fixture-connection", out var error));
                    Assert.Equal(string.Empty, error);
                    AssertRequest(transport, "/api/connections/fixture-connection/vehicles/locations");
                }
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RetainsComparisonDetailsOnExistingVendorReads(bool useGetAll)
        {
            const string payload = "{\"vendors\":[{\"id\":\"55\",\"name\":\"First provider\",\"slug\":\"first-provider\"," +
                "\"size\":\"global\",\"is_integrated\":\"1\",\"features\":[{\"id\":\"01\",\"name\":\"GPS tracking\"," +
                "\"slug\":\"gps-tracking\",\"feature_group\":\"Fleet management\"}],\"countries\":[{\"id\":\"230\"," +
                "\"country_code\":\"US\",\"country_name\":\"United States\"}]},{\"id\":\"56\",\"name\":\"Second provider\"," +
                "\"features\":[{\"id\":\"02\",\"name\":\"Driver reports\",\"slug\":\"driver-reports\"," +
                "\"feature_group\":\"Analytics\"}],\"countries\":[{\"id\":\"038\",\"country_code\":\"CA\"," +
                "\"country_name\":\"Canada\"}]}]}";
            using (var transport = new InventoryTransport(payload))
            {
                var parameters = new TelematicsVendorParameters { Vendors = "55,56" };
                var response = useGetAll
                    ? transport.Manager.GetAllTelematicsVendors(parameters, out var error)
                    : transport.Manager.SearchTelematicsVendors(parameters, out error);

                Assert.Equal(string.Empty, error);
                Assert.Collection(response.Vendors,
                    first =>
                    {
                        Assert.Equal("55", first.ID);
                        Assert.Equal("First provider", first.Name);
                        Assert.Equal("first-provider", first.Slug);
                        Assert.Equal("global", first.Size);
                        Assert.Equal("1", first.IsIntegrated);
                        var feature = Assert.Single(first.Features);
                        Assert.Equal("01", feature.ID);
                        Assert.Equal("GPS tracking", feature.Name);
                        Assert.Equal("gps-tracking", feature.Slug);
                        Assert.Equal("Fleet management", feature.FeatureGroup);
                        var country = Assert.Single(first.Countries);
                        Assert.Equal("230", country.ID);
                        Assert.Equal("US", country.CountryCode);
                        Assert.Equal("United States", country.CountryName);
                    },
                    second =>
                    {
                        Assert.Equal("56", second.ID);
                        Assert.Equal("02", Assert.Single(second.Features).ID);
                        Assert.Equal("038", Assert.Single(second.Countries).ID);
                    });
                AssertVendorRequest(transport, ("vendors", "55,56"));
            }
        }

        [Theory]
        [InlineData("", false)]
        [InlineData(",\"features\":null,\"countries\":null", false)]
        [InlineData(",\"features\":[],\"countries\":[]", true)]
        public void PreservesLegacyVendorSearchAndOptionalComparisonFields(string fields, bool hasArrays)
        {
            var payload = "{\"vendors\":[{\"id\":\"55\",\"name\":\"First provider\",\"description\":\"Existing description\"" +
                fields + "}]}";
            using (var transport = new InventoryTransport(payload))
            {
                var parameters = new TelematicsVendorParameters { Country = "US", Search = "first provider" };
                var response = transport.Manager.SearchTelematicsVendors(parameters, out var error);

                Assert.Equal(string.Empty, error);
                var vendor = Assert.Single(response.Vendors);
                Assert.Equal("First provider", vendor.Name);
                Assert.Equal("Existing description", vendor.Description);
                if (hasArrays)
                {
                    Assert.Empty(vendor.Features);
                    Assert.Empty(vendor.Countries);
                }
                else
                {
                    Assert.Null(vendor.Features);
                    Assert.Null(vendor.Countries);
                }
                AssertVendorRequest(transport, ("country", "US"), ("s", "first provider"));
            }
        }

        private static void AssertVendorRequest(InventoryTransport transport, params (string Name, string Value)[] filters)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://telematics.route4me.com", transport.Authority);
            Assert.Equal("/api/vendors.php", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HasBody);
            Assert.Null(transport.Authorization);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(filters.Length + 1, query.Count);
            Assert.Equal(ManagerKey, Assert.Single(query.GetValues("api_key")));
            foreach (var filter in filters) Assert.Equal(filter.Value, Assert.Single(query.GetValues(filter.Name)));
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            }) return JToken.ReadFrom(reader);
        }

        private static string CredentialText() => ApiToken + " " + ManagerKey +
            " fixture-account-password https://production-api-telematics.route4me.com/api/connections?api_token=" + ApiToken;

        private static void AssertNoCredentials(string error)
        {
            Assert.DoesNotContain(ApiToken, error);
            Assert.DoesNotContain(ManagerKey, error);
            Assert.DoesNotContain("fixture-account-password", error);
            Assert.DoesNotContain("https://", error);
            Assert.DoesNotContain("api_token=", error);
        }

        private static void AssertRequest(InventoryTransport transport, string path = InventoryPath, string apiToken = ApiToken)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://production-api-telematics.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.Null(transport.Authorization);
            Assert.Equal("text/html", transport.Accept);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal(apiToken, Assert.Single(query.GetValues("api_token")));
            Assert.Null(query["api_key"]);
            Assert.Null(query["vendor_id"]);
            Assert.Null(query["page"]);
            Assert.Null(query["limit"]);
        }

        private sealed class InventoryTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly int status;
            private HttpResponseMessage response;
            internal Route4MeManager Manager { get; }
            internal HttpClient Client;
            internal TrackedContent Content;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal string Accept;
            internal string Authorization;

            internal InventoryTransport(string payload, string failure = null, int status = 200)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                Manager = new Route4MeManager(ManagerKey, Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                if (failure == "acquire") throw new InvalidOperationException(CredentialText());
                Client = new HttpClient(this, false) { BaseAddress = new Uri(authority), Timeout = TimeSpan.FromMinutes(30) };
                Client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                return new HttpClientHolder(Client, "offline-telematics-gateway-connections.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                Authorization = request.Headers.Authorization?.ToString();
                if (failure == "transport") throw new HttpRequestException(CredentialText());
                if (failure == "canceled") throw new OperationCanceledException(CredentialText());
                Content = new TrackedContent(payload);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = failure == "read" ? (HttpContent)new UnreadableContent() : Content
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); Content?.Dispose(); Client?.Dispose(); }
                base.Dispose(disposing);
            }
        }

        private sealed class TrackedContent : StreamContent
        {
            internal TrackedContent(string value) : base(new MemoryStream(Encoding.UTF8.GetBytes(value))) { }
            internal bool IsDisposed;
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class UnreadableContent : HttpContent
        {
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context) =>
                Task.FromException(new IOException(CredentialText()));
            protected override bool TryComputeLength(out long length) { length = 0; return false; }
        }
    }
}
