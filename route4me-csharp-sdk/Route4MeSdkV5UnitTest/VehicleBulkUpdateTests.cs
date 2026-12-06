using System;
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
    public class VehicleBulkUpdateTests
    {
        private const string VehicleId = "0123456789ABCDEF0123456789ABCDEF";
        private const string OtherVehicleId = "fedcba9876543210fedcba9876543210";
        private const string Key = "fixture /?&=#%+ 雪";

        [Fact]
        public void PostsExactVehicleObjectsAndPreservesTheRawAcknowledgment()
        {
            const string raw = " \n{\"status\":false,\"job_id\":\"example-job\",\"extra\":" +
                "{\"count\":9007199254740993,\"precise\":1.2300,\"date\":\"2030-01-02T03:04:05Z\",\"nullable\":null}}\t ";
            var updates = new JArray(
                new JObject
                {
                    ["vehicle_id"] = VehicleId,
                    ["vehicle_alias"] = "Fixture /+ 雪",
                    ["vehicle_type_id"] = "van",
                    ["is_operational"] = false,
                    ["vehicle_model_year"] = 0,
                    ["vehicle_cost_new"] = 0.1234567890123456789012345678m,
                    ["license_end_date"] = JValue.CreateNull()
                },
                new JObject { ["vehicle_id"] = OtherVehicleId, ["vehicle_type_id"] = 0 },
                new JObject { ["vehicle_id"] = VehicleId, ["vehicle_model"] = "" });
            var original = updates.DeepClone();

            using (var transport = new BulkTransport(raw, configure: response =>
            {
                response.Headers.Location = new Uri("https://example.invalid/not-followed");
                response.Headers.TryAddWithoutValidation("X-Job-Id", "example-job");
                response.Headers.TryAddWithoutValidation("X-Response-Metadata", new[] { "first", "second" });
                response.Content.Headers.TryAddWithoutValidation("X-Content-Metadata", "future");
            }))
            {
                var result = transport.Manager.BulkUpdateVehicles(updates, out var error);

                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal(raw, result.RawBody);
                Assert.Equal("https://example.invalid/not-followed", Assert.Single(result.Headers["location"]));
                Assert.Equal("example-job", Assert.Single(result.Headers["X-JOB-ID"]));
                Assert.Equal(new[] { "first", "second" }, result.Headers["x-response-metadata"]);
                Assert.Equal("future", Assert.Single(result.Headers["X-Content-Metadata"]));
                Assert.Null(updates.Parent);
                Assert.True(JToken.DeepEquals(original, updates));
                var body = JsonConvert.DeserializeObject<JObject>(transport.Body, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
                Assert.Single(body.Properties());
                Assert.True(JToken.DeepEquals(original, body["vehicles"]));
                AssertRequest(transport);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void KeepsAnAcceptedResponseWithoutContent(string payload)
        {
            using (var transport = new BulkTransport(payload))
            {
                var result = transport.Manager.BulkUpdateVehicles(OneUpdate(), out var error);

                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Empty(result.RawBody);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(200)]
        [InlineData(201)]
        [InlineData(204)]
        [InlineData(307)]
        [InlineData(406)]
        public void Requires202AndReportsStatusWithoutEchoingRequestOrResponse(int status)
        {
            using (var transport = new BulkTransport("fixture-private " + Key, status, configure: response =>
                response.Headers.Location = new Uri("https://example.invalid/not-followed")))
            {
                Assert.Null(transport.Manager.BulkUpdateVehicles(OneUpdate(), out var error));
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Equal("Vehicle bulk update request failed (HTTP " + status + ").",
                    Assert.Single(error.Messages["Error"]));
                AssertRequest(transport);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("[]")]
        [InlineData("[null]")]
        [InlineData("[7]")]
        [InlineData("[{}]")]
        [InlineData("[{\"vehicle_id\":null}]")]
        [InlineData("[{\"vehicle_id\":7}]")]
        [InlineData("[{\"vehicle_id\":\"\"}]")]
        [InlineData("[{\"vehicle_id\":\"01234567-89AB-CDEF-0123-456789ABCDEF\"}]")]
        [InlineData("[{\"vehicle_id\":\"Z123456789ABCDEF0123456789ABCDEF\"}]")]
        public void RejectsMissingOrUnsupportedVehicleIdsBeforeSending(string payload)
        {
            using (var transport = new BulkTransport("{}"))
            {
                var updates = payload == null ? null : JArray.Parse(payload);
                Assert.Null(transport.Manager.BulkUpdateVehicles(updates, out var error));
                Assert.False(error.Status);
                if (updates == null || updates.Count == 0)
                    Assert.Contains("Supply at least one vehicle update.", Assert.Single(error.Messages["Error"]));
                else
                    Assert.Contains("Each vehicle update must contain a 32-character hexadecimal vehicle_id.",
                        Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(false, "Vehicle bulk update request failed.")]
        [InlineData(true, "Vehicle bulk update request was canceled or timed out.")]
        public void ReportsTransportErrorsWithNoRetry(bool canceled, string expected)
        {
            using (var transport = new BulkTransport(null, failure: canceled ? "canceled" : "network"))
            {
                Assert.Null(transport.Manager.BulkUpdateVehicles(OneUpdate(), out var error));
                Assert.Equal(expected, Assert.Single(error.Messages["Error"]));
                AssertRequest(transport);
            }
        }

        private static JArray OneUpdate()
        {
            return new JArray(new JObject { ["vehicle_id"] = VehicleId, ["vehicle_alias"] = "Fixture" });
        }

        private static void AssertRequest(BulkTransport transport)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https://wh.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/modules/api/v5.0/vehicles/bulk/update", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.ContentType);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.True(transport.CanBeCanceled);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Single(query.AllKeys);
            Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class BulkTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly int status;
            private readonly string payload;
            private readonly string failure;
            private readonly Action<HttpResponseMessage> configure;

            internal BulkTransport(string payload, int status = 202, string failure = null,
                Action<HttpResponseMessage> configure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                this.configure = configure;
                client = new HttpClient(this, disposeHandler: false)
                {
                    BaseAddress = new Uri("https://wh.route4me.com"),
                    Timeout = System.Threading.Timeout.InfiniteTimeSpan
                };
                Manager = new Route4MeManagerV5(Key, _ => throw new InvalidOperationException("Unexpected transport."),
                    null, null, null, client);
            }

            internal Route4MeManagerV5 Manager { get; }
            internal int Calls { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string ContentType { get; private set; }
            internal string Body { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool CanBeCanceled { get; private set; }
            internal Stream ResponseStream { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                Uri = request.RequestUri;
                ContentType = request.Content?.Headers.ContentType?.ToString();
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                CanBeCanceled = cancellationToken.CanBeCanceled;
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                if (failure == "network")
                    throw new HttpRequestException("fixture-private " + Uri.Query);

                var response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
                }
                configure?.Invoke(response);
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
