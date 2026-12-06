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
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TelematicsGatewayConnectionVehiclesTests
    {
        private const string Host = "https://production-api-telematics.route4me.com";
        private const string ApiToken = "fixture +%2F/?&#= café 日本語";
        private const string ConnectionId = "../route/?+%2F# café 日本語";
        private const string Vehicles = "[{\"vehicle_id\":\"fixture-one\",\"vehicle_weight\":184467440737095516160," +
            "\"vehicle_location\":\"fixture-location\",\"custom_data\":{\"date\":\"2030-01-02T03:04:05Z\"," +
            "\"precision\":0.1234567890123456789012345678,\"unknown\":[0,false,null]}},{\"vehicle_id\":\"fixture-two\"}]";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void ReadsTheCompleteVehicleArrayWithOnlyTheGatewayToken(string name)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                using (var transport = new ConnectionVehiclesTransport(Vehicles))
                {
                    var response = transport.Manager.GetTelematicsGatewayConnectionVehicles(ApiToken, ConnectionId,
                        out var error);

                    Assert.Equal(string.Empty, error);
                    Assert.Equal(2, response.Count);
                    Assert.Equal("fixture-one", (string)response[0]["vehicle_id"]);
                    Assert.Equal("fixture-location", (string)response[0]["vehicle_location"]);
                    Assert.Equal("184467440737095516160", response[0]["vehicle_weight"].ToString(Formatting.None));
                    var custom = response[0]["custom_data"];
                    Assert.Equal(JTokenType.String, custom["date"].Type);
                    Assert.Equal("2030-01-02T03:04:05Z", (string)custom["date"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)custom["precision"]);
                    Assert.False((bool)custom["unknown"][1]);
                    Assert.Equal(JTokenType.Null, custom["unknown"][2].Type);
                    Assert.Equal("fixture-two", (string)response[1]["vehicle_id"]);
                    Assert.False(transport.ResponseStream.CanRead);
                    AssertRequest(transport, Uri.EscapeDataString(ConnectionId));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Fact]
        public void EmptyVehicleArrayRemainsAValidSuccess()
        {
            using (var transport = new ConnectionVehiclesTransport("[]"))
            {
                Assert.Empty(transport.Manager.GetTelematicsGatewayConnectionVehicles(ApiToken, "fixture", out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, "fixture");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void MissingApiTokensAreRejectedBeforeSending(string token)
        {
            using (var transport = new ConnectionVehiclesTransport("[]"))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayConnectionVehicles(token, "fixture", out var error));
                Assert.Equal("A telematics gateway API token is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData(".")]
        [InlineData("..")]
        public void MissingAndDotConnectionTokensAreRejectedBeforeSending(string connectionToken)
        {
            using (var transport = new ConnectionVehiclesTransport("[]"))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayConnectionVehicles(ApiToken, connectionToken,
                    out var error));
                Assert.Equal("A telematics connection token other than a dot segment is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(302, "fixture-secret", null, "Legacy telematics gateway request failed (HTTP 302).")]
        [InlineData(403, "fixture-secret", null, "Legacy telematics gateway request failed (HTTP 403).")]
        [InlineData(200, "{", null, "Legacy telematics gateway returned invalid linked vehicle JSON.")]
        [InlineData(200, "{\"data\":[]}", null, "Legacy telematics gateway returned invalid linked vehicle JSON.")]
        [InlineData(200, "[]", "network", "Legacy telematics gateway request failed.")]
        [InlineData(200, "[]", "canceled", "Legacy telematics gateway request was canceled or timed out.")]
        public void FailuresNeverExposeEitherTokenOrTheResponseBody(int status, string payload, string failure,
            string expected)
        {
            using (var transport = new ConnectionVehiclesTransport(payload, (HttpStatusCode)status, failure))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayConnectionVehicles(ApiToken, "fixture", out var error));
                Assert.Equal(expected, error);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
                AssertRequest(transport, "fixture");
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void EmptyAndNullRepliesReturnWithoutAParsingError(string payload)
        {
            using (var transport = new ConnectionVehiclesTransport(payload))
            {
                Assert.Null(transport.Manager.GetTelematicsGatewayConnectionVehicles(ApiToken, "fixture", out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, "fixture");
            }
        }

        private static void AssertRequest(ConnectionVehiclesTransport transport, string escapedConnectionToken)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(Host, transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/api/connections/" + escapedConnectionToken + "/vehicles", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal("api_token", Assert.Single(query.AllKeys));
            Assert.Equal(ApiToken, Assert.Single(query.GetValues("api_token")));
        }

        private sealed class ConnectionVehiclesTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly string failure;

            internal ConnectionVehiclesTransport(string payload, HttpStatusCode status = HttpStatusCode.OK,
                string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false);
                Manager = new Route4MeManager("fixture-manager-key",
                    _ => throw new InvalidOperationException("Unexpected SDK transport."), null, null, client);
            }

            internal Route4MeManager Manager { get; }
            internal int Calls { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasBody { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal Stream ResponseStream { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                if (failure == "network")
                    throw new HttpRequestException("fixture-secret " + request.RequestUri.Query);

                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                var response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                if (status == HttpStatusCode.Found)
                    response.Headers.Location = new Uri("https://offline.invalid/never-follow");
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
