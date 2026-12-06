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
using Route4MeSDK.DataTypes.V5;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleBulkLifecycleTests
    {
        private const string VehicleId = "0123456789ABCDEF0123456789ABCDEF";
        private const string OtherVehicleId = "fedcba9876543210fedcba9876543210";
        private const string Key = "fixture %26/?&=#%+ 雪";

        [Theory]
        [InlineData("deactivate")]
        [InlineData("restore")]
        [InlineData("delete")]
        public void PostsOnlyIndexedVehicleIdsAndReturnsTheCompleteAcknowledgment(string action)
        {
            const string payload = "{\"status\":false,\"job_id\":\"example-job\",\"future\":{" +
                "\"count\":9007199254740993,\"ratio\":1.123456789012345678901234567," +
                "\"date\":\"2030-01-02T03:04:05Z\",\"items\":[null]}}";
            using (var transport = new LifecycleTransport(payload))
            {
                var ids = new[] { VehicleId, OtherVehicleId, VehicleId };
                var acknowledgment = transport.Submit(action, ids, out var error);

                Assert.Null(error);
                Assert.NotNull(acknowledgment);
                Assert.False((bool)acknowledgment["status"]);
                Assert.Equal("example-job", (string)acknowledgment["job_id"]);
                Assert.Equal(9007199254740993L, (long)acknowledgment["future"]["count"]);
                Assert.Equal(1.123456789012345678901234567m, (decimal)acknowledgment["future"]["ratio"]);
                Assert.Equal(JTokenType.String, acknowledgment["future"]["date"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", (string)acknowledgment["future"]["date"]);
                Assert.Equal(JTokenType.Null, acknowledgment["future"]["items"][0].Type);
                transport.AssertSingleRequest(action, ids);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void AcceptsAnEmptyJsonObject()
        {
            using (var transport = new LifecycleTransport("{}"))
            {
                var acknowledgment = transport.Submit("restore", new[] { VehicleId }, out var error);
                Assert.Null(error);
                Assert.Empty(acknowledgment);
                transport.AssertSingleRequest("restore", new[] { VehicleId });
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("[]")]
        [InlineData("[null]")]
        [InlineData("[\"\"]")]
        [InlineData("[\"01234567-89AB-CDEF-0123-456789ABCDEF\"]")]
        [InlineData("[\"Z123456789ABCDEF0123456789ABCDEF\"]")]
        [InlineData("[\"" + VehicleId + "\",\"0123456789ABCDEF0123456789ABCDE \"]")]
        public void RejectsMissingOrInvalidSelectionsBeforeTouchingTransport(string json)
        {
            using (var transport = new LifecycleTransport("{}"))
            {
                var ids = JsonConvert.DeserializeObject<string[]>(json);
                foreach (var action in new[] { "deactivate", "restore", "delete" })
                {
                    Assert.Null(transport.Submit(action, ids, out var error));
                    Assert.False(error.Status);
                    Assert.Contains(ids == null || ids.Length == 0 ? "Supply at least one vehicle ID." :
                        "Each vehicle ID must be a 32-character hexadecimal string.", Assert.Single(error.Messages["Error"]));
                }
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(200)]
        [InlineData(204)]
        [InlineData(307)]
        [InlineData(404)]
        [InlineData(406)]
        public void RequiresDirect202AndDiscardsErrorDiagnostics(int status)
        {
            using (var transport = new LifecycleTransport(Key + VehicleId, status))
            {
                Assert.Null(transport.Submit("delete", new[] { VehicleId }, out var error));
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Equal("Vehicle bulk request failed (HTTP " + status.ToString(CultureInfo.InvariantCulture) + ").",
                    Assert.Single(error.Messages["Error"]));
                transport.AssertSingleRequest("delete", new[] { VehicleId });
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("null")]
        [InlineData("[{\"job_id\":\"example-job\"}]")]
        [InlineData("{\"job_id\":\"" + VehicleId)]
        public void RequiresAnAcknowledgmentObjectAndSanitizesMalformedResponses(string payload)
        {
            using (var transport = new LifecycleTransport(payload))
            {
                Assert.Null(transport.Submit("restore", new[] { VehicleId }, out var error));
                Assert.False(error.Status);
                Assert.Equal("Vehicle bulk request did not return a JSON acknowledgment.", Assert.Single(error.Messages["Error"]));
                transport.AssertSingleRequest("restore", new[] { VehicleId });
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false, "Vehicle bulk request failed.")]
        [InlineData(true, "Vehicle bulk request was canceled or timed out.")]
        public void TransportFailuresDoNotLeakCredentialsOrRetry(bool canceled, string message)
        {
            using (var transport = new LifecycleTransport(null, failure: canceled ? "canceled" : "network"))
            {
                Assert.Null(transport.Submit("deactivate", new[] { VehicleId }, out var error));
                Assert.False(error.Status);
                Assert.Equal(message, Assert.Single(error.Messages["Error"]));
                transport.AssertSingleRequest("deactivate", new[] { VehicleId });
            }
        }

        private sealed class LifecycleTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly Route4MeManagerV5 manager;
            private readonly string payload;
            private readonly int status;
            private readonly string failure;
            private Uri uri;
            private HttpMethod method;
            private bool hasContent;
            private bool hasCredentials;
            private bool canBeCanceled;

            internal int Calls { get; private set; }
            internal Stream ResponseStream { get; private set; }

            internal LifecycleTransport(string payload, int status = 202, string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, disposeHandler: false)
                {
                    BaseAddress = new Uri("https://wh.route4me.com"), Timeout = System.Threading.Timeout.InfiniteTimeSpan
                };
                manager = new Route4MeManagerV5(Key, _ => throw new InvalidOperationException("Unexpected transport."),
                    null, null, null, client);
            }

            internal JObject Submit(string action, string[] ids, out ResultResponse error)
            {
                switch (action)
                {
                    case "deactivate": return manager.BulkDeactivateVehicles(ids, out error);
                    case "restore": return manager.BulkRestoreVehicles(ids, out error);
                    case "delete": return manager.BulkDeleteVehicles(ids, out error);
                    default: throw new ArgumentOutOfRangeException(nameof(action));
                }
            }

            internal void AssertSingleRequest(string action, string[] ids)
            {
                Assert.Equal(1, Calls);
                Assert.Equal(HttpMethod.Post, method);
                Assert.Equal("https://wh.route4me.com", uri.GetLeftPart(UriPartial.Authority));
                Assert.Equal("/modules/api/v5.0/vehicles/bulk/" + action, uri.AbsolutePath);
                Assert.Empty(uri.UserInfo);
                Assert.Empty(uri.Fragment);
                Assert.False(hasContent);
                Assert.False(hasCredentials);
                Assert.True(canBeCanceled);
                var query = HttpUtility.ParseQueryString(uri.Query, Encoding.UTF8);
                Assert.Equal(ids.Length + 1, query.Count);
                Assert.Equal(Key, Assert.Single(query.GetValues("api_key")));
                for (var index = 0; index < ids.Length; index++)
                    Assert.Equal(ids[index], Assert.Single(query.GetValues("vehicle_ids[" +
                        index.ToString(CultureInfo.InvariantCulture) + "]")));
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                uri = request.RequestUri;
                method = request.Method;
                hasContent = request.Content != null;
                hasCredentials = request.Headers.Authorization != null || request.Headers.Contains("Cookie");
                canBeCanceled = cancellationToken.CanBeCanceled;
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                if (failure == "network") throw new HttpRequestException(uri.ToString());

                var response = new HttpResponseMessage((HttpStatusCode)status);
                response.Headers.Location = new Uri("https://example.invalid/not-followed");
                if (payload != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
                }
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
