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
    public class FacilityTypesReadTests
    {
        private const string TypesPath = "/modules/api/v5.0/types";
        private const string LegacyTypesPath = "/modules/api/v5.0/facilities/types";
        private const string FixtureKey = "fake key&=%+#日本語";
        private const string TypeJson = "{\"facility_type_id\":9007199254740993,\"facility_type_alias\":\"Café 日本語\"," +
            "\"extra\":{\"decimal\":0.1234567890123456789012345678,\"date\":\"2026-12-05T10:15:30+02:00\"," +
            "\"values\":[null,false,0,[],{}]}}";

        [Theory]
        [InlineData(FixtureKey)]
        [InlineData(null)]
        public void ListsTheCompleteBareArrayWithOnlyTheOptionalApiKey(string key)
        {
            var payload = "[" + TypeJson + ",{\"facility_type_id\":0,\"facility_type_alias\":\"\"}]";
            using (var transport = new FacilityTypesTransport(payload))
            {
                var manager = new Route4MeManagerV5(key, transport.Acquire);
                var types = manager.GetFacilityTypes(out var error);

                Assert.Null(error);
                Assert.Equal(2, types.Length);
                AssertCompleteType(types[0]);
                Assert.Equal(0, types[1].Value<int>("facility_type_id"));
                Assert.Equal(string.Empty, types[1].Value<string>("facility_type_alias"));
                AssertRequest(transport, TypesPath, key);
            }
        }

        [Theory]
        [InlineData(9007199254740993L, "9007199254740993")]
        [InlineData(long.MinValue, "-9223372036854775808")]
        [InlineData(0L, "0")]
        public void ReadsTheCompleteBareObjectWithAnInvariantId(long id, string pathId)
        {
            var originalCulture = CultureInfo.CurrentCulture;
            var customCulture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
            customCulture.NumberFormat.NegativeSign = "custom-minus";
            try
            {
                CultureInfo.CurrentCulture = customCulture;
                using (var transport = new FacilityTypesTransport(TypeJson))
                {
                    var manager = new Route4MeManagerV5(FixtureKey, transport.Acquire);
                    var type = manager.GetFacilityType(id, out var error);

                    Assert.Null(error);
                    AssertCompleteType(type);
                    AssertRequest(transport, TypesPath + "/" + pathId);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("null")]
        public void ListPreservesAbsentResponses(string payload)
        {
            using (var transport = new FacilityTypesTransport(payload))
            {
                var manager = new Route4MeManagerV5(FixtureKey, transport.Acquire);
                Assert.Null(manager.GetFacilityTypes(out var error));
                Assert.Null(error);
                AssertRequest(transport, TypesPath);
            }
        }

        [Fact]
        public void ListPreservesAnEmptyArray()
        {
            using (var transport = new FacilityTypesTransport("[]"))
            {
                var manager = new Route4MeManagerV5(FixtureKey, transport.Acquire);
                Assert.Empty(manager.GetFacilityTypes(out var error));
                Assert.Null(error);
                AssertRequest(transport, TypesPath);
            }
        }

        [Theory]
        [InlineData("", true)]
        [InlineData("null", true)]
        [InlineData("{}", false)]
        public void ByIdPreservesAbsentResponsesAndAnEmptyObject(string payload, bool isAbsent)
        {
            using (var transport = new FacilityTypesTransport(payload))
            {
                var manager = new Route4MeManagerV5(FixtureKey, transport.Acquire);
                var type = manager.GetFacilityType(17, out var error);
                Assert.Null(error);
                if (isAbsent) Assert.Null(type);
                else Assert.Empty(type);
                AssertRequest(transport, TypesPath + "/17");
            }
        }

        [Theory]
        [InlineData("[", false)]
        [InlineData("{\"data\":[]}", false)]
        [InlineData("12", false)]
        [InlineData("[]", true)]
        public void ListFailuresUseTheExistingErrorResponse(string payload, bool transportFailure)
        {
            using (var transport = new FacilityTypesTransport(payload, transportFailure: transportFailure))
            {
                var manager = new Route4MeManagerV5(FixtureKey, transport.Acquire);
                Assert.Null(manager.GetFacilityTypes(out var error));
                AssertFailed(error);
                AssertRequest(transport, TypesPath);
            }
        }

        [Theory]
        [InlineData("{\"message\":\"Missing\"}", HttpStatusCode.NotFound)]
        [InlineData("{\"message\":\"Not acceptable\"}", HttpStatusCode.NotAcceptable)]
        [InlineData("[]", HttpStatusCode.OK)]
        [InlineData("{", HttpStatusCode.OK)]
        public void ByIdFailuresUseTheExistingErrorResponse(string payload, HttpStatusCode status)
        {
            using (var transport = new FacilityTypesTransport(payload, status))
            {
                var manager = new Route4MeManagerV5(FixtureKey, transport.Acquire);
                Assert.Null(manager.GetFacilityType(17, out var error));
                AssertFailed(error);
                AssertRequest(transport, TypesPath + "/17");
            }
        }

        [Theory]
        [InlineData(FixtureKey)]
        [InlineData(null)]
        public void ListsTheLegacyDataEnvelopeWithoutDroppingOtherFields(string key)
        {
            var payload = "{\"data\":[" + TypeJson + "],\"meta\":{\"total\":1,\"cursor\":null},\"future\":false}";
            using (var transport = new FacilityTypesTransport(payload))
            {
                var manager = new Route4MeManagerV5(key, transport.Acquire);
                var types = manager.GetLegacyFacilityTypes(out var error);

                Assert.Null(error);
                AssertCompleteType((JObject)Assert.Single(Assert.IsType<JArray>(types["data"])));
                Assert.Equal(1, types["meta"].Value<int>("total"));
                Assert.Equal(JTokenType.Null, types["meta"]["cursor"].Type);
                Assert.False(types.Value<bool>("future"));
                AssertRequest(transport, LegacyTypesPath, key);
            }
        }

        [Theory]
        [InlineData(9007199254740993L, "9007199254740993")]
        [InlineData(0L, "0")]
        public void ReadsTheCompleteLegacyTypeObjectAtItsAliasPath(long id, string pathId)
        {
            using (var transport = new FacilityTypesTransport(TypeJson))
            {
                var manager = new Route4MeManagerV5(FixtureKey, transport.Acquire);
                var type = manager.GetLegacyFacilityType(id, out var error);

                Assert.Null(error);
                AssertCompleteType(type);
                AssertRequest(transport, LegacyTypesPath + "/" + pathId);
            }
        }

        [Fact]
        public void RejectsANegativeLegacyTypeIdBeforeTransport()
        {
            using (var transport = new FacilityTypesTransport("{}"))
            {
                var manager = new Route4MeManagerV5(FixtureKey, transport.Acquire);

                Assert.Null(manager.GetLegacyFacilityType(-1, out var error));
                Assert.Contains("A non-negative facility type ID is required.", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{\"credential-fixture\":]", HttpStatusCode.OK, false)]
        [InlineData("{\"error\":\"credential-fixture\"}", HttpStatusCode.Unauthorized, false)]
        [InlineData("{}", HttpStatusCode.OK, true)]
        public void LegacyFailuresReturnACredentialFreeError(string payload, HttpStatusCode status, bool transportFailure)
        {
            using (var listTransport = new FacilityTypesTransport(payload, status, transportFailure))
            using (var lookupTransport = new FacilityTypesTransport(payload, status, transportFailure))
            {
                var listManager = new Route4MeManagerV5(FixtureKey, listTransport.Acquire);
                var lookupManager = new Route4MeManagerV5(FixtureKey, lookupTransport.Acquire);

                Assert.Null(listManager.GetLegacyFacilityTypes(out var listError));
                Assert.Null(lookupManager.GetLegacyFacilityType(17, out var lookupError));
                foreach (var error in new[] { listError, lookupError })
                {
                    Assert.False(error.Status);
                    Assert.Equal("Legacy facility type request failed.", Assert.Single(error.Messages["Error"]));
                    Assert.Single(error.Messages);
                }
                AssertRequest(listTransport, LegacyTypesPath);
                AssertRequest(lookupTransport, LegacyTypesPath + "/17");
            }
        }

        [Theory]
        [InlineData("", true)]
        [InlineData("null", true)]
        [InlineData("{}", false)]
        public void LegacyAliasesPreserveAbsentAndEmptyObjects(string payload, bool isAbsent)
        {
            using (var listTransport = new FacilityTypesTransport(payload))
            using (var lookupTransport = new FacilityTypesTransport(payload))
            {
                var listManager = new Route4MeManagerV5(FixtureKey, listTransport.Acquire);
                var lookupManager = new Route4MeManagerV5(FixtureKey, lookupTransport.Acquire);
                var list = listManager.GetLegacyFacilityTypes(out var listError);
                var lookup = lookupManager.GetLegacyFacilityType(17, out var lookupError);

                Assert.Null(listError);
                Assert.Null(lookupError);
                if (isAbsent)
                {
                    Assert.Null(list);
                    Assert.Null(lookup);
                }
                else
                {
                    Assert.Empty(list);
                    Assert.Empty(lookup);
                }
                AssertRequest(listTransport, LegacyTypesPath);
                AssertRequest(lookupTransport, LegacyTypesPath + "/17");
            }
        }

        private static void AssertCompleteType(JObject type)
        {
            using (var text = new StringReader(TypeJson))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                Assert.True(JToken.DeepEquals(JToken.ReadFrom(reader), type));

            Assert.Equal(9007199254740993L, type.Value<long>("facility_type_id"));
            Assert.Equal("Café 日本語", type.Value<string>("facility_type_alias"));
            Assert.Equal(JTokenType.String, type["extra"]["date"].Type);
            Assert.Equal(0.1234567890123456789012345678m, type["extra"]["decimal"].Value<decimal>());
        }

        private static void AssertFailed(ResultResponse error)
        {
            Assert.NotNull(error);
            Assert.False(error.Status);
            Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
        }

        private static void AssertRequest(FacilityTypesTransport transport, string path, string key = FixtureKey)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            if (key == null)
            {
                Assert.Empty(query.AllKeys);
                return;
            }

            Assert.Equal("api_key", Assert.Single(query.AllKeys));
            Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class FacilityTypesTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly bool transportFailure;
            private readonly HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri RequestUri;
            internal bool HasBody;

            internal FacilityTypesTransport(string payload, HttpStatusCode status = HttpStatusCode.OK,
                bool transportFailure = false)
            {
                this.payload = payload;
                this.status = status;
                this.transportFailure = transportFailure;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://offline.invalid") };
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(client, "offline-facility-types.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                if (transportFailure)
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));

                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Task.FromResult(response);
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
