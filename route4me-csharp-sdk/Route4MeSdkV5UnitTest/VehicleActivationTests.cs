using System;
using System.Collections.Generic;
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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleActivationTests
    {
        private const string FirstId = "B97C3EEE6997A58B70C06E60EA0E5CF9";
        private const string SecondId = "abcd1234abcd1234abcd1234abcd1234";
        private const string ActivationPath = "/modules/api/v5.0/vehicles/bulk/activate";
        private const string SyncPath = "/modules/api/v5.0/vehicles/sync/pending";

        [Theory]
        [InlineData("external_telematics_vehicle_ids", false)]
        [InlineData("external_telematics_vehicle_id", true)]
        public void SyncSendsThePublishedVehicleBodyAndPreservesTheCompleteReply(string externalIdField, bool stringContent)
        {
            const string apiKey = "fixture+literal%20&key#";
            var vehicle = new JObject
            {
                ["vehicle_alias"] = "Example telematics vehicle 東",
                ["r4m_telematics_gateway_connection_id"] = 9007199254740993L,
                ["r4m_telematics_gateway_vehicle_id"] = 2,
                [externalIdField] = 3
            };
            var original = vehicle.ToString(Formatting.None);
            const string payload = "{\"vehicle_id\":\"fixture-created\",\"vehicle_alias\":\"Example telematics vehicle 東\"," +
                "\"r4m_telematics_gateway_connection_id\":9007199254740993,\"update_timestamp\":\"2030-01-02T03:04:05Z\"," +
                "\"additional\":{\"amount\":0.1234567890123456789012345678,\"tags\":[false,null]}}";
            using (var transport = new ActivationTransport(200, payload, stringContent, apiKey))
            {
                var result = transport.Manager.SyncPendingTelematicsData(vehicle, out var error);

                Assert.Null(error);
                Assert.Equal("fixture-created", (string)result["vehicle_id"]);
                Assert.Equal("Example telematics vehicle 東", (string)result["vehicle_alias"]);
                Assert.Equal(9007199254740993L, (long)result["r4m_telematics_gateway_connection_id"]);
                Assert.Equal(JTokenType.String, result["update_timestamp"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", (string)result["update_timestamp"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["additional"]["amount"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[false,null]"), result["additional"]["tags"]));
                Assert.Equal(original, vehicle.ToString(Formatting.None));
                AssertSyncRequest(transport, original, apiKey);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Fact]
        public void SyncKeepsOptionalVehicleFieldsAndExplicitNulls()
        {
            var vehicle = new JObject
            {
                ["vehicle_alias"] = "Example truck",
                ["vehicle_vin"] = "fixture-vin",
                ["vehicle_reg_state_id"] = 0,
                ["vehicle_reg_country_id"] = 223,
                ["vehicle_license_plate"] = "",
                ["vehicle_type_id"] = "pickup_truck",
                ["vehicle_make"] = "Ford",
                ["vehicle_model_year"] = 2020,
                ["vehicle_model"] = JValue.CreateNull(),
                ["vehicle_year_acquired"] = 2022,
                ["fuel_type"] = "diesel",
                ["r4m_telematics_gateway_connection_id"] = 1,
                ["r4m_telematics_gateway_vehicle_id"] = 2
            };
            using (var transport = new ActivationTransport(200, "{}", apiKey: ""))
            {
                Assert.NotNull(transport.Manager.SyncPendingTelematicsData(vehicle, out var error));
                Assert.Null(error);
                AssertSyncRequest(transport, vehicle.ToString(Formatting.None), "");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{\"api_key\":null}")]
        [InlineData("{\"api_token\":null}")]
        [InlineData("{\"vendor_api_key\":null}")]
        [InlineData("{\"password\":null}")]
        [InlineData("{\"vehicle_alias\":{}}")]
        [InlineData("{\"r4m_telematics_gateway_connection_id\":\"1\"}")]
        public void RejectsUnsupportedSyncInputBeforeTransport(string payload)
        {
            using (var transport = new ActivationTransport())
            {
                var vehicle = payload == null ? null : JObject.Parse(payload);
                Assert.Null(transport.Manager.SyncPendingTelematicsData(vehicle, out var error));

                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData(200, "null")]
        [InlineData(200, "")]
        [InlineData(200, " \r\n\t")]
        [InlineData(204, null)]
        public void SyncHandlesEmptySuccessfulReplies(int status, string payload)
        {
            using (var transport = new ActivationTransport(status, payload))
            {
                Assert.Null(transport.Manager.SyncPendingTelematicsData(new JObject(), out var error));
                Assert.Null(error);
                AssertSyncRequest(transport, "{}");
            }
        }

        [Theory]
        [InlineData(406, "{\"messages\":{\"vehicle_alias\":[\"Invalid alias\"]}}", "vehicle_alias", "Invalid alias")]
        [InlineData(500, "Fixture service error", "Response", "Fixture service error")]
        [InlineData(200, "{\"vehicle_id\":]", "Error", null)]
        [InlineData(200, "[]", "Error", null)]
        public void SyncReportsHttpAndJsonErrorsWithoutRetrying(int status, string payload, string key, string expected)
        {
            using (var transport = new ActivationTransport(status, payload))
            {
                Assert.Null(transport.Manager.SyncPendingTelematicsData(new JObject(), out var error));

                Assert.False(error.Status);
                if (status >= 400) Assert.Equal(status, error.Code);
                var message = Assert.Single(error.Messages[key]);
                Assert.False(string.IsNullOrEmpty(message));
                if (expected != null) Assert.Equal(expected, message);
                AssertSyncRequest(transport, "{}");
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("unavailable")]
        [InlineData("canceled")]
        public void SyncDisposesRequestContentOnTransportFailures(string failure)
        {
            using (var transport = new ActivationTransport(failure: failure))
            {
                Assert.Null(transport.Manager.SyncPendingTelematicsData(new JObject(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertSyncRequest(transport, "{}");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("accepted")]
        public void AcceptsOnlyTheAcknowledgementAndSendsTheExactVehicleArray(string payload)
        {
            var ids = new[] { FirstId, SecondId, FirstId };
            using (var transport = new ActivationTransport(202, payload))
            {
                var accepted = transport.Manager.ActivateVehicles(ids, out var error);

                Assert.Null(error);
                Assert.True(accepted.Status);
                Assert.Equal(202, accepted.Code);
                Assert.Equal(new[] { FirstId, SecondId, FirstId }, ids);
                AssertActivationRequest(transport, ids);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        public static IEnumerable<object[]> InvalidBatches()
        {
            yield return new object[] { null };
            yield return new object[] { Array.Empty<string>() };
            yield return new object[] { new string[] { null } };
            yield return new object[] { new[] { "" } };
            yield return new object[] { new[] { "too-short" } };
            yield return new object[] { new[] { FirstId, new string('x', 32) } };
        }

        [Theory]
        [MemberData(nameof(InvalidBatches))]
        public void RejectsInvalidVehicleBatchesBeforeAcquiringTransport(string[] ids)
        {
            using (var transport = new ActivationTransport())
            {
                Assert.Null(transport.Manager.ActivateVehicles(ids, out var error));
                Assert.False(error.Status);
                Assert.Contains("32 hexadecimal", Assert.Single(error.Messages["Error"]));
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("")]
        [InlineData(null)]
        public void EncodesConfiguredKeyOnceAndOmitsMissingKeys(string apiKey)
        {
            using (var transport = new ActivationTransport(apiKey: apiKey))
            {
                var ids = new[] { FirstId };
                Assert.Equal(202, transport.Manager.ActivateVehicles(ids, out var error).Code);
                Assert.Null(error);
                AssertActivationRequest(transport, ids, apiKey);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RetainsStructured406ErrorsWithAndWithoutResponseStreaming(bool stringContent)
        {
            using (var transport = new ActivationTransport(406,
                "{\"status\":false,\"code\":406,\"messages\":{\"vehicle_ids\":[\"Fixture rejected\"]}}", stringContent))
            {
                var ids = new[] { FirstId };
                Assert.Null(transport.Manager.ActivateVehicles(ids, out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["vehicle_ids"]));
                AssertActivationRequest(transport, ids);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(200)]
        [InlineData(201)]
        [InlineData(204)]
        public void UnexpectedSuccessStatusesAreNotAcknowledgements(int status)
        {
            using (var transport = new ActivationTransport(status))
            {
                var ids = new[] { FirstId };
                Assert.Null(transport.Manager.ActivateVehicles(ids, out var error));
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Contains("HTTP 202", Assert.Single(error.Messages["Error"]));
                AssertActivationRequest(transport, ids);
            }
        }

        [Theory]
        [InlineData(406, "{\"validation_errors\":{\"vehicle_ids\":[\"Fixture invalid\"]}}")]
        [InlineData(500, "Fixture service error")]
        public void PreservesOtherHttpErrorsAndDoesNotRetry(int status, string payload)
        {
            using (var transport = new ActivationTransport(status, payload))
            {
                var ids = new[] { FirstId };
                Assert.Null(transport.Manager.ActivateVehicles(ids, out var error));
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                AssertActivationRequest(transport, ids);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("unavailable")]
        [InlineData("canceled")]
        public void DisposesRequestContentOnTransportFailures(string failure)
        {
            using (var transport = new ActivationTransport(failure: failure))
            {
                var ids = new[] { FirstId };
                Assert.Null(transport.Manager.ActivateVehicles(ids, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertActivationRequest(transport, ids);
            }
        }

        private static void AssertSyncRequest(ActivationTransport transport, string body, string apiKey = "fixture-key")
        {
            AssertVehiclePost(transport, SyncPath, apiKey);
            Assert.Equal(body, transport.RequestBody);
        }

        private static void AssertActivationRequest(ActivationTransport transport, string[] ids,
            string apiKey = "fixture-key")
        {
            AssertVehiclePost(transport, ActivationPath, apiKey);
            var body = JObject.Parse(transport.RequestBody);
            Assert.Single(body.Properties());
            Assert.Equal(ids, Assert.IsType<JArray>(body["vehicle_ids"]).ToObject<string[]>());
        }

        private static void AssertVehiclePost(ActivationTransport transport, string path, string apiKey)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.True(transport.WasCancellable);
            Assert.False(transport.RequestStream.CanRead);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey))
                Assert.Empty(query.AllKeys);
            else
            {
                Assert.Single(query.AllKeys);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class ActivationTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly int status;
            private readonly string payload;
            private readonly bool stringContent;
            private readonly string failure;
            private HttpResponseMessage response;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string RequestBody { get; private set; }
            internal string MediaType { get; private set; }
            internal string Charset { get; private set; }
            internal bool WasCancellable { get; private set; }
            internal Stream RequestStream { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal ActivationTransport(int status = 202, string payload = null, bool stringContent = false,
                string apiKey = "fixture-key", string failure = null)
            {
                this.status = status;
                this.payload = payload;
                this.stringContent = stringContent;
                this.failure = failure;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5(apiKey, authority =>
                {
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-vehicle-activation.invalid");
                });
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                WasCancellable = cancellationToken.CanBeCanceled;
                MediaType = request.Content.Headers.ContentType?.MediaType;
                Charset = request.Content.Headers.ContentType?.CharSet;
                RequestBody = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                if (failure == "unavailable") throw new HttpRequestException("Fixture transport failure.");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);

                response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload != null)
                {
                    if (stringContent) response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                    else
                    {
                        ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                        response.Content = new StreamContent(ResponseStream);
                    }
                }
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
