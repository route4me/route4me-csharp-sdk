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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleAssignmentTests
    {
        private const string VehicleId = "B97C3EEE6997A58B70C06E60EA0E5CF9";
        private const long MemberId = 9007199254740993L;
        private const long ExpiresAt = 4102444800L;
        private const string Envelope = "{\"data\":[{\"vehicle_id\":\"" + VehicleId +
            "\",\"assigned_member_id\":9007199254740993,\"expires_at\":\"2100-01-01T00:00:00Z\"," +
            "\"extra\":{\"amount\":12.3456789012345678901234567,\"flag\":false}},null]," +
            "\"future\":{\"value\":null}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsNumericFieldsAndRetainsTheCurrentEnvelope(string cultureName)
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var request = NewRequest();
                using (var transport = new AssignmentTransport(Envelope))
                {
                    var response = transport.Manager.AssignVehicleToMember(request, out var error);

                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(Envelope), response));
                    Assert.Equal(MemberId, response["data"][0]["assigned_member_id"].Value<long>());
                    Assert.Equal(JTokenType.String, response["data"][0]["expires_at"].Type);
                    Assert.Equal(12.3456789012345678901234567m,
                        response["data"][0]["extra"]["amount"].Value<decimal>());
                    Assert.Equal(JTokenType.Null, response["data"][1].Type);
                    var body = AssertRequest(transport);
                    Assert.Equal(3, body.Count);
                    AssertNumericFields(body, MemberId, ExpiresAt);
                    Assert.Equal(VehicleId, request.VehicleId);
                    Assert.Equal((long?)MemberId, request.AssignedMemberId);
                    Assert.Equal((long?)ExpiresAt, request.ExpiresAt);
                    Assert.Null(request.VehicleLicensePlate);
                    Assert.Null(request.AcceptingNewTasks);
                    Assert.Null(request.ForceAssignment);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void PreservesOptionalFalseTrueAndEmptyPlate(bool acceptingNewTasks, bool forceAssignment)
        {
            var request = NewRequest();
            request.VehicleLicensePlate = string.Empty;
            request.AcceptingNewTasks = acceptingNewTasks;
            request.ForceAssignment = forceAssignment;
            using (var transport = new AssignmentTransport(Envelope))
            {
                Assert.NotNull(transport.Manager.AssignVehicleToMember(request, out var error));
                Assert.Null(error);
                var body = AssertRequest(transport);
                Assert.Equal(6, body.Count);
                Assert.Equal(string.Empty, body["vehicle_license_plate"].Value<string>());
                Assert.Equal(acceptingNewTasks, body["accepting_new_tasks"].Value<bool>());
                Assert.Equal(forceAssignment, body["force-assignment"].Value<bool>());
                Assert.Equal(JTokenType.Boolean, body["accepting_new_tasks"].Type);
                Assert.Equal(JTokenType.Boolean, body["force-assignment"].Type);
                Assert.Equal((bool?)acceptingNewTasks, request.AcceptingNewTasks);
                Assert.Equal((bool?)forceAssignment, request.ForceAssignment);
            }
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(long.MaxValue)]
        public void PreservesZeroAndInt64NumericValues(long value)
        {
            var request = NewRequest();
            request.VehicleId = VehicleId.ToLowerInvariant();
            request.AssignedMemberId = value;
            request.ExpiresAt = value;
            using (var transport = new AssignmentTransport("[]"))
            {
                Assert.NotNull(transport.Manager.AssignVehicleToMember(request, out var error));
                Assert.Null(error);
                var body = AssertRequest(transport, request.VehicleId);
                AssertNumericFields(body, value, value);
            }
        }

        [Fact]
        public void RetainsTheOlderBareArrayWithoutSelectingOneRow()
        {
            const string payload = "[{\"vehicle_id\":\"" + VehicleId +
                "\",\"expires_at\":\"2100-01-01T00:00:00Z\",\"original_member_id\":42," +
                "\"assigned_member_id\":9007199254740993},{\"vehicle_id\":\"another-fixture\",\"extra\":null}]";
            using (var transport = new AssignmentTransport(payload))
            {
                var response = transport.Manager.AssignVehicleToMember(NewRequest(), out var error);
                Assert.Null(error);
                Assert.Equal(2, Assert.IsType<JArray>(response).Count);
                Assert.True(JToken.DeepEquals(Parse(payload), response));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \r\n ")]
        public void EmptyBodiesReturnNoJsonWithoutInventingSuccess(string payload)
        {
            using (var transport = new AssignmentTransport(payload))
            {
                Assert.Null(transport.Manager.AssignVehicleToMember(NewRequest(), out var error));
                Assert.Null(error);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void JsonNullRemainsANullValuedToken()
        {
            using (var transport = new AssignmentTransport("null"))
            {
                var response = transport.Manager.AssignVehicleToMember(NewRequest(), out var error);
                Assert.Null(error);
                Assert.NotNull(response);
                Assert.Equal(JTokenType.Null, response.Type);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"data\":[]}")]
        public void EmptyCollectionsKeepTheirWireShape(string payload)
        {
            using (var transport = new AssignmentTransport(payload))
            {
                var response = transport.Manager.AssignVehicleToMember(NewRequest(), out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), response));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("null-request")]
        [InlineData("null-vehicle")]
        [InlineData("empty-vehicle")]
        [InlineData("invalid-vehicle")]
        [InlineData("hyphenated-vehicle")]
        [InlineData("missing-member")]
        [InlineData("missing-expiration")]
        [InlineData("negative-member")]
        [InlineData("negative-expiration")]
        public void RejectsInvalidRequiredFieldsBeforeTransport(string scenario)
        {
            var request = NewRequest();
            switch (scenario)
            {
                case "null-request": request = null; break;
                case "null-vehicle": request.VehicleId = null; break;
                case "empty-vehicle": request.VehicleId = string.Empty; break;
                case "invalid-vehicle": request.VehicleId = "Z97C3EEE6997A58B70C06E60EA0E5CF9"; break;
                case "hyphenated-vehicle": request.VehicleId = "B97C3EEE-6997-A58B-70C0-6E60EA0E5CF9"; break;
                case "missing-member": request.AssignedMemberId = null; break;
                case "missing-expiration": request.ExpiresAt = null; break;
                case "negative-member": request.AssignedMemberId = -1; break;
                case "negative-expiration": request.ExpiresAt = -1; break;
            }

            using (var transport = new AssignmentTransport(Envelope))
            {
                Assert.Null(transport.Manager.AssignVehicleToMember(request, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.NotEmpty(Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.Handler.RequestCount);
            }
        }

        [Theory]
        [InlineData(404, false)]
        [InlineData(406, true)]
        [InlineData(500, false)]
        [InlineData(500, true)]
        public void PreservesStructuredAndRawHttpErrors(int status, bool structured)
        {
            const string payload = "{\"status\":false,\"messages\":{\"fixture\":[\"Rejected\"]}}";
            using (var transport = new AssignmentTransport(payload, (HttpStatusCode)status,
                stringContent: !structured))
            {
                Assert.Null(transport.Manager.AssignVehicleToMember(NewRequest(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (structured) Assert.Equal("Rejected", Assert.Single(error.Messages["fixture"]));
                else Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                AssertRequest(transport);
            }
        }

        [Fact]
        public void PreservesTransportErrors()
        {
            using (var transport = new AssignmentTransport("{}", transportFailure: true))
            {
                Assert.Null(transport.Manager.AssignVehicleToMember(NewRequest(), out var error));
                Assert.NotNull(error);
                Assert.Contains("Fixture transport failed", Assert.Single(error.Messages["Error"]));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("not-json")]
        [InlineData("[")]
        [InlineData("{\"data\":]")]
        public void ReportsMalformedJson(string payload)
        {
            using (var transport = new AssignmentTransport(payload))
            {
                Assert.Null(transport.Manager.AssignVehicleToMember(NewRequest(), out var error));
                Assert.NotNull(error);
                Assert.NotEmpty(Assert.Single(error.Messages["Error"]));
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExistingTemporaryVehicleMethodKeepsItsStringBodyAndObjectResponse()
        {
            const string payload = "{\"vehicle_id\":\"" + VehicleId +
                "\",\"vehicle_license_plate\":\"TEST123\",\"assigned_member_id\":\"42\"," +
                "\"expires_at\":\"4102444800\",\"force-assignment\":false}";
            var request = new VehicleTemporary
            {
                VehicleId = VehicleId,
                VehicleLicensePlate = "TEST123",
                AssignedMemberId = "42",
                ExpiresAt = "4102444800",
                ForceAssignment = false
            };
            using (var transport = new AssignmentTransport(payload))
            {
                var response = transport.Manager.CreateTemporaryVehicle(request, out var error);
                Assert.Null(error);
                Assert.Equal(VehicleId, response.VehicleId);
                Assert.Equal("TEST123", response.VehicleLicensePlate);
                Assert.Equal("42", response.AssignedMemberId);
                Assert.Equal("4102444800", response.ExpiresAt);
                Assert.Equal(false, response.ForceAssignment);
                var body = AssertRequest(transport);
                Assert.Equal(5, body.Count);
                Assert.Equal(JTokenType.String, body["assigned_member_id"].Type);
                Assert.Equal(JTokenType.String, body["expires_at"].Type);
                Assert.Equal("42", body["assigned_member_id"].Value<string>());
                Assert.Equal("4102444800", body["expires_at"].Value<string>());
                Assert.Equal(false, body["force-assignment"].Value<bool>());
            }
        }

        private static VehicleAssignmentRequest NewRequest()
        {
            return new VehicleAssignmentRequest
            {
                VehicleId = VehicleId,
                AssignedMemberId = MemberId,
                ExpiresAt = ExpiresAt
            };
        }

        private static void AssertNumericFields(JObject body, long memberId, long expiresAt)
        {
            Assert.Equal(JTokenType.Integer, body["assigned_member_id"].Type);
            Assert.Equal(JTokenType.Integer, body["expires_at"].Type);
            Assert.Equal(memberId, body["assigned_member_id"].Value<long>());
            Assert.Equal(expiresAt, body["expires_at"].Value<long>());
        }

        private static JObject AssertRequest(AssignmentTransport transport, string vehicleId = VehicleId)
        {
            var handler = transport.Handler;
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, handler.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, handler.Method);
            Assert.Equal("/modules/api/v5.0/vehicles/assign", handler.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, handler.RequestUri.Fragment);
            Assert.Equal("application/json", handler.ContentType);
            Assert.Equal("application/json", handler.Accept);
            var query = HttpUtility.ParseQueryString(handler.RequestUri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            var body = JObject.Parse(handler.Body);
            Assert.Equal(vehicleId, body["vehicle_id"].Value<string>());
            return body;
        }

        private static JToken Parse(string payload)
        {
            using (var text = new StringReader(payload))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class AssignmentTransport : IDisposable
        {
            private readonly HttpClient client;
            internal RecordingHandler Handler { get; }
            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount { get; private set; }
            internal string Authority { get; private set; }

            internal AssignmentTransport(string payload, HttpStatusCode status = HttpStatusCode.OK,
                bool stringContent = false, bool transportFailure = false)
            {
                Handler = new RecordingHandler(payload, status, stringContent, transportFailure);
                client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", Handler);
                Manager = new Route4MeManagerV5("fixture-key", authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-vehicle-assignment.invalid");
                });
            }

            public void Dispose()
            {
                Handler.Response?.Dispose();
                client.Dispose();
            }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly bool stringContent;
            private readonly bool transportFailure;

            internal RecordingHandler(string payload, HttpStatusCode status, bool stringContent, bool transportFailure)
            {
                this.payload = payload;
                this.status = status;
                this.stringContent = stringContent;
                this.transportFailure = transportFailure;
            }

            internal int RequestCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal string ContentType { get; private set; }
            internal string Accept { get; private set; }
            internal string Body { get; private set; }
            internal HttpResponseMessage Response { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Accept = request.Headers.Accept.ToString();
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (transportFailure) throw new HttpRequestException("Fixture transport failed");
                Response = new HttpResponseMessage(status)
                {
                    Content = stringContent
                        ? (HttpContent)new StringContent(payload, Encoding.UTF8, "application/json")
                        : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Response;
            }
        }
    }
}
