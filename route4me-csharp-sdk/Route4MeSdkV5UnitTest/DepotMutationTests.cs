using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DepotMutationTests
    {
        private const string FixtureKey = "fixture key +/?&#% 雪";
        private const string Id = "0007 /?#%雪";
        private const string EscapedId = "0007%20%2F%3F%23%25%E9%9B%AA";
        private const string PreciseValue = "1.23000000000000000001";
        private const string Name = "  North & 雪  ";
        private const string TerritoryVendors = "  007,雪 & \"+%\"  ";
        private const string TerritoryStores = "  first,第二\r\nstore +/&%  ";

        [Fact]
        public void DeletesOnlyTheSpecifiedJobAndReceivesAnEmpty204()
        {
            using (var transport = new MutationTransport(status: 204))
            {
                var result = transport.Manager.DeleteDepotJob(Id, out var error);

                Assert.Empty(error);
                Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
                Assert.Empty(result.RawBody);
                Assert.Equal(new[] { "first", "second" }, result.Headers["x-fixture-response"]);
                AssertWire(transport, "delete");
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void JobFormPreservesAllSuppliedDecimalTextAndOmitsNullFields(bool sendOptions)
        {
            var expected = new Dictionary<string, string> { ["api_key"] = FixtureKey };
            if (sendOptions)
            {
                expected["fuel_cost_per_gallon"] = PreciseValue;
                expected["annual_inflation"] = "";
                expected["miles_per_gallon"] = "0";
            }
            const string html = "<html>Opaque fixture receipt</html>\r\n";
            var body = sendOptions ? Encoding.UTF8.GetBytes(html) : Array.Empty<byte>();
            using (var transport = new MutationTransport(status: 200, body: body, contentType: "text/html"))
            {
                var result = transport.Manager.UpdateDepotJob(Id, out var error,
                    fuelCostPerGallon: sendOptions ? PreciseValue : null,
                    annualInflation: sendOptions ? "" : null, milesPerGallon: sendOptions ? "0" : null);

                Assert.Empty(error);
                Assert.Equal(HttpStatusCode.OK, result.StatusCode);
                Assert.Equal(body, result.RawBody);
                Assert.Equal("text/html", Assert.Single(result.Headers["Content-Type"]));
                Assert.Equal("one", Assert.Single(result.Headers["x-fixture-content"]));
                AssertWire(transport, "job");
                AssertForm(transport, expected);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(true, 200)]
        [InlineData(false, 202)]
        public void DepotFormIncludesTheExactNameAndOnlyNonNullOptions(bool sendOptions, int status)
        {
            var expected = new Dictionary<string, string> { ["api_key"] = FixtureKey, ["name"] = Name };
            if (sendOptions)
            {
                expected["cost_per_driver_per_hour"] = "0";
                expected["cost_per_vehicle_per_hour"] = "";
                expected["onetime_fee"] = PreciseValue;
                expected["recurring_fee"] = "0.000";
            }
            var body = new byte[] { 0, 255, 128, 10, 32 };
            using (var transport = new MutationTransport(status: status, body: body))
            {
                var result = transport.Manager.UpdateDepot(Id, Name, out var error,
                    costPerDriverPerHour: sendOptions ? "0" : null, costPerVehiclePerHour: sendOptions ? "" : null,
                    onetimeFee: sendOptions ? PreciseValue : null, recurringFee: sendOptions ? "0.000" : null);

                Assert.Empty(error);
                Assert.Equal((HttpStatusCode)status, result.StatusCode);
                Assert.Equal(body, result.RawBody);
                Assert.Equal("https://example.invalid/unused", Assert.Single(result.Headers["location"]));
                AssertWire(transport, "depot");
                AssertForm(transport, expected);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null, 204)]
        [InlineData("", 201)]
        [InlineData(TerritoryStores, 202)]
        public void CreatesTerritoryUsingQueryAuthenticationAndPlainMultipartFields(string stores, int status)
        {
            var expected = new Dictionary<string, string> { ["vendors"] = TerritoryVendors };
            if (stores != null) expected["stores"] = stores;
            var body = status == 204 ? null : new byte[] { 0, 255, 128, 10, 32 };
            using (var transport = new MutationTransport(status: status, body: body))
            {
                var result = transport.Manager.CreateDepotTerritory(TerritoryVendors, out var error, stores);

                Assert.Empty(error);
                Assert.NotNull(result);
                Assert.Equal((HttpStatusCode)status, result.StatusCode);
                Assert.Equal(body ?? Array.Empty<byte>(), result.RawBody);
                Assert.Equal(new[] { "first", "second" }, result.Headers["x-fixture-response"]);
                Assert.Equal("https://example.invalid/unused", Assert.Single(result.Headers["location"]));
                if (body != null)
                {
                    Assert.Equal("application/octet-stream", Assert.Single(result.Headers["content-type"]));
                    Assert.Equal("one", Assert.Single(result.Headers["x-fixture-content"]));
                    Assert.False(transport.ResponseStream.CanRead);
                }
                AssertWire(transport, "territory");
                AssertForm(transport, expected);
            }
        }

        [Theory]
        [InlineData("delete", 302)]
        [InlineData("job", 307)]
        [InlineData("depot", 308)]
        [InlineData("territory", 307)]
        [InlineData("delete", 404)]
        [InlineData("job", 422)]
        [InlineData("depot", 500)]
        [InlineData("territory", 422)]
        [InlineData("territory", 500)]
        public void ReturnsFixedHttpErrorsWithoutFollowingRedirectsOrRetrying(string kind, int status)
        {
            var body = Encoding.UTF8.GetBytes("fixture-private " + FixtureKey);
            using (var transport = new MutationTransport(status: status, body: body))
            {
                Assert.Null(InvokeMutation(transport, kind, Id, out var error));

                Assert.Equal(OperationName(kind) + " request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                AssertWire(transport, kind);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void EachChangeRequiresAnExplicitResourceId(string id)
        {
            using (var transport = new MutationTransport())
            {
                foreach (var kind in new[] { "delete", "job", "depot" })
                {
                    Assert.Null(InvokeMutation(transport, kind, id, out var error));
                    Assert.Equal("A depot resource ID other than a dot segment is required.", error);
                }

                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void EachChangeRequiresAnApiKey(string key)
        {
            using (var transport = new MutationTransport(key: key))
            {
                foreach (var kind in new[] { "delete", "job", "depot", "territory" })
                {
                    Assert.Null(InvokeMutation(transport, kind, Id, out var error));
                    Assert.Equal("A Route4Me API key is required.", error);
                }

                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void DepotChangeRequiresANonemptyName(string name)
        {
            using (var transport = new MutationTransport())
            {
                Assert.Null(transport.Manager.UpdateDepot(Id, name, out var error));
                Assert.Equal("A depot name is required.", error);
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void TerritoryCreationRequiresNonblankVendors(string vendors)
        {
            using (var transport = new MutationTransport())
            {
                Assert.Null(transport.Manager.CreateDepotTerritory(vendors, out var error));
                Assert.Equal("Depot territory vendors are required.", error);
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData("delete", false)]
        [InlineData("delete", true)]
        [InlineData("job", false)]
        [InlineData("job", true)]
        [InlineData("depot", false)]
        [InlineData("depot", true)]
        [InlineData("territory", false)]
        [InlineData("territory", true)]
        public void SanitizesFailuresAndCancellationAfterTheFirstSend(string kind, bool canceled)
        {
            using (var transport = new MutationTransport(failure: canceled ? "canceled" : "network"))
            {
                Assert.Null(InvokeMutation(transport, kind, Id, out var error));

                var suffix = canceled ? " was canceled or timed out." : " failed.";
                Assert.Equal(OperationName(kind) + " request" + suffix, error);
                AssertWire(transport, kind);
            }
        }

        private static DepotMutationResponse InvokeMutation(MutationTransport transport, string kind, string id,
            out string error)
        {
            switch (kind)
            {
                case "delete": return transport.Manager.DeleteDepotJob(id, out error);
                case "job": return transport.Manager.UpdateDepotJob(id, out error);
                case "depot": return transport.Manager.UpdateDepot(id, Name, out error);
                case "territory": return transport.Manager.CreateDepotTerritory(TerritoryVendors, out error);
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static string OperationName(string kind)
        {
            switch (kind)
            {
                case "delete": return "Depot job deletion";
                case "job": return "Depot job update";
                case "depot": return "Depot update";
                case "territory": return "Depot territory creation";
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static void AssertWire(MutationTransport transport, string kind)
        {
            Assert.Equal(1, transport.SendCount);
            Assert.Equal(kind == "territory" ? "https://route4me.com" : "https://apps.route4me.com",
                transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Empty(transport.Uri.Fragment);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.False(transport.HasAccept);
            if (kind == "delete")
            {
                Assert.Equal(HttpMethod.Delete, transport.Method);
                Assert.Equal("/depots/api/v0.1/jobs/" + EscapedId, transport.Uri.AbsolutePath);
                AssertQueryAuthentication(transport);
                Assert.False(transport.HasContent);
                return;
            }

            Assert.Equal("multipart/form-data", transport.RequestMediaType);
            Assert.False(string.IsNullOrEmpty(transport.Boundary));
            Assert.Contains("--" + transport.Boundary + "--", transport.SerializedForm);
            if (kind == "territory")
            {
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal("/depot.php/territory/api/v1.0/territory/", transport.Uri.AbsolutePath);
                AssertQueryAuthentication(transport);
                Assert.Equal(TerritoryVendors, transport.Form["vendors"]);
                Assert.False(transport.Form.ContainsKey("api_key"));
                return;
            }

            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal("/depots/api/v0.1/" + kind + "/" + EscapedId, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Query);
            Assert.Equal(FixtureKey, transport.Form["api_key"]);
        }

        private static void AssertQueryAuthentication(MutationTransport transport)
        {
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Single(query.AllKeys);
            Assert.Equal(FixtureKey, Assert.Single(query.GetValues("api_key")));
        }

        private static void AssertForm(MutationTransport transport, Dictionary<string, string> expected)
        {
            Assert.Equal(expected.Keys.OrderBy(key => key).ToArray(), transport.Form.Keys.OrderBy(key => key).ToArray());
            foreach (var field in expected)
                Assert.Equal(field.Value, transport.Form[field.Key]);
        }

        private sealed class MutationTransport : HttpMessageHandler
        {
            private readonly HttpClient _client;
            private readonly int _status;
            private readonly byte[] _body;
            private readonly string _contentType;
            private readonly string _failure;

            internal MutationTransport(int status = 200, byte[] body = null, string contentType = "application/octet-stream",
                string key = FixtureKey, string failure = null)
            {
                _status = status;
                _body = body;
                _contentType = contentType;
                _failure = failure;
                _client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: null, depotJobClientOverride: _client);
            }

            internal Route4MeManager Manager { get; }
            internal int SendCount { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal bool HasContent { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasAccept { get; private set; }
            internal string RequestMediaType { get; private set; }
            internal string Boundary { get; private set; }
            internal string SerializedForm { get; private set; }
            internal Dictionary<string, string> Form { get; } = new Dictionary<string, string>();
            internal Stream ResponseStream { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                SendCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasContent = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasAccept = request.Headers.Accept.Count != 0;
                if (request.Content is MultipartFormDataContent multipart)
                {
                    RequestMediaType = multipart.Headers.ContentType.MediaType;
                    Boundary = multipart.Headers.ContentType.Parameters.Single(p => p.Name == "boundary").Value.Trim('"');
                    SerializedForm = await multipart.ReadAsStringAsync().ConfigureAwait(false);
                    foreach (var part in multipart)
                    {
                        var field = part.Headers.ContentDisposition;
                        if (field.DispositionType != "form-data" || field.FileName != null || field.FileNameStar != null ||
                            part.Headers.ContentType != null)
                            throw new InvalidOperationException("Unexpected multipart term.");

                        Form.Add(field.Name.Trim('"'), await part.ReadAsStringAsync().ConfigureAwait(false));
                    }
                }

                if (_failure == "canceled") throw new OperationCanceledException("fixture-private");
                if (_failure == "network") throw new HttpRequestException("fixture-private " + FixtureKey);

                var response = new HttpResponseMessage((HttpStatusCode)_status);
                response.Headers.Location = new Uri("https://example.invalid/unused");
                response.Headers.TryAddWithoutValidation("X-Fixture-Response", new[] { "first", "second" });
                if (_body != null)
                {
                    ResponseStream = new MemoryStream(_body);
                    response.Content = new StreamContent(ResponseStream);
                    response.Content.Headers.ContentType = new MediaTypeHeaderValue(_contentType);
                    response.Content.Headers.TryAddWithoutValidation("X-Fixture-Content", "one");
                }

                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) _client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
