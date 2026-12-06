using System;
using System.IO;
using System.Linq;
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
    public class FacilityWriteTests
    {
        private const string FacilityId = "0123456789ABCDEF0123456789ABCDEF";
        private const string LowerCaseId = "0123456789abcdef0123456789abcdef";

        [Theory]
        [InlineData("fixture /?&=+# café 日本語", "object")]
        [InlineData(null, "omitted")]
        [InlineData("", "null")]
        public void SendsTheCompleteCreateAndPreservesTheReturnedObject(string apiKey, string metadata)
        {
            var request = MakeUpdate();
            request["status"] = 2;
            if (metadata == "omitted") request.Remove("custom_data");
            if (metadata == "null") request["custom_data"] = JValue.CreateNull();
            var owner = new JObject { ["facility"] = request };
            var snapshot = request.ToString(Formatting.None);
            const string body = "{\"facility_id\":\"" + FacilityId + "\",\"facility_alias\":\"Café 東\"," +
                "\"coordinates\":\"40.71,-74.01\",\"status\":2,\"facility_types\":[{\"facility_type_id\":9007199254740993," +
                "\"is_default\":false}],\"custom_data\":{\"updated\":\"2026-12-04T10:15:30Z\"}," +
                "\"future\":[0.1234567890123456789012345678,null]}";
            using (var transport = new FacilityTransport(body, apiKey: apiKey))
            {
                var result = transport.Manager.CreateFacility(request, out var error);

                Assert.Null(error);
                transport.AssertRequest(HttpMethod.Post, null);
                Assert.Equal("application/json", transport.ContentType);
                Assert.Equal("utf-8", transport.Charset);
                Assert.Equal(snapshot, transport.Body);
                Assert.Equal(snapshot, request.ToString(Formatting.None));
                Assert.Same(request, owner["facility"]);
                Assert.True(JToken.DeepEquals(ParseJson(body), result));
                Assert.Equal(JTokenType.String, result["custom_data"]["updated"].Type);
                Assert.Equal(9007199254740993L, result["facility_types"][0]["facility_type_id"].Value<long>());
                Assert.Equal(0.1234567890123456789012345678m, result["future"][0].Value<decimal>());
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("facility_alias", null)]
        [InlineData("address", null)]
        [InlineData("coordinates", null)]
        [InlineData("facility_types", null)]
        [InlineData("facility_alias", "true")]
        [InlineData("address", "42")]
        [InlineData("coordinates", "[]")]
        [InlineData("facility_types", "{}")]
        public void InvalidCreatePayloadNeverAcquiresTransport(string property, string value)
        {
            var request = property == null ? null : MakeUpdate();
            if (request != null)
            {
                if (value == null) request.Remove(property);
                else request[property] = ParseJson(value);
            }

            using (var transport = new FacilityTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateFacility(request, out var error));
                Assert.False(error.Status);
                Assert.Contains("facility_alias", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesEmptyAndNullCreateResponses(string body)
        {
            using (var transport = new FacilityTransport(body))
            {
                var result = transport.Manager.CreateFacility(MakeUpdate(), out var error);

                Assert.Null(error);
                if (body == "{}") Assert.Empty(result);
                else Assert.Null(result);
                transport.AssertRequest(HttpMethod.Post, null);
            }
        }

        [Theory]
        [InlineData(406, "{\"message\":\"Fixture failure\"}")]
        [InlineData(200, "[]")]
        [InlineData(200, "{broken")]
        [InlineData(200, "42")]
        [InlineData(0, "")]
        public void CreateReturnsExistingTransportAndParsingErrors(int status, string body)
        {
            using (var transport = new FacilityTransport(body, status))
            {
                Assert.Null(transport.Manager.CreateFacility(MakeUpdate(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (status == 200) Assert.NotEmpty(Assert.Single(error.Messages["Error"]));
                else if (status == 0)
                    Assert.Contains("Fixture transport failed", string.Join(" ", error.Messages.Values.SelectMany(messages => messages)));
                else Assert.Equal(body, Assert.Single(error.Messages["ErrorMessageContent"]));
                transport.AssertRequest(HttpMethod.Post, null);
            }
        }

        [Theory]
        [InlineData(FacilityId)]
        [InlineData(LowerCaseId)]
        public void SendsTheCompleteUpdateAndPreservesTheReturnedObject(string id)
        {
            var request = MakeUpdate();
            var snapshot = request.DeepClone();
            var body = "{\"facility_id\":\"" + id + "\",\"facility_alias\":\"Café 東\"," +
                "\"custom_data\":{\"updated\":\"2026-12-04T10:15:30Z\",\"extra\":null}," +
                "\"coordinates\":\"40.71,-74.01\",\"unknown\":[9007199254740993,0.1234567890123456789012345678,false]}";
            using (var transport = new FacilityTransport(body))
            {
                var facility = transport.Manager.UpdateFacility(id, request, out var error);

                Assert.Null(error);
                transport.AssertRequest(HttpMethod.Put, id);
                Assert.Equal("application/json", transport.ContentType);
                Assert.True(JToken.DeepEquals(snapshot, ParseJson(transport.Body)));
                Assert.True(JToken.DeepEquals(snapshot, request));
                Assert.True(JToken.DeepEquals(ParseJson(body), facility));
                Assert.Equal(JTokenType.Null, facility["custom_data"]["extra"].Type);
                Assert.Equal(JTokenType.String, facility["custom_data"]["updated"].Type);
                Assert.Equal(9007199254740993L, facility["unknown"][0].Value<long>());
                Assert.Equal(0.1234567890123456789012345678m, facility["unknown"][1].Value<decimal>());
            }
        }

        [Theory]
        [InlineData(FacilityId)]
        [InlineData(LowerCaseId)]
        public void DeletesByIdWithAnEmptyBodyAndPreservesReturnedRows(string id)
        {
            const string body = "[{\"facility_alias\":\"Café 東\",\"custom_data\":{\"code\":\"0001\"}," +
                "\"facility_types\":[{\"facility_type_id\":9007199254740993,\"is_default\":false}]},{}]";
            using (var transport = new FacilityTransport(body))
            {
                var facilities = transport.Manager.DeleteFacility(id, out var error);

                Assert.Null(error);
                transport.AssertRequest(HttpMethod.Delete, id);
                Assert.Empty(transport.Body);
                Assert.Null(transport.ContentType);
                Assert.Equal(2, facilities.Length);
                var rows = Assert.IsType<JArray>(ParseJson(body));
                Assert.True(JToken.DeepEquals(rows[0], facilities[0]));
                Assert.Empty(facilities[1]);
                Assert.Equal("0001", facilities[0]["custom_data"]["code"].Value<string>());
                Assert.False(facilities[0]["facility_types"][0]["is_default"].Value<bool>());
            }
        }

        [Theory]
        [InlineData(false, "{}")]
        [InlineData(false, "null")]
        [InlineData(false, "")]
        [InlineData(true, "[]")]
        [InlineData(true, "null")]
        [InlineData(true, "")]
        public void PreservesEmptyAndNullSuccessResponses(bool delete, string body)
        {
            using (var transport = new FacilityTransport(body))
            {
                if (delete)
                {
                    var facilities = transport.Manager.DeleteFacility(FacilityId, out var error);
                    Assert.Null(error);
                    if (body == "[]") Assert.Empty(facilities);
                    else Assert.Null(facilities);
                    transport.AssertRequest(HttpMethod.Delete, FacilityId);
                }
                else
                {
                    var facility = transport.Manager.UpdateFacility(FacilityId, MakeUpdate(), out var error);
                    Assert.Null(error);
                    if (body == "{}") Assert.Empty(facility);
                    else Assert.Null(facility);
                    transport.AssertRequest(HttpMethod.Put, FacilityId);
                }
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        public void InvalidIdsNeverAcquireTransport(string id)
        {
            using (var transport = new FacilityTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateFacility(id, MakeUpdate(), out var updateError));
                Assert.Null(transport.Manager.DeleteFacility(id, out var deleteError));

                Assert.False(updateError.Status);
                Assert.False(deleteError.Status);
                Assert.Contains("32-character hexadecimal facility ID", Assert.Single(updateError.Messages["Error"]));
                Assert.Equal(Assert.Single(updateError.Messages["Error"]), Assert.Single(deleteError.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void MissingUpdatePayloadNeverAcquiresTransport()
        {
            using (var transport = new FacilityTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateFacility(FacilityId, null, out var error));

                Assert.False(error.Status);
                Assert.Contains("facility", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(false, 404, "{\"message\":\"Fixture failure\"}")]
        [InlineData(false, 406, "{\"message\":\"Fixture failure\"}")]
        [InlineData(false, 200, "[]")]
        [InlineData(false, 0, "")]
        [InlineData(true, 406, "{\"message\":\"Fixture failure\"}")]
        [InlineData(true, 200, "{}")]
        [InlineData(true, 200, "[{")]
        [InlineData(true, 0, "")]
        public void ReturnsExistingTransportAndParsingErrors(bool delete, int status, string body)
        {
            using (var transport = new FacilityTransport(body, status))
            {
                ResultResponse error;
                if (delete) Assert.Null(transport.Manager.DeleteFacility(FacilityId, out error));
                else Assert.Null(transport.Manager.UpdateFacility(FacilityId, MakeUpdate(), out error));

                Assert.NotNull(error);
                Assert.False(error.Status);
                if (status == 200) Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                else if (status == 0)
                    Assert.Contains("Fixture transport failed", string.Join(" ", error.Messages.Values.SelectMany(messages => messages)));
                else Assert.Equal(body, Assert.Single(error.Messages["ErrorMessageContent"]));
                transport.AssertRequest(delete ? HttpMethod.Delete : HttpMethod.Put, FacilityId);
            }
        }

        private static JObject MakeUpdate()
        {
            return new JObject
            {
                ["facility_alias"] = "Café 東",
                ["address"] = "123 Main Street",
                ["coordinates"] = new JObject { ["lat"] = 40.71m, ["lng"] = -74.01m },
                ["facility_types"] = new JArray(new JObject { ["facility_type_id"] = 123, ["is_default"] = false }),
                ["custom_data"] = new JObject { ["retired"] = JValue.CreateNull(), ["code"] = "0012" }
            };
        }

        private static JToken ParseJson(string body)
        {
            using (var stringReader = new StringReader(body))
            using (var reader = new JsonTextReader(stringReader)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class FacilityTransport : HttpMessageHandler
        {
            private readonly int status;
            private readonly string apiKey;
            private readonly HttpResponseMessage response;
            private HttpClient client;
            private Uri uri;
            private HttpMethod method;
            private string authority;

            internal FacilityTransport(string body, int status = 200, string apiKey = "fixture-key")
            {
                this.status = status;
                this.apiKey = apiKey;
                if (status != 0)
                {
                    response = new HttpResponseMessage((HttpStatusCode)status)
                    {
                        Content = status == 200
                            ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
                            : new StringContent(body, Encoding.UTF8, "application/json")
                    };
                }
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount { get; private set; }
            internal int RequestCount { get; private set; }
            internal string Body { get; private set; }
            internal string ContentType { get; private set; }
            internal string Charset { get; private set; }

            internal void AssertRequest(HttpMethod expectedMethod, string id)
            {
                Assert.Equal(1, AcquireCount);
                Assert.Equal(1, RequestCount);
                Assert.Equal("https://wh.route4me.com", authority);
                Assert.Equal(expectedMethod, method);
                Assert.Equal("/modules/api/v5.0/facilities" + (id == null ? "" : "/" + id), uri.AbsolutePath);
                Assert.Empty(uri.Fragment);
                var query = HttpUtility.ParseQueryString(uri.Query);
                if (string.IsNullOrEmpty(apiKey))
                    Assert.Empty(query.AllKeys);
                else
                {
                    Assert.Single(query.AllKeys);
                    Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
                }
            }

            private HttpClientHolder Acquire(string requestAuthority)
            {
                AcquireCount++;
                authority = requestAuthority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(requestAuthority) };
                return new HttpClientHolder(client, "offline-facility-write.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                uri = request.RequestUri;
                method = request.Method;
                var contentType = request.Content?.Headers.ContentType;
                ContentType = contentType?.MediaType;
                Charset = contentType?.CharSet;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (status == 0) throw new HttpRequestException("Fixture transport failed");
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
