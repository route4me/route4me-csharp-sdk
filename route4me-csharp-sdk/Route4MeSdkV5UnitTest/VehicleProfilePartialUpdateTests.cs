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
    public class VehicleProfilePartialUpdateTests
    {
        [Theory]
        [InlineData("Updated profile")]
        [InlineData("Café \"delivery\" & 東")]
        public void NameOnlyExampleSendsOnlyNameWithTheDocumentedMediaType(string name)
        {
            using (var transport = new ProfileTransport("{\"vehicle_profile_id\":42,\"name\":\"Updated\"}"))
            {
                var result = transport.Manager.PatchVehicleProfile(42, new JObject { ["name"] = name }, out var error);
                Assert.Null(error);
                Assert.Equal(42, (int)result["vehicle_profile_id"]);
                transport.AssertRequest("42");
                var body = (JObject)ParseJson(transport.Body);
                Assert.Single(body.Properties());
                Assert.Equal(name, (string)body["name"]);
                Assert.Null(body["height"]);
                Assert.Null(body["vehicle_profile_id"]);
                Assert.True(transport.Response.Disposed);
                Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void RetainsExplicitValuesCallerOwnershipAndTheCompleteResponse(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var changes = (JObject)ParseJson(@"{
                    'hazmat_type':null,'fuel_type':'diesel','fuel_consumption_city':null,
                    'fuel_consumption_highway':0.01,'is_predefined':false,'vehicle_axle_count':2,
                    'height_unit':'ft','vehicle_profile_code':'ABC123',
                    'future':{'values':[false,0,null,[],{}],'id':9007199254740993,
                        'precision':0.1234567890123456789012345678,'date':'2026-12-04T00:00:00Z'}
                }");
                var owner = new JObject { ["changes"] = changes };
                var parent = changes.Parent;
                var before = changes.DeepClone();
                const string payload = @"{
                    'vehicle_profile_id':9007199254740993,'root_member_id':9007199254740994,
                    'name':'Delivery','height':8,'width':8,'length':40,'weight':44444,'max_weight_per_axle':22222,
                    'deleted_at':null,'created_at':'2023-11-27T15:35:38.000000Z','updated_at':'2026-12-04T10:15:30+02:00',
                    'fuel_type':'diesel','fuel_consumption_city':'35','fuel_consumption_highway':'28','hazmat_type':null,
                    'is_predefined':false,'is_default':false,'vehicle_profile_code':null,'vehicle_axle_count':2,
                    'speed_cap':null,'fuel_type_name':'diesel','height_unit':'ft','width_unit':'ft','length_unit':'ft',
                    'weight_unit':'lb','max_weight_per_axle_unit':'lb','fuel_consumption_city_unit':'mpg',
                    'fuel_consumption_highway_unit':'mpg','speed_cap_unit':'mph','height_uf_value':'8 feet',
                    'width_uf_value':'8 feet','length_uf_value':'40 feet','weight_uf_value':'44,444lb',
                    'max_weight_per_axle_uf_value':'22,222lb','fuel_consumption_city_uf_value':'35 mpg',
                    'fuel_consumption_highway_uf_value':'28 mpg','speed_cap_uf_value':'',
                    'future':{'precision':0.1234567890123456789012345678,'values':[false,0,null]}
                }";
                using (var transport = new ProfileTransport(payload))
                {
                    var result = transport.Manager.PatchVehicleProfile(9007199254740993L, changes, out var error);
                    Assert.Null(error);
                    transport.AssertRequest("9007199254740993");
                    Assert.True(JToken.DeepEquals(before, ParseJson(transport.Body)));
                    Assert.True(JToken.DeepEquals(before, changes));
                    Assert.Same(parent, changes.Parent);
                    Assert.Same(changes, owner["changes"]);
                    Assert.Null(((JObject)ParseJson(transport.Body))["name"]);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                    Assert.Equal(9007199254740993L, (long)result["vehicle_profile_id"]);
                    Assert.Equal(JTokenType.String, result["fuel_consumption_city"].Type);
                    Assert.Equal(JTokenType.String, result["updated_at"].Type);
                    Assert.Equal("2026-12-04T10:15:30+02:00", (string)result["updated_at"]);
                    Assert.Equal(JTokenType.Null, result["speed_cap"].Type);
                    Assert.False((bool)result["is_predefined"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["precision"]);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(0L, "0")]
        [InlineData(-1L, "-1")]
        [InlineData(long.MinValue, "-9223372036854775808")]
        [InlineData(long.MaxValue, "9223372036854775807")]
        public void FormatsTheIntegerIdInvariantlyForApiValidation(long id, string expected)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
                culture.NumberFormat.NegativeSign = "negative";
                CultureInfo.CurrentCulture = culture;
                using (var transport = new ProfileTransport("{}"))
                {
                    Assert.NotNull(transport.Manager.PatchVehicleProfile(id, new JObject(), out var error));
                    Assert.Null(error);
                    transport.AssertRequest(expected);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Fact]
        public void RejectsNullChangesBeforeTransport()
        {
            using (var transport = new ProfileTransport("{}"))
            {
                Assert.Null(transport.Manager.PatchVehicleProfile(42, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("changes", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void EmptyChangesRemainAnEmptyObject()
        {
            using (var transport = new ProfileTransport("{}"))
            {
                Assert.NotNull(transport.Manager.PatchVehicleProfile(42, new JObject(), out var error));
                Assert.Null(error);
                Assert.Equal("{}", transport.Body);
                transport.AssertRequest("42");
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        public void EmptyAndNullResponsesRemainDistinct(string payload)
        {
            using (var transport = new ProfileTransport(payload))
            {
                var result = transport.Manager.PatchVehicleProfile(42, new JObject(), out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                transport.AssertRequest("42");
                Assert.True(transport.Response.Disposed);
            }
        }

        [Theory]
        [InlineData("validation")]
        [InlineData("raw-validation")]
        [InlineData("not-found")]
        [InlineData("server")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void FailuresUseTheExistingErrorConventions(string failure)
        {
            var payload = failure == "validation" || failure == "raw-validation"
                ? "{\"status\":false,\"code\":406,\"messages\":{\"name\":[\"Fixture rejected\"]}}"
                : failure == "server" || failure == "not-found" ? "Fixture request failed"
                    : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{";
            using (var transport = new ProfileTransport(payload, failure))
            {
                Assert.Null(transport.Manager.PatchVehicleProfile(42, new JObject(), out var error));
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["name"]));
                }
                else if (failure == "raw-validation" || failure == "not-found" || failure == "server")
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                transport.AssertRequest("42");
                if (transport.Response != null) Assert.True(transport.Response.Disposed);
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallersContext()
        {
            Exception failure = null;
            var worker = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                try
                {
                    using (var transport = new ProfileTransport("{}"))
                    {
                        Assert.NotNull(transport.Manager.PatchVehicleProfile(42, new JObject(), out var error));
                        Assert.Null(error);
                        transport.AssertRequest("42");
                    }
                }
                catch (Exception exception) { failure = exception; }
            }) { IsBackground = true };
            worker.Start();
            Assert.True(worker.Join(TimeSpan.FromSeconds(10)), "The partial update did not complete.");
            Assert.Null(failure);
        }

        [Fact]
        public void ExistingTypedUpdateRetainsItsSerializationAndMediaType()
        {
            using (var transport = new ProfileTransport("{\"vehicle_profile_id\":42,\"name\":\"Legacy\",\"height\":3.2}"))
            {
                var result = transport.Manager.UpdateVehicleProfile(new VehicleProfile { VehicleProfileId = 42, Name = "Legacy" }, out var error);
                Assert.Null(error);
                Assert.Equal(42, result.VehicleProfileId);
                Assert.Equal(3.2, result.Height);
                transport.AssertRequest("42", mediaType: "application/json-patch+json", charset: null);
                var body = (JObject)ParseJson(transport.Body);
                Assert.Equal(42, (int)body["vehicle_profile_id"]);
                Assert.Equal("Legacy", (string)body["name"]);
                Assert.Equal(JTokenType.Null, body["height"].Type);
                Assert.Equal(JTokenType.Null, body["fuel_type"].Type);
            }
        }

        [Fact]
        public void ExistingTypedLookupRemainsAGet()
        {
            using (var transport = new ProfileTransport("{\"vehicle_profile_id\":42,\"name\":\"Legacy\"}"))
            {
                var result = transport.Manager.GetVehicleProfileById(new VehicleProfileParameters { VehicleProfileId = 42 }, out var error);
                Assert.Null(error);
                Assert.Equal("Legacy", result.Name);
                transport.AssertRequest("42", HttpMethod.Get);
                Assert.Null(transport.Body);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            }) return JToken.ReadFrom(reader);
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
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
            private string authority;
            private Uri uri;
            private HttpMethod method;
            private string contentType;
            private string charset;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Body;
            internal HttpClient Client;
            internal TrackedResponse Response;
            internal Route4MeManagerV5 Manager { get; }

            internal ProfileTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string requestAuthority)
            {
                AcquireCount++;
                authority = requestAuthority;
                Client = new HttpClient(this, false) { BaseAddress = new Uri(requestAuthority), Timeout = TimeSpan.FromMinutes(30) };
                return new HttpClientHolder(Client, "offline-vehicle-profile-patch.invalid");
            }

            internal void AssertRequest(string id, HttpMethod expectedMethod = null, string mediaType = "application/json", string charset = "utf-8")
            {
                Assert.Equal(1, AcquireCount);
                Assert.Equal(1, RequestCount);
                Assert.Equal("https://wh.route4me.com", authority);
                Assert.Equal(expectedMethod ?? new HttpMethod("PATCH"), method);
                Assert.Equal("/modules/api/v5.0/vehicle-profiles/" + id, uri.AbsolutePath);
                Assert.Equal(string.Empty, uri.Fragment);
                var query = HttpUtility.ParseQueryString(uri.Query);
                // The existing typed lookup includes its default pagination flag.
                Assert.Equal(expectedMethod == HttpMethod.Get ? 2 : 1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                if (expectedMethod == HttpMethod.Get)
                    Assert.Equal("0", query["with_pagination"]);
                if (expectedMethod != HttpMethod.Get)
                {
                    Assert.Equal(mediaType, contentType);
                    Assert.Equal(charset, this.charset);
                    Assert.NotNull(Body);
                }
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                method = request.Method;
                uri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    contentType = request.Content.Headers.ContentType?.MediaType;
                    charset = request.Content.Headers.ContentType?.CharSet;
                }
                await Task.Yield();
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "validation" || failure == "raw-validation" ? HttpStatusCode.NotAcceptable :
                    failure == "not-found" ? HttpStatusCode.NotFound : failure == "server" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                Response = new TrackedResponse(status)
                {
                    Content = failure == "raw-validation" || failure == "not-found" || failure == "server"
                        ? (HttpContent)new StringContent(payload) : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
