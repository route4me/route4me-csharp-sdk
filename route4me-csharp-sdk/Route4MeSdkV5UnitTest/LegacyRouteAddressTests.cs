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
    public class LegacyRouteAddressTests
    {
        private const string RouteId = " synthetic route +&/?#雪 ";
        private const string ApiKey = "synthetic-key +/?%26&#雪";
        private const long DestinationId = long.MaxValue;
        private const string Fixture = "{\"route_destination_id\":9223372036854775807," +
            "\"is_visited\":false,\"manifest\":{\"items\":[],\"units\":0,\"confirmed\":null}," +
            "\"notes\":[{\"note_id\":9007199254740993,\"route_destination_id\":9223372036854775807," +
            "\"ts_added\":1700000000,\"extra\":\"2030-01-01T12:00:00Z\"}]," +
            "\"extra\":{\"text\":\"雪\",\"measure\":0.1234567890123456789012345678}}";

        [Theory]
        [InlineData(null, "fr-FR", 200)]
        [InlineData(true, "ar-SA", 200)]
        [InlineData(false, "fi-FI", 202)]
        public void ReadsTheCompleteAddressWithAnOptionalNotesFlag(bool? includeNotes, string culture, int status)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new AddressTransport(Fixture, status))
                {
                    var address = transport.Manager.GetLegacyRouteAddress(RouteId, DestinationId, out var error, includeNotes);
                    Assert.Empty(error);
                    Assert.NotNull(address);
                    Assert.Equal(DestinationId, (long)address["route_destination_id"]);
                    Assert.False((bool)address["is_visited"]);
                    var note = Assert.Single((JArray)address["notes"]);
                    Assert.Equal(9007199254740993L, (long)note["note_id"]);
                    Assert.Equal(DestinationId, (long)note["route_destination_id"]);
                    Assert.Equal(1700000000L, (long)note["ts_added"]);
                    Assert.Equal(JTokenType.String, note["extra"].Type);
                    Assert.Equal("2030-01-01T12:00:00Z", (string)note["extra"]);
                    Assert.Empty((JArray)address["manifest"]["items"]);
                    Assert.Equal(0, (int)address["manifest"]["units"]);
                    Assert.Equal(JTokenType.Null, address["manifest"]["confirmed"].Type);
                    Assert.Equal("雪", (string)address["extra"]["text"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)address["extra"]["measure"]);
                    transport.AssertSingleRequest(includeNotes);
                    Assert.False(transport.ResponseStream.CanRead);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Theory]
        [InlineData(null, DestinationId)]
        [InlineData("", DestinationId)]
        [InlineData(" \t", DestinationId)]
        [InlineData(RouteId, 0L)]
        [InlineData(RouteId, -1L)]
        public void RequiresAnExplicitRouteAndPositiveDestination(string routeId, long destinationId)
        {
            using (var transport = new AddressTransport(Fixture))
            {
                Assert.Null(transport.Manager.GetLegacyRouteAddress(routeId, destinationId, out var error));
                Assert.Equal("A route ID and positive route destination ID are required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        public void RequiresAConfiguredApiKey(string key)
        {
            using (var transport = new AddressTransport(Fixture, key: key))
            {
                Assert.Null(transport.Manager.GetLegacyRouteAddress(RouteId, DestinationId, out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(302)]
        [InlineData(307)]
        [InlineData(401)]
        [InlineData(500)]
        public void NonSuccessStatusesReturnFixedErrorsWithoutASecondRequest(int status)
        {
            using (var transport = new AddressTransport("synthetic suppressed status detail", status))
            {
                Assert.Null(transport.Manager.GetLegacyRouteAddress(RouteId, DestinationId, out var error));
                Assert.Equal("Legacy route address request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                transport.AssertSingleRequest(null);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null, 204)]
        [InlineData("", 200)]
        [InlineData(" \r\n ", 200)]
        [InlineData("null", 200)]
        public void EmptyAndJsonNullSuccessReturnNull(string body, int status)
        {
            using (var transport = new AddressTransport(body, status))
            {
                Assert.Null(transport.Manager.GetLegacyRouteAddress(RouteId, DestinationId, out var error));
                Assert.Empty(error);
                transport.AssertSingleRequest(null);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("false")]
        [InlineData("{\"synthetic-suppressed\":]}")]
        [InlineData("{} trailing")]
        public void InvalidObjectsReturnFixedParsingErrors(string body)
        {
            using (var transport = new AddressTransport(body))
            {
                Assert.Null(transport.Manager.GetLegacyRouteAddress(RouteId, DestinationId, out var error));
                Assert.Equal("Legacy route address response was not a JSON object.", error);
                transport.AssertSingleRequest(null);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("network", "request failed.")]
        [InlineData("read", "request failed.")]
        [InlineData("timeout", "request was canceled or timed out.")]
        public void TransportFailuresReturnFixedErrors(string failure, string expected)
        {
            using (var transport = new AddressTransport(Fixture, failure: failure))
            {
                Assert.Null(transport.Manager.GetLegacyRouteAddress(RouteId, DestinationId, out var error));
                Assert.Equal("Legacy route address " + expected, error);
                transport.AssertSingleRequest(null);
                if (failure == "read") Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallingContext()
        {
            using (var transport = new AddressTransport(Fixture))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var address = transport.Manager.GetLegacyRouteAddress(RouteId, DestinationId, out var error);
                        return Tuple.Create(address, error);
                    }
                    finally
                    {
                        SynchronizationContext.SetSynchronizationContext(previous);
                    }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.Equal(DestinationId, (long)task.Result.Item1["route_destination_id"]);
                Assert.Empty(task.Result.Item2);
                transport.AssertSingleRequest(null);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingAddressAndNotesReadsKeepTheirTypedResults(bool notesOnly)
        {
            const int id = 41;
            const string routeId = "synthetic-typed-route";
            const string key = "synthetic-typed-key";
            const string receipt = "{\"route_destination_id\":41,\"notes\":[{\"note_id\":7,\"contents\":\"Synthetic note\"}]}";
            using (var transport = new AddressTransport(receipt, key: key))
            {
                if (notesOnly)
                {
                    var notes = transport.Manager.GetAddressNotes(new NoteParameters
                    {
                        RouteId = routeId,
                        AddressId = id
                    }, out var error);
                    Assert.Empty(error);
                    Assert.Equal(7, Assert.Single(notes).NoteId);
                }
                else
                {
                    var address = transport.Manager.GetAddress(new AddressParameters
                    {
                        RouteId = routeId,
                        RouteDestinationId = id
                    }, out var error);
                    Assert.Empty(error);
                    Assert.Equal<int?>(id, address.RouteDestinationId);
                }
                Assert.Equal(1, transport.Calls);
                Assert.Equal(1, transport.TypedAcquisitions);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api.v4/address.php", transport.Uri.AbsolutePath);
                Assert.Equal(routeId, query["route_id"]);
                Assert.Equal("41", query["route_destination_id"]);
                Assert.Equal(notesOnly ? "1" : "0", query["notes"]);
            }
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class FailingResponseStream : MemoryStream
        {
            public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            {
                return Task.FromException(new IOException("synthetic suppressed response read error"));
            }
        }

        private sealed class AddressTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string body;
            private readonly int status;
            private readonly string failure;
            private bool disposed;
            private HttpContent requestContent;
            private string accept;
            private bool hasAuthorization;
            private bool hasCookie;

            internal AddressTransport(string body, int status = 200, string key = ApiKey, string failure = null)
            {
                this.body = body;
                this.status = status;
                this.failure = failure;
                client = HttpClientHolderManager.CreateHttpClient("https://api.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Manager = new Route4MeManager(AcquireTypedClient, client, key);
            }

            internal Route4MeManager Manager { get; }
            internal int Calls { get; private set; }
            internal int TypedAcquisitions { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal void AssertSingleRequest(bool? notes)
            {
                Assert.Equal(1, Calls);
                Assert.Equal(0, TypedAcquisitions);
                Assert.Equal(HttpMethod.Get, Method);
                Assert.Equal("https://api.route4me.com", Uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal("/api.v4/address.php", Uri.AbsolutePath);
                Assert.Empty(Uri.Fragment);
                Assert.Null(requestContent);
                Assert.Equal("application/json", accept);
                Assert.False(hasAuthorization);
                Assert.False(hasCookie);
                Assert.Equal(TimeSpan.FromMinutes(30), client.Timeout);

                var query = HttpUtility.ParseQueryString(Uri.Query, Encoding.UTF8);
                Assert.Equal(notes.HasValue ? 4 : 3, query.Count);
                var key = query.GetValues("api_key");
                Assert.True(key?.Length == 1 && key[0] == ApiKey, "Expected one correctly encoded API key.");
                Assert.Equal(RouteId, Assert.Single(query.GetValues("route_id")));
                Assert.Equal(DestinationId.ToString(CultureInfo.InvariantCulture),
                    Assert.Single(query.GetValues("route_destination_id")));
                if (notes.HasValue) Assert.Equal(notes.Value ? "1" : "0", Assert.Single(query.GetValues("notes")));
                else Assert.Null(query.GetValues("notes"));
            }

            private HttpClientHolder AcquireTypedClient(string address)
            {
                TypedAcquisitions++;
                return new HttpClientHolder(client, address);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Uri = request.RequestUri;
                Method = request.Method;
                requestContent = request.Content;
                accept = request.Headers.Accept.ToString();
                hasAuthorization = request.Headers.Authorization != null;
                hasCookie = request.Headers.Contains("Cookie");
                await Task.Yield();

                if (failure == "network") throw new HttpRequestException("synthetic suppressed network error");
                if (failure == "timeout") throw new OperationCanceledException("synthetic suppressed timeout");
                var response = new HttpResponseMessage((HttpStatusCode)status) { RequestMessage = request };
                if (status >= 300 && status < 400) response.Headers.Location = new Uri("https://example.invalid/");
                if (body != null)
                {
                    ResponseStream = failure == "read" ? new FailingResponseStream() :
                        new MemoryStream(Encoding.UTF8.GetBytes(body));
                    response.Content = new StreamContent(ResponseStream);
                }
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposed) return;
                disposed = true;
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
