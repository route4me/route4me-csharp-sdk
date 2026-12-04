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
    public class LegacyDriverListTests
    {
        private const string ApiKey = "fixture-key";
        private const string DriversPath = "/api/drivers/view_drivers.php";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesDriverRowsAndAdditionalMixedValues(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "[{\"driver_id\":\"00042\",\"driver_alias\":\"Fixture café 日本語\"," +
                    "\"driver_email\":\"driver@example.invalid\",\"future\":{\"created\":\"2030-01-01T10:15:30+02:00\"," +
                    "\"amount\":0.1234567890123456789012345678,\"values\":[null,0,false,{},[]]}}," +
                    "{\"driver_id\":9007199254740993,\"driver_alias\":null,\"driver_email\":\"\",\"enabled\":false},null]";
                using (var transport = new DriverTransport(payload))
                {
                    var result = transport.Manager.ViewDrivers(out var error);
                    Assert.Equal(string.Empty, error);
                    var rows = Assert.IsType<JArray>(result);
                    Assert.Equal(3, rows.Count);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                    Assert.Equal("00042", (string)rows[0]["driver_id"]);
                    Assert.Equal("Fixture café 日本語", (string)rows[0]["driver_alias"]);
                    Assert.Equal("driver@example.invalid", (string)rows[0]["driver_email"]);
                    Assert.Equal(JTokenType.String, rows[0]["future"]["created"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)rows[0]["future"]["amount"]);
                    Assert.Equal(9007199254740993L, (long)rows[1]["driver_id"]);
                    Assert.Equal(JTokenType.Null, rows[1]["driver_alias"].Type);
                    Assert.Equal(string.Empty, (string)rows[1]["driver_email"]);
                    Assert.False((bool)rows[1]["enabled"]);
                    Assert.Equal(JTokenType.Null, rows[2].Type);
                    AssertDriverRequest(transport);
                    Assert.True(transport.Stream.WasDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{}")]
        [InlineData("{\"data\":[{\"driver_id\":\"fixture-driver\"}],\"status\":false,\"extra\":null}")]
        [InlineData("null")]
        [InlineData("true")]
        [InlineData("42")]
        [InlineData("\"2030-01-01T10:15:30+02:00\"")]
        [InlineData("[null,false,0,\"fixture\",{},[]]")]
        public void PreservesJsonWithoutAssumingAnArrayEnvelope(string payload)
        {
            using (var transport = new DriverTransport(payload))
            {
                var result = transport.Manager.ViewDrivers(out var error);
                Assert.Equal(string.Empty, error);
                Assert.NotNull(result);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                if (payload == "null") Assert.Equal(JTokenType.Null, result.Type);
                AssertDriverRequest(transport);
                Assert.True(transport.Stream.WasDisposed);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptyBodiesReturnNullWithoutAnError(string payload)
        {
            using (var transport = new DriverTransport(payload))
            {
                Assert.Null(transport.Manager.ViewDrivers(out var error));
                Assert.Equal(string.Empty, error);
                AssertDriverRequest(transport);
                Assert.True(transport.Stream.WasDisposed);
            }
        }

        [Theory]
        [InlineData("{\"private\":\"fixture-private\",\"broken\":]}")]
        [InlineData("not-json-fixture-private")]
        [InlineData("[\"fixture-private")]
        public void InvalidJsonUsesAFixedErrorWithoutResponseValues(string payload)
        {
            using (var transport = new DriverTransport(payload))
            {
                Assert.Null(transport.Manager.ViewDrivers(out var error));
                Assert.Equal("Legacy drivers response was not valid JSON.", error);
                Assert.DoesNotContain("fixture-private", error);
                AssertDriverRequest(transport);
                Assert.True(transport.Stream.WasDisposed);
            }
        }

        [Theory]
        [InlineData(400)]
        [InlineData(403)]
        [InlineData(500)]
        public void HttpFailuresUseTheRequestErrorWithoutResponseValues(int status)
        {
            using (var transport = new DriverTransport("{\"error\":\"fixture-private\"}", status: status))
            {
                Assert.Null(transport.Manager.ViewDrivers(out var error));
                Assert.Equal("Legacy drivers request failed.", error);
                Assert.DoesNotContain("fixture-private", error);
                AssertDriverRequest(transport);
            }
        }

        [Theory]
        [InlineData("network")]
        [InlineData("canceled")]
        public void TransportFailuresDoNotExposeTheRequestUri(string failure)
        {
            using (var transport = new DriverTransport("[]", failure))
            {
                Assert.Null(transport.Manager.ViewDrivers(out var error));
                Assert.Equal("Legacy drivers request failed.", error);
                Assert.DoesNotContain(ApiKey, error);
                Assert.DoesNotContain("https://", error);
                AssertDriverRequest(transport);
            }
        }

        [Fact]
        public void ExistingGetUsersKeepsItsV4ResultsEnvelope()
        {
            using (var transport = new DriverTransport("{\"results\":[{\"member_id\":\"fixture-user\"}]}"))
            {
                var result = transport.Manager.GetUsers(new GenericParameters(), out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal("fixture-user", Assert.Single(result.Results).MemberId);
                AssertRequest(transport, "https://api.route4me.com", "/api.v4/user.php", 1);
            }
        }

        [Fact]
        public void ExistingMemberUsersKeepsItsPaginationAndBareArray()
        {
            using (var transport = new DriverTransport("[{\"member_id\":\"fixture-user\"}]"))
            {
                var result = transport.Manager.ListMemberUsers(25, 7, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal("fixture-user", (string)Assert.Single(result)["member_id"]);
                AssertRequest(transport, "https://api.route4me.com", "/api/member/view_users.php", 3);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("25", query["limit"]);
                Assert.Equal("7", query["offset"]);
            }
        }

        [Fact]
        public void ExistingV5TeamUsersKeepsItsOwnEndpoint()
        {
            using (var transport = new DriverTransport("[]"))
            {
                var manager = new Route4MeManagerV5(ApiKey, transport.Acquire);
                Assert.Empty(manager.GetTeamMembers(out var error));
                Assert.Null(error);
                AssertRequest(transport, "https://wh.route4me.com", "/modules/api/v5.0/team/users", 1);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertDriverRequest(DriverTransport transport)
        {
            AssertRequest(transport, "https://api.route4me.com", DriversPath, 1);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Null(query["limit"]);
            Assert.Null(query["offset"]);
            Assert.Null(query["drivers_only"]);
        }

        private static void AssertRequest(DriverTransport transport, string authority, string path, int queryCount)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(authority, transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            Assert.Null(transport.Authorization);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(queryCount, query.Count);
            Assert.Equal(ApiKey, query["api_key"]);
        }

        private sealed class DriverTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly int status;
            private HttpResponseMessage response;
            internal Route4MeManager Manager { get; }
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal string Accept;
            internal string Authorization;
            internal TrackingStream Stream;

            internal DriverTransport(string payload, string failure = null, int status = 200)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                Manager = new Route4MeManager(ApiKey, Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new ForwardingHandler(this));
                return new HttpClientHolder(Client, "offline-driver-list.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                Authorization = request.Headers.Authorization?.ToString();
                if (failure == "network") throw new HttpRequestException("fixture-private " + request.RequestUri);
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                Stream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage((HttpStatusCode)status) { Content = new StreamContent(Stream) };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); Client?.Dispose(); }
                base.Dispose(disposing);
            }

            private sealed class ForwardingHandler : HttpMessageHandler
            {
                private readonly DriverTransport owner;
                internal ForwardingHandler(DriverTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool WasDisposed;
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) WasDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
