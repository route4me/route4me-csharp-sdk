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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleCapacityProfileUpdateTests
    {
        private const string CapacityCollectionPath = "/modules/api/v5.0/vehicle-capacity-profiles";
        private const string CapacityPath = CapacityCollectionPath + "/";
        private const string ProfileJson = "{\"vehicle_capacity_profile_id\":9007199254740993," +
            "\"root_member_id\":9223372036854775806,\"name\":\"Café capacity 東\"," +
            "\"max_volume\":null,\"max_weight\":0.1234567890123456789012345678," +
            "\"max_items_number\":0,\"max_revenue\":0,\"deleted_at\":null," +
            "\"created_at\":\"2026-12-01T10:15:30Z\",\"updated_at\":\"2026-12-04T10:15:30+02:00\"," +
            "\"max_volume_unit\":\"cu m\",\"max_weight_unit\":\"kg\",\"future\":{\"values\":[null,false,0,[],{}]}}";

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CreateSendsCollectionJsonAndPreservesCompleteResponse(bool envelope)
        {
            const string key = "fixture&literal%20+key#";
            var payload = envelope ? "{\"data\":" + ProfileJson + ",\"extra\":null}" : ProfileJson;
            var profile = new JObject
            {
                ["name"] = "Café capacity 東",
                ["max_volume"] = 25m,
                ["max_volume_unit"] = "m3",
                ["max_weight"] = JValue.CreateNull(),
                ["max_weight_unit"] = "kg",
                ["max_items_number"] = 9007199254740993L,
                ["max_revenue"] = 0m,
                ["future"] = new JObject { ["enabled"] = false }
            };
            var original = profile.ToString(Formatting.None);
            using (var transport = new ProfileTransport(payload, apiKey: key, useStringContent: envelope))
            {
                var result = transport.Manager.CreateVehicleCapacityProfile(profile, out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                var row = envelope ? (JObject)result["data"] : result;
                Assert.Equal(9007199254740993L, (long)row["vehicle_capacity_profile_id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)row["max_weight"]);
                Assert.Equal(JTokenType.String, row["updated_at"].Type);
                transport.AssertRequest(CapacityCollectionPath, "POST", "application/json", "utf-8", key);
                Assert.Equal(original, transport.Body);
                Assert.Equal(original, profile.ToString(Formatting.None));
                Assert.True(transport.Response.Disposed);
                Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"max_weight\":0}")]
        public void CreateLetsApiValidateEmptyOrPartialObjects(string requestBody)
        {
            const string payload = "{\"status\":false,\"messages\":{\"name\":[\"Name is required\"]}}";
            using (var transport = new ProfileTransport(payload, "406", useStringContent: true))
            {
                var profile = (JObject)ParseJson(requestBody);
                Assert.Null(transport.Manager.CreateVehicleCapacityProfile(profile, out var error));

                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Name is required", Assert.Single(error.Messages["name"]));
                Assert.True(JToken.DeepEquals(profile, ParseJson(transport.Body)));
                transport.AssertRequest(CapacityCollectionPath, "POST", "application/json", "utf-8");
                Assert.True(transport.Response.Disposed);
            }
        }

        [Fact]
        public void CreateRejectsNullBeforeRequest()
        {
            using (var transport = new ProfileTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateVehicleCapacityProfile(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("profile", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("{\"data\":null}")]
        public void CreateHandlesEmptyOrJsonNullResponse(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var result = transport.Manager.CreateVehicleCapacityProfile(new JObject(), out var error);

                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                transport.AssertRequest(CapacityCollectionPath, "POST", "application/json", "utf-8");
            }
        }

        [Theory]
        [InlineData("404", "Fixture service error", 404)]
        [InlineData("500-stream", "Fixture service error", 500)]
        [InlineData("malformed", "{", 0)]
        [InlineData("array", "[]", 0)]
        [InlineData("transport", "", 0)]
        [InlineData("canceled", "", 0)]
        public void CreateReportsRequestAndParsingFailures(string failure, string payload, int statusCode)
        {
            using (var transport = new ProfileTransport(payload, failure))
            {
                Assert.Null(transport.Manager.CreateVehicleCapacityProfile(new JObject(), out var error));

                Assert.False(error.Status);
                if (statusCode != 0)
                {
                    Assert.Equal(statusCode, error.Code);
                    Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                }
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                }
                transport.AssertRequest(CapacityCollectionPath, "POST", "application/json", "utf-8");
            }
        }

        [Fact]
        public void CreateVehicleProfileKeepsItsSeparateEndpointAndModel()
        {
            using (var transport = new ProfileTransport("{\"vehicle_profile_id\":42,\"name\":\"Existing\"}"))
            {
                var result = transport.Manager.CreateVehicleProfile(new VehicleProfile { Name = "Existing" }, out var error);

                Assert.Null(error);
                Assert.Equal(42, result.VehicleProfileId);
                Assert.Equal("Existing", result.Name);
                transport.AssertRequest("/modules/api/v5.0/vehicle-profiles", "POST", "application/json");
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SendsOnlySuppliedFieldsWithJsonMediaType(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var changes = new JObject { ["name"] = "Café capacity 東" };
                var original = changes.ToString(Formatting.None);
                using (var transport = new ProfileTransport(ProfileJson))
                {
                    var result = transport.Manager.UpdateVehicleCapacityProfile(9007199254740993L, changes, out var error);
                    Assert.Null(error);
                    Assert.NotNull(result);
                    transport.AssertRequest(CapacityPath + "9007199254740993", "PATCH", "application/json", "utf-8");
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.Single(body.Properties());
                    Assert.Equal("Café capacity 東", (string)body["name"]);
                    Assert.Null(body["max_weight"]);
                    Assert.Null(body["vehicle_capacity_profile_id"]);
                    Assert.Equal(original, changes.ToString(Formatting.None));
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PreservesFullResponseAndPublishedEnvelope(bool envelope)
        {
            var payload = envelope ? "{\"data\":" + ProfileJson + ",\"extra\":null}" : ProfileJson;
            using (var transport = new ProfileTransport(payload))
            {
                var result = transport.Manager.UpdateVehicleCapacityProfile(42, new JObject { ["name"] = "Updated" }, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                var row = envelope ? (JObject)result["data"] : result;
                Assert.Equal(9007199254740993L, (long)row["vehicle_capacity_profile_id"]);
                Assert.Equal(9223372036854775806L, (long)row["root_member_id"]);
                Assert.Equal(JTokenType.Null, row["max_volume"].Type);
                Assert.Equal(0, (int)row["max_items_number"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)row["max_weight"]);
                Assert.Equal(JTokenType.String, row["updated_at"].Type);
                Assert.Equal("2026-12-04T10:15:30+02:00", (string)row["updated_at"]);
                transport.AssertRequest(CapacityPath + "42", "PATCH", "application/json", "utf-8");
            }
        }

        [Fact]
        public void PreservesExplicitEmptyNullAndNestedChanges()
        {
            var changes = new JObject
            {
                ["name"] = "",
                ["max_weight"] = JValue.CreateNull(),
                ["max_weight_unit"] = "kg",
                ["max_volume"] = 0m,
                ["max_volume_unit"] = "cu m",
                ["max_revenue"] = 123.45m,
                ["max_items_number"] = 9007199254740993L,
                ["future"] = new JObject { ["enabled"] = false, ["values"] = new JArray(0, null, "2026-12-04") }
            };
            var original = changes.ToString(Formatting.None);
            var nested = changes["future"];
            using (var transport = new ProfileTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateVehicleCapacityProfile(42, changes, out var error));
                Assert.Null(error);
                var body = ParseJson(transport.Body);
                Assert.True(JToken.DeepEquals(ParseJson(original), body));
                Assert.Equal(JTokenType.Null, body["max_weight"].Type);
                Assert.Equal(0, (int)body["max_volume"]);
                Assert.Equal(9007199254740993L, (long)body["max_items_number"]);
                Assert.Equal(original, changes.ToString(Formatting.None));
                Assert.Same(nested, changes["future"]);
                transport.AssertRequest(CapacityPath + "42", "PATCH", "application/json", "utf-8");
            }
        }

        [Fact]
        public void EmptyObjectIsSentForApiValidation()
        {
            using (var transport = new ProfileTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateVehicleCapacityProfile(42, new JObject(), out var error));
                Assert.Null(error);
                Assert.Equal("{}", transport.Body);
                transport.AssertRequest(CapacityPath + "42", "PATCH", "application/json", "utf-8");
            }
        }

        [Fact]
        public void NullChangesFailsBeforeTransport()
        {
            using (var transport = new ProfileTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateVehicleCapacityProfile(42, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("changes", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(0L, "0")]
        [InlineData(-1L, "-1")]
        [InlineData(long.MinValue, "-9223372036854775808")]
        [InlineData(long.MaxValue, "9223372036854775807")]
        public void FormatsIntegerIdsInvariantly(long id, string expectedId)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
                culture.NumberFormat.NegativeSign = "negative";
                CultureInfo.CurrentCulture = culture;
                using (var transport = new ProfileTransport("{}"))
                {
                    Assert.NotNull(transport.Manager.UpdateVehicleCapacityProfile(id, new JObject(), out var error));
                    Assert.Null(error);
                    transport.AssertRequest(CapacityPath + expectedId, "PATCH", "application/json", "utf-8");
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"data\":null}")]
        public void KeepsEmptyAndNullResponseMeanings(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var result = transport.Manager.UpdateVehicleCapacityProfile(42, new JObject(), out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                transport.AssertRequest(CapacityPath + "42", "PATCH", "application/json", "utf-8");
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("500-stream")]
        [InlineData("400")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void RequestAndParsingFailuresUseExistingErrorConventions(string failure)
        {
            var payload = failure == "406" ? "{\"status\":false,\"code\":406,\"messages\":{\"max_weight\":[\"Invalid weight\"]}}" :
                failure == "malformed" ? "{" : failure == "array" ? "[]" : failure == "scalar" ? "42" : "Fixture error";
            using (var transport = new ProfileTransport(payload, failure))
            {
                Assert.Null(transport.Manager.UpdateVehicleCapacityProfile(42, new JObject(), out var error));
                Assert.False(error.Status);
                if (failure == "406")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Invalid weight", Assert.Single(error.Messages["max_weight"]));
                }
                else if (failure == "404" || failure == "400")
                {
                    Assert.Equal(int.Parse(failure, CultureInfo.InvariantCulture), error.Code);
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                }
                else if (failure == "500-stream")
                {
                    Assert.Equal(500, error.Code);
                    Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                }
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                }
                transport.AssertRequest(CapacityPath + "42", "PATCH", "application/json", "utf-8");
            }
        }

        [Theory]
        [InlineData("capacity-get")]
        [InlineData("capacity-delete")]
        [InlineData("vehicle-patch")]
        [InlineData("vehicle-typed-update")]
        public void ExistingCapacityAndVehicleOperationsKeepTheirContracts(string operation)
        {
            var payload = operation.StartsWith("capacity-", StringComparison.Ordinal)
                ? ProfileJson : "{\"vehicle_profile_id\":42,\"name\":\"Existing\"}";
            using (var transport = new ProfileTransport(payload))
            {
                if (operation == "capacity-get")
                {
                    Assert.NotNull(transport.Manager.GetVehicleCapacityProfileById(42, out var error));
                    Assert.Null(error);
                    transport.AssertRequest(CapacityPath + "42", "GET");
                    Assert.Null(transport.Body);
                }
                else if (operation == "capacity-delete")
                {
                    Assert.NotNull(transport.Manager.DeleteVehicleCapacityProfile(42, out var error));
                    Assert.Null(error);
                    transport.AssertRequest(CapacityPath + "42", "DELETE");
                    Assert.Equal(string.Empty, transport.Body);
                }
                else if (operation == "vehicle-patch")
                {
                    Assert.NotNull(transport.Manager.PatchVehicleProfile(42, new JObject { ["name"] = "Existing" }, out var error));
                    Assert.Null(error);
                    transport.AssertRequest("/modules/api/v5.0/vehicle-profiles/42", "PATCH", "application/json", "utf-8");
                    Assert.Equal("{\"name\":\"Existing\"}", transport.Body);
                }
                else
                {
                    var result = transport.Manager.UpdateVehicleProfile(new VehicleProfile { VehicleProfileId = 42, Name = "Existing" }, out var error);
                    Assert.Null(error);
                    Assert.Equal(42, result.VehicleProfileId);
                    Assert.Equal("Existing", result.Name);
                    transport.AssertRequest("/modules/api/v5.0/vehicle-profiles/42", "PATCH", "application/json-patch+json");
                    var body = ParseJson(transport.Body);
                    Assert.Equal(JTokenType.Null, body["height"].Type);
                    Assert.Equal(42, (int)body["vehicle_profile_id"]);
                }
            }
        }

        [Fact]
        public void DisposesResponseWithoutChangingClientTimeout()
        {
            using (var transport = new ProfileTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateVehicleCapacityProfile(42, new JObject(), out var error));
                Assert.Null(error);
                Assert.True(transport.Response.Disposed);
                Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class TrackedResponse : HttpResponseMessage
        {
            internal bool Disposed;
            internal TrackedResponse(HttpStatusCode status) : base(status) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) Disposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class ProfileTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly bool useStringContent;
            private string authority;
            private Uri uri;
            private HttpMethod method;
            private string mediaType;
            private string charset;
            internal Route4MeManagerV5 Manager { get; }
            internal HttpClient Client;
            internal TrackedResponse Response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Body;

            internal ProfileTransport(string payload, string failure = null, string apiKey = "fixture-key",
                bool useStringContent = false)
            {
                this.payload = payload;
                this.failure = failure;
                this.useStringContent = useStringContent;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string requestedAuthority)
            {
                AcquireCount++;
                authority = requestedAuthority;
                Client = new HttpClient(this, false)
                {
                    BaseAddress = new Uri(authority), Timeout = TimeSpan.FromMinutes(30)
                };
                return new HttpClientHolder(Client, "offline-capacity-profile-update.invalid");
            }

            internal void AssertRequest(string path, string expectedMethod, string contentType = null,
                string expectedCharset = null, string expectedApiKey = "fixture-key")
            {
                Assert.Equal(1, AcquireCount);
                Assert.Equal(1, RequestCount);
                Assert.Equal("https://wh.route4me.com", authority);
                Assert.Equal(expectedMethod, method.Method);
                Assert.Equal(path, uri.AbsolutePath);
                Assert.Equal(string.Empty, uri.Fragment);
                var query = HttpUtility.ParseQueryString(uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal(expectedApiKey, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(contentType, mediaType);
                Assert.Equal(expectedCharset, charset);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                uri = request.RequestUri;
                method = request.Method;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                mediaType = request.Content?.Headers.ContentType?.MediaType;
                charset = request.Content?.Headers.ContentType?.CharSet;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "404" ? HttpStatusCode.NotFound : failure == "406" ? HttpStatusCode.NotAcceptable :
                    failure == "400" ? HttpStatusCode.BadRequest : failure == "500-stream" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                Response = new TrackedResponse(status)
                {
                    Content = useStringContent || failure == "404" || failure == "400"
                        ? (HttpContent)new StringContent(payload, Encoding.UTF8, "application/json")
                        : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { Response?.Dispose(); Client?.Dispose(); }
                base.Dispose(disposing);
            }
        }
    }
}
