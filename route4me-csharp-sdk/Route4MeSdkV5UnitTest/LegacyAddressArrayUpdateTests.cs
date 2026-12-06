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
using Route4MeSDK.DataTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyAddressArrayUpdateTests
    {
        private const string Key = "fixture-key +/?&#% 雪";
        private const string Route = "fixture-route +/?&#% 雪";
        private const long Destination = 9007199254740993L;

        [Theory]
        [InlineData("omitted")]
        [InlineData("null")]
        [InlineData("object")]
        public void PreservesCallerPropertiesAndOwnership(string parameters)
        {
            var changes = new JObject
            {
                ["addresses"] = new JArray(new JObject
                {
                    ["route_destination_id"] = long.MaxValue,
                    ["address"] = "Fixture café 北",
                    ["is_visited"] = false,
                    ["sequence_no"] = 0,
                    ["custom_data"] = new JObject
                    {
                        ["amount"] = 0.1234567890123456789012345678m,
                        ["values"] = new JArray(false, 0, null, "", new JObject(), new JArray())
                    }
                }),
                ["route_id"] = "fixture-body-route",
                ["future"] = "2026-01-02T03:04:05Z"
            };
            if (parameters == "null") changes["parameters"] = JValue.CreateNull();
            if (parameters == "object") changes["parameters"] = new JObject
            {
                ["optimize"] = "fixture-rule", ["enabled"] = false, ["count"] = 0, ["optional"] = null
            };
            var owner = new JObject { ["changes"] = changes };
            var parent = changes.Parent;
            var addresses = changes["addresses"];
            var nested = addresses[0]["custom_data"];
            var before = changes.ToString(Formatting.None);
            using (var transport = new UpdateTransport(Bytes("json")))
            {
                var result = transport.Manager.UpdateRouteAddressWithAddresses(Route, Destination, changes, out var error);
                Assert.Empty(error);
                Assert.Equal(Bytes("json"), result);
                Assert.Equal(before, transport.Body);
                Assert.Equal(before, changes.ToString(Formatting.None));
                Assert.Same(changes, owner["changes"]);
                Assert.Same(parent, changes.Parent);
                Assert.Same(addresses, changes["addresses"]);
                Assert.Same(nested, addresses[0]["custom_data"]);
                transport.AssertUpdateRequest();
                Assert.False(transport.RequestStream.CanRead);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("fr-FR", long.MaxValue)]
        [InlineData("ar-SA", 9007199254740993L)]
        [InlineData("tr-TR", 1L)]
        public void SendsFullWidthTargetsAndAnExplicitEmptyArray(string culture, long destination)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                using (var transport = new UpdateTransport(Array.Empty<byte>()))
                {
                    Assert.Empty(transport.Manager.UpdateRouteAddressWithAddresses(Route, destination,
                        Changes(), out var error));
                    Assert.Empty(error);
                    Assert.Equal("{\"addresses\":[]}", transport.Body);
                    transport.AssertUpdateRequest(destination: destination);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAnExplicitRoute(string route)
        {
            using (var transport = new UpdateTransport(null))
            {
                Assert.Null(transport.Manager.UpdateRouteAddressWithAddresses(route, Destination, Changes(), out var error));
                Assert.Equal("A route ID and positive route destination ID are required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(-1L)]
        [InlineData(long.MinValue)]
        public void RequiresAPositiveDestination(long destination)
        {
            using (var transport = new UpdateTransport(null))
            {
                Assert.Null(transport.Manager.UpdateRouteAddressWithAddresses(Route, destination, Changes(), out var error));
                Assert.Equal("A route ID and positive route destination ID are required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("null-object")]
        [InlineData("absent")]
        [InlineData("null-array")]
        [InlineData("object")]
        [InlineData("string")]
        public void RequiresAnExplicitAddressesArray(string shape)
        {
            JObject changes = new JObject();
            if (shape == "null-object") changes = null;
            if (shape == "null-array") changes["addresses"] = JValue.CreateNull();
            if (shape == "object") changes["addresses"] = new JObject();
            if (shape == "string") changes["addresses"] = "[]";
            using (var transport = new UpdateTransport(null))
            {
                Assert.Null(transport.Manager.UpdateRouteAddressWithAddresses(Route, Destination, changes, out var error));
                Assert.Equal("A JSON request containing an addresses array is required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredKey(string key)
        {
            using (var transport = new UpdateTransport(null, key: key))
            {
                Assert.Null(transport.Manager.UpdateRouteAddressWithAddresses(Route, Destination, Changes(), out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("fixture%26other%3Dvalue", "fixture%26route%3Dvalue")]
        [InlineData("fixture&other=value+/?#雪", "  fixture&route=value+/?#雪  ")]
        public void EncodesKeyAndRouteAsSeparateSingleValues(string key, string route)
        {
            using (var transport = new UpdateTransport(Array.Empty<byte>(), key: key))
            {
                Assert.Empty(transport.Manager.UpdateRouteAddressWithAddresses(route, Destination, Changes(), out var error));
                Assert.Empty(error);
                transport.AssertUpdateRequest(key, route);
            }
        }

        [Theory]
        [InlineData(200, "json")]
        [InlineData(200, "array")]
        [InlineData(200, "text")]
        [InlineData(200, "binary")]
        [InlineData(200, "malformed")]
        [InlineData(200, "empty")]
        [InlineData(200, "absent")]
        [InlineData(201, "json")]
        [InlineData(204, "absent")]
        public void ReturnsOpaqueSuccessfulBytesWithoutInferringAResult(int status, string kind)
        {
            var body = Bytes(kind);
            using (var transport = new UpdateTransport(body, status))
            {
                var result = transport.Manager.UpdateRouteAddressWithAddresses(Route, Destination, Changes(), out var error);
                Assert.Empty(error);
                Assert.NotNull(result);
                Assert.Equal(body ?? Array.Empty<byte>(), result);
                transport.AssertUpdateRequest();
                Assert.False(transport.RequestStream.CanRead);
                if (transport.ResponseContent != null) Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(400)]
        [InlineData(500)]
        public void HttpFailuresAreFixedAndDoNotRetryOrFollowRedirects(int status)
        {
            using (var transport = new UpdateTransport(Encoding.UTF8.GetBytes("fixture-private-body"), status))
            {
                Assert.Null(transport.Manager.UpdateRouteAddressWithAddresses(Route, Destination, Changes(), out var error));
                Assert.Equal("Route address array update request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                transport.AssertUpdateRequest();
                Assert.False(transport.RequestStream.CanRead);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("network", "Route address array update request failed.")]
        [InlineData("timeout", "Route address array update request was canceled or timed out.")]
        public void TransportFailuresAreFixedAndDisposeTheRequest(string failure, string expected)
        {
            using (var transport = new UpdateTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.UpdateRouteAddressWithAddresses(Route, Destination, Changes(), out var error));
                Assert.Equal(expected, error);
                transport.AssertUpdateRequest();
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallingContext()
        {
            using (var transport = new UpdateTransport(Bytes("binary"), asynchronous: true))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var result = transport.Manager.UpdateRouteAddressWithAddresses(Route, Destination, Changes(), out var error);
                        return Tuple.Create(result, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(previous); }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.Equal(Bytes("binary"), task.Result.Item1);
                Assert.Empty(task.Result.Item2);
                transport.AssertUpdateRequest();
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Fact]
        public void ExistingTypedDestinationUpdateKeepsItsFlatBodyAndResponse()
        {
            var body = Encoding.UTF8.GetBytes("{\"route_destination_id\":42,\"address\":\"Fixture address\"}");
            using (var transport = new UpdateTransport(body, key: "fixture-key"))
            {
                var address = new Address
                {
                    RouteId = "fixture-route",
                    RouteDestinationId = 42,
                    AddressString = "Fixture address",
                    SequenceNo = 1
                };
                var result = transport.Manager.UpdateRouteDestination(address, out var error);
                Assert.True(string.IsNullOrEmpty(error));
                Assert.Equal(42, result.RouteDestinationId);
                Assert.Equal("Fixture address", result.AddressString);
                Assert.Equal("Fixture address", address.AddressString);
                Assert.Equal(1, transport.Sends);
                Assert.Equal(HttpMethod.Put, transport.Method);
                Assert.Equal("/api.v4/address.php", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("fixture-route", query["route_id"]);
                Assert.Equal("42", query["route_destination_id"]);
                var sent = JObject.Parse(transport.Body);
                Assert.Equal("Fixture address", (string)sent["address"]);
                Assert.Null(sent["addresses"]);
                Assert.Null(sent["parameters"]);
            }
        }

        private static JObject Changes() => new JObject { ["addresses"] = new JArray() };

        private static byte[] Bytes(string kind)
        {
            switch (kind)
            {
                case "json": return Encoding.UTF8.GetBytes("{\"status\":false,\"future\":[null,0]}");
                case "array": return Encoding.UTF8.GetBytes("[false,0,null]");
                case "text": return Encoding.UTF8.GetBytes("Fixture receipt\r\n北");
                case "binary": return new byte[] { 0, 255, 128, 13, 10, 42 };
                case "malformed": return Encoding.UTF8.GetBytes("{\"fixture\":]}");
                case "empty": return Array.Empty<byte>();
                case "absent": return null;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class ObservedContent : StreamContent
        {
            internal ObservedContent(byte[] bytes) : base(new MemoryStream(bytes)) { }
            internal bool Disposed { get; private set; }
            protected override void Dispose(bool disposing)
            {
                if (disposing) Disposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class UpdateTransport : HttpMessageHandler
        {
            private readonly byte[] _body;
            private readonly int _status;
            private readonly string _failure;
            private readonly bool _asynchronous;
            private bool _disposed;
            private HttpResponseMessage _response;

            internal UpdateTransport(byte[] body, int status = 200, string key = Key,
                string failure = null, bool asynchronous = false)
            {
                _body = body;
                _status = status;
                _failure = failure;
                _asynchronous = asynchronous;
                Client = HttpClientHolderManager.CreateHttpClient("https://api.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Manager = new Route4MeManager(
                    _ => new HttpClientHolder(Client, "https://api.route4me.com"), Client, key);
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Body { get; private set; }
            internal string ContentType { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal Stream RequestStream { get; private set; }
            internal ObservedContent ResponseContent { get; private set; }

            internal void AssertUpdateRequest(string key = Key, string route = Route, long destination = Destination)
            {
                Assert.Equal(1, Sends);
                Assert.Equal(HttpMethod.Put, Method);
                Assert.Equal("https://api.route4me.com", Uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal("/api.v4/address.php", Uri.AbsolutePath);
                Assert.Empty(Uri.Fragment);
                Assert.Equal("application/json", ContentType);
                Assert.Equal("application/json", Accept);
                Assert.False(HasCookie);
                Assert.False(HasAuthorization);
                Assert.Equal(TimeSpan.FromMinutes(30), Client.Timeout);
                var query = HttpUtility.ParseQueryString(Uri.Query, Encoding.UTF8);
                Assert.Equal(3, query.Count);
                Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(route, Assert.Single(query.GetValues("route_id")));
                Assert.Equal(destination.ToString(CultureInfo.InvariantCulture),
                    Assert.Single(query.GetValues("route_destination_id")));
                Assert.Null(query["format"]);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                ContentType = request.Content.Headers.ContentType.ToString();
                Accept = request.Headers.Accept.ToString();
                HasCookie = request.Headers.Contains("Cookie");
                HasAuthorization = request.Headers.Authorization != null;
                if (_asynchronous) await Task.Yield();
                if (_failure == "network") throw new HttpRequestException("fixture-private-exception");
                if (_failure == "timeout") throw new OperationCanceledException("fixture-private-exception");
                _response = new HttpResponseMessage((HttpStatusCode)_status)
                {
                    RequestMessage = request,
                    ReasonPhrase = "fixture-private-reason"
                };
                if (_body != null) _response.Content = ResponseContent = new ObservedContent(_body);
                if (_status == 302 || _status == 307)
                    _response.Headers.Location = new Uri("https://example.invalid/not-followed");
                return _response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !_disposed)
                {
                    _disposed = true;
                    _response?.Dispose();
                    Client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
