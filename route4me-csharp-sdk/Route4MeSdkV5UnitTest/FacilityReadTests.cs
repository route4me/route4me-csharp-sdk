using System;
using System.Collections.Generic;
using System.Collections.Specialized;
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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class FacilityReadTests
    {
        private const string FacilityId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData(FacilityId, "en-US")]
        [InlineData("0123456789abcdef0123456789abcdef", "fr-FR")]
        public void PreservesTheBareFacilityAndItsCompleteJsonFields(string id, string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var payload = "{\"facility_id\":\"" + id + "\",\"coordinates\":\"0,-85.202452\"," +
                    "\"address\":\"Café east 日本語\",\"status\":0,\"facility_alias\":\"\"," +
                    "\"facility_types\":[{\"facility_type_id\":9007199254740993," +
                    "\"facility_type_alias\":\"Warehouse\",\"is_default\":false}]," +
                    "\"custom_data\":{\"gate_code\":\"0012\",\"date\":\"2026-12-03T10:15:30Z\"}," +
                    "\"future_field\":{\"decimal\":0.1234567890123456789012345678," +
                    "\"values\":[null,false,0,[],{},\"2026-12-04T10:15:30+02:00\"]}}";
                using (var transport = new FacilityTransport(payload))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var facility = manager.GetFacility(id, out var error);

                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(payload), facility));
                    Assert.Equal(id, facility["facility_id"].Value<string>());
                    Assert.Equal(JTokenType.String, facility["coordinates"].Type);
                    Assert.Equal("0,-85.202452", facility["coordinates"].Value<string>());
                    Assert.Equal("Café east 日本語", facility["address"].Value<string>());
                    Assert.Equal(0, facility["status"].Value<int>());
                    Assert.Equal(string.Empty, facility["facility_alias"].Value<string>());
                    Assert.Equal(9007199254740993L, facility["facility_types"][0]["facility_type_id"].Value<long>());
                    Assert.False(facility["facility_types"][0]["is_default"].Value<bool>());
                    Assert.Equal("0012", facility["custom_data"]["gate_code"].Value<string>());
                    Assert.Equal(JTokenType.String, facility["custom_data"]["date"].Type);
                    Assert.Equal(JTokenType.String, facility["future_field"]["values"][5].Type);
                    Assert.Equal(0.1234567890123456789012345678m, facility["future_field"]["decimal"].Value<decimal>());
                    Assert.Null(facility["data"]);
                    AssertRequest(transport, id);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("0123456789ABCDEF0123456789ABCDE")]
        [InlineData("0123456789ABCDEF0123456789ABCDEF0")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData("../0123456789ABCDEF0123456789ABCDEF?api_key=other")]
        public void RejectsIdsOutsideTheDocumentedHex32FormatBeforeTransport(string id)
        {
            using (var transport = new FacilityTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetFacility(id, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal facility ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("{\"facility_types\":[],\"custom_data\":null}")]
        [InlineData("{\"facility_types\":[null],\"custom_data\":{}}")]
        public void PreservesMissingEmptyAndNullResponseValues(string payload)
        {
            using (var transport = new FacilityTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var facility = manager.GetFacility(FacilityId, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(facility);
                else
                {
                    Assert.True(JToken.DeepEquals(ParseJson(payload), facility));
                    Assert.Null(facility["facility_id"]);
                }
                AssertRequest(transport, FacilityId);
            }
        }

        [Theory]
        [InlineData("not-found")]
        [InlineData("validation")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void FailuresReturnTheExistingErrorResponse(string failure)
        {
            var payload = failure == "malformed" ? "{" : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{}";
            using (var transport = new FacilityTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetFacility(FacilityId, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "not-found") Assert.Contains("404", message);
                if (failure == "validation") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, FacilityId);
            }
        }

        [Fact]
        public void ListsFacilitiesWithSearchAndPagination()
        {
            const string search = "Café + East & West";
            const string payload = "{\"data\":[{\"facility_id\":\"0123456789ABCDEF0123456789ABCDEF\"," +
                "\"facility_alias\":\"East depot\",\"custom_data\":{\"created\":\"2025-05-01T12:30:00Z\"}}]," +
                "\"total\":2147483650,\"meta\":{\"current_page\":2,\"per_page\":15}," +
                "\"links\":{\"next\":null},\"future_field\":[false,0,null]}";
            using (var transport = new FacilityTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetFacilities(new FacilityListOptions
                {
                    SearchQuery = search,
                    Page = 2,
                    PerPage = 15
                }, out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal(2147483650L, result["total"].Value<long>());
                Assert.Equal(JTokenType.String, result["data"][0]["custom_data"]["created"].Type);
                var query = AssertFacilityRequest(transport, "/modules/api/v5.0/facilities");
                Assert.Equal(4, query.Count);
                Assert.Equal(search, query["search_query"]);
                Assert.Equal("2", query["page"]);
                Assert.Equal("15", query["per_page"]);
            }
        }

        [Fact]
        public void ListsFacilitiesWithStatusAndSortAlongsideSearchAndPagination()
        {
            const string payload = "{\"data\":[{\"facility_id\":\"0123456789ABCDEF0123456789ABCDEF\"," +
                "\"facility_alias\":\"North Depot\",\"status\":1}],\"total\":1,\"meta\":{\"current_page\":2}," +
                "\"links\":{\"next\":null},\"future_field\":true}";
            using (var transport = new FacilityTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetFacilities(new FacilityListOptions
                {
                    SearchQuery = "Café & East",
                    Page = 2,
                    PerPage = 10,
                    Status = 1,
                    OrderBy = new Dictionary<string, string> { ["facility_alias"] = "asc" }
                }, out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                var query = AssertFacilityRequest(transport, "/modules/api/v5.0/facilities");
                Assert.Equal(6, query.Count);
                Assert.Equal("Café & East", query["search_query"]);
                Assert.Equal("2", query["page"]);
                Assert.Equal("10", query["per_page"]);
                Assert.Equal("1", Assert.Single(query.GetValues("filters[status]")));
                Assert.Equal("asc", Assert.Single(query.GetValues("order_by[facility_alias]")));
            }
        }

        [Theory]
        [InlineData(0, "0")]
        [InlineData(-1, "-1")]
        public void SerializesExplicitStatusAsAnInvariantScalar(int status, string expected)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            var customCulture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
            customCulture.NumberFormat.NegativeSign = "minus";
            try
            {
                CultureInfo.CurrentCulture = customCulture;
                using (var transport = new FacilityTransport("{\"data\":[]}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    manager.GetFacilities(new FacilityListOptions { Status = status }, out var error);

                    Assert.Null(error);
                    var query = AssertFacilityRequest(transport, "/modules/api/v5.0/facilities");
                    Assert.Equal(2, query.Count);
                    Assert.Equal(expected, Assert.Single(query.GetValues("filters[status]")));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void SerializesEachSortFieldAsItsOwnQueryParameter()
        {
            using (var transport = new FacilityTransport("{\"data\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                manager.GetFacilities(new FacilityListOptions
                {
                    OrderBy = new Dictionary<string, string> { ["facility_alias"] = "desc", ["status"] = "asc" }
                }, out var error);

                Assert.Null(error);
                var query = AssertFacilityRequest(transport, "/modules/api/v5.0/facilities");
                Assert.Equal(3, query.Count);
                Assert.Equal("desc", Assert.Single(query.GetValues("order_by[facility_alias]")));
                Assert.Equal("asc", Assert.Single(query.GetValues("order_by[status]")));
            }
        }

        [Fact]
        public void EmptySortMapUsesTheServerDefaults()
        {
            using (var transport = new FacilityTransport("{\"data\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                manager.GetFacilities(new FacilityListOptions
                {
                    OrderBy = new Dictionary<string, string>()
                }, out var error);

                Assert.Null(error);
                var query = AssertFacilityRequest(transport, "/modules/api/v5.0/facilities");
                Assert.Single(query.AllKeys);
            }
        }

        [Fact]
        public void FacilityListFilterValidationUsesTheExistingErrorResponse()
        {
            using (var transport = new FacilityTransport("{}", "validation"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetFacilities(new FacilityListOptions { Status = -1 }, out var error));

                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                var query = AssertFacilityRequest(transport, "/modules/api/v5.0/facilities");
                Assert.Equal("-1", Assert.Single(query.GetValues("filters[status]")));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnsetListOptionsUseTheServerDefaults(bool useNull)
        {
            using (var transport = new FacilityTransport("{\"data\":[],\"total\":0}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetFacilities(useNull ? null : new FacilityListOptions(), out var error);

                Assert.Null(error);
                Assert.Empty((JArray)result["data"]);
                Assert.Single(AssertFacilityRequest(transport, "/modules/api/v5.0/facilities").AllKeys);
            }
        }

        [Fact]
        public void ExplicitListOptionsArePassedThroughForServerValidation()
        {
            using (var transport = new FacilityTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                manager.GetFacilities(new FacilityListOptions { SearchQuery = "", Page = 0, PerPage = 0 }, out var error);

                Assert.Null(error);
                var query = AssertFacilityRequest(transport, "/modules/api/v5.0/facilities");
                Assert.Equal("", query["search_query"]);
                Assert.Equal("0", query["page"]);
                Assert.Equal("0", query["per_page"]);
            }
        }

        [Theory]
        [InlineData("{\"data\":[],\"total\":0,\"links\":null}")]
        [InlineData("{}")]
        [InlineData("null")]
        public void ListPreservesEmptyMissingAndNullResponses(string json)
        {
            using (var transport = new FacilityTransport(json))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetFacilities(null, out var error);

                Assert.Null(error);
                if (json == "null") Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(json), result));
            }
        }

        [Theory]
        [InlineData("validation")]
        [InlineData("transport")]
        [InlineData("malformed")]
        public void ListFailuresUseTheExistingSdkErrorFormat(string failure)
        {
            using (var transport = new FacilityTransport(failure == "malformed" ? "{" : "{}", failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetFacilities(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertFacilityRequest(transport, "/modules/api/v5.0/facilities");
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

        private static void AssertRequest(FacilityTransport transport, string id)
        {
            var query = AssertFacilityRequest(transport, "/modules/api/v5.0/facilities/" + id);
            Assert.Single(query.AllKeys);
        }

        private static NameValueCollection AssertFacilityRequest(FacilityTransport transport, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.False(transport.HasBody);
            return query;
        }

        private sealed class FacilityTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;

            internal FacilityTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-facility-read.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "not-found" ? HttpStatusCode.NotFound :
                    failure == "validation" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK;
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
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
