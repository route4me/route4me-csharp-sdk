using System;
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
    public class VehicleCapacityProfilesListTests
    {
        private const string CapacityPath = "/modules/api/v5.0/vehicle-capacity-profiles";
        private const string Payload = "{\"data\":[{\"vehicle_capacity_profile_id\":9007199254740993," +
            "\"root_member_id\":9223372036854775806,\"name\":\"Café capacity 東\",\"max_volume\":null," +
            "\"max_weight\":0.1234567890123456789012345678,\"max_items_number\":0,\"max_revenue\":0," +
            "\"deleted_at\":null,\"created_at\":\"2026-12-01T10:15:30Z\",\"updated_at\":\"2026-12-04T10:15:30+02:00\"," +
            "\"max_volume_unit\":\"cu m\",\"max_weight_unit\":\"kg\",\"future\":[false,0,null,{},[]]},null]," +
            "\"links\":{\"first\":\"https://pagination.invalid/first\",\"last\":\"https://pagination.invalid/last\"," +
            "\"prev\":null,\"next\":\"https://pagination.invalid/next?page=2\"}," +
            "\"meta\":{\"current_page\":1,\"from\":1,\"last_page\":9223372036854775807," +
            "\"path\":\"https://pagination.invalid/collection\",\"per_page\":100,\"to\":2,\"total\":9007199254740993}," +
            "\"additional\":{\"created_at\":\"2026-12-04\",\"enabled\":false}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void ReadsCompleteCollectionWithoutQueryOptionsOrFollowingLinks(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new CollectionTransport(Payload))
                {
                    var result = transport.Manager.ListVehicleCapacityProfiles(out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(Payload), result));
                    var rows = (JArray)result["data"];
                    Assert.Equal(2, rows.Count);
                    Assert.Equal(JTokenType.Null, rows[1].Type);
                    Assert.Equal(9007199254740993L, (long)rows[0]["vehicle_capacity_profile_id"]);
                    Assert.Equal(9223372036854775806L, (long)rows[0]["root_member_id"]);
                    Assert.Equal("Café capacity 東", (string)rows[0]["name"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)rows[0]["max_weight"]);
                    Assert.Equal(JTokenType.Null, rows[0]["max_volume"].Type);
                    Assert.Equal(0, (int)rows[0]["max_items_number"]);
                    Assert.Equal(JTokenType.String, rows[0]["updated_at"].Type);
                    Assert.Equal("2026-12-04T10:15:30+02:00", (string)rows[0]["updated_at"]);
                    Assert.Equal(9007199254740993L, (long)result["meta"]["total"]);
                    Assert.Equal(long.MaxValue, (long)result["meta"]["last_page"]);
                    Assert.Equal("https://pagination.invalid/next?page=2", (string)result["links"]["next"]);
                    Assert.False((bool)result["additional"]["enabled"]);
                    AssertRequest(transport);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(true, "true")]
        [InlineData(false, "false")]
        public void FilteredListingPreservesCompleteEnvelopeAndEncodesQuery(bool mergePages, string expectedMergePages)
        {
            const string key = "fixture&plus+literal%20#key";
            const string search = "Café 東 & + \"quoted\" %20 #";
            using (var transport = new CollectionTransport(Payload, apiKey: key))
            {
                var options = new VehicleCapacityProfileListOptions
                {
                    Page = 2,
                    PerPage = 25,
                    MergePages = mergePages,
                    SearchQuery = search
                };
                var result = transport.Manager.ListVehicleCapacityProfiles(options, out var error);

                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(Payload), result));
                Assert.True(transport.ResponseStream.IsDisposed);
                var query = ReadCollectionQuery(transport);
                Assert.Equal(5, query.Count);
                Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
                Assert.Equal("2", Assert.Single(query.GetValues("page")));
                Assert.Equal("25", Assert.Single(query.GetValues("per_page")));
                Assert.Equal(expectedMergePages, Assert.Single(query.GetValues("merge_pages")));
                var filters = JObject.Parse(Assert.Single(query.GetValues("filters")));
                Assert.Single(filters.Properties());
                Assert.Equal(search, (string)filters["search_query"]);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FilteredListingOmitsUnsetOptions(bool nullOptions)
        {
            using (var transport = new CollectionTransport("{\"data\":[]}"))
            {
                var options = nullOptions ? null : new VehicleCapacityProfileListOptions();
                var result = transport.Manager.ListVehicleCapacityProfiles(options, out var error);

                Assert.Null(error);
                Assert.Empty((JArray)result["data"]);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void FilteredListingKeepsExplicitEmptySearch()
        {
            using (var transport = new CollectionTransport("{}"))
            {
                var options = new VehicleCapacityProfileListOptions { SearchQuery = string.Empty };
                Assert.NotNull(transport.Manager.ListVehicleCapacityProfiles(options, out var error));

                Assert.Null(error);
                var query = ReadCollectionQuery(transport);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                var filters = JObject.Parse(Assert.Single(query.GetValues("filters")));
                Assert.Single(filters.Properties());
                Assert.Equal(string.Empty, (string)filters["search_query"]);
            }
        }

        [Theory]
        [InlineData(4, null, "page", "4")]
        [InlineData(null, 50, "per_page", "50")]
        public void FilteredListingSendsPaginationOptionsIndependently(int? page, int? perPage, string key, string value)
        {
            using (var transport = new CollectionTransport("{}"))
            {
                var options = new VehicleCapacityProfileListOptions { Page = page, PerPage = perPage };
                Assert.NotNull(transport.Manager.ListVehicleCapacityProfiles(options, out var error));

                Assert.Null(error);
                var query = ReadCollectionQuery(transport);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(value, Assert.Single(query.GetValues(key)));
            }
        }

        [Theory]
        [InlineData("{", null)]
        [InlineData("{}", "404")]
        public void FilteredListingUsesExistingErrorHandling(string payload, string failure)
        {
            using (var transport = new CollectionTransport(payload, failure))
            {
                var options = new VehicleCapacityProfileListOptions { Page = 3 };
                Assert.Null(transport.Manager.ListVehicleCapacityProfiles(options, out var error));

                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure != null) Assert.Contains(failure, message);
                var query = ReadCollectionQuery(transport);
                Assert.Equal("3", query["page"]);
            }
        }

        [Theory]
        [InlineData("prev")]
        [InlineData("pref")]
        public void PreservesEitherPublishedPreviousLinkKey(string key)
        {
            var payload = "{\"data\":[],\"links\":{\"" + key + "\":\"https://pagination.invalid/previous\"},\"meta\":{}}";
            using (var transport = new CollectionTransport(payload))
            {
                var result = transport.Manager.ListVehicleCapacityProfiles(out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal("https://pagination.invalid/previous", (string)result["links"][key]);
                Assert.Single(((JObject)result["links"]).Properties());
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("{\"data\":[]}")]
        [InlineData("{\"data\":null}")]
        [InlineData("{\"data\":[null],\"links\":null,\"meta\":null}")]
        public void KeepsMissingEmptyAndNullCollections(string payload)
        {
            using (var transport = new CollectionTransport(payload))
            {
                var result = transport.Manager.ListVehicleCapacityProfiles(out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void FailuresUseExistingGetAndParsingErrors(string failure)
        {
            var payload = failure == "array" ? "[]" : failure == "scalar" ? "42" :
                failure == "malformed" ? "{" : "{\"status\":false,\"messages\":{\"Error\":[\"Fixture failure\"]}}";
            using (var transport = new CollectionTransport(payload, failure))
            {
                Assert.Null(transport.Manager.ListVehicleCapacityProfiles(out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "404" || failure == "406" || failure == "500") Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingCapacityReadAndDeleteStaySeparate(bool delete)
        {
            using (var transport = new CollectionTransport("{\"vehicle_capacity_profile_id\":42,\"name\":\"Existing\"}"))
            {
                var result = delete
                    ? transport.Manager.DeleteVehicleCapacityProfile(42, out var error)
                    : transport.Manager.GetVehicleCapacityProfileById(42, out error);
                Assert.Null(error);
                Assert.Equal(42, (int)result["vehicle_capacity_profile_id"]);
                Assert.Equal("Existing", (string)result["name"]);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal(CapacityPath + "/42", transport.Uri.AbsolutePath);
                Assert.Equal(delete ? HttpMethod.Delete : HttpMethod.Get, transport.Method);
                Assert.Equal(delete, transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        [Fact]
        public void ExistingVehicleProfileListKeepsItsModel()
        {
            using (var transport = new CollectionTransport("{\"data\":[{\"vehicle_profile_id\":42,\"name\":\"Existing\"}],\"total\":1}"))
            {
                var result = transport.Manager.GetVehicleProfiles(new VehicleProfileParameters { WithPagination = true }, out var error);
                Assert.Null(error);
                Assert.Equal("Existing", Assert.Single(result.Data).Name);
                Assert.Equal(1, result.Total);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/vehicle-profiles", transport.Uri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(2, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("1", query["with_pagination"]);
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

        private static void AssertRequest(CollectionTransport transport)
        {
            var query = ReadCollectionQuery(transport);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Null(query["merge_pages"]);
            Assert.Null(query["mergePagesParam"]);
            Assert.Null(query["merge_page"]);
            Assert.Null(query["page"]);
            Assert.Null(query["per_page"]);
            Assert.Null(query["filters"]);
            Assert.Null(query["order_by"]);
        }

        private static NameValueCollection ReadCollectionQuery(CollectionTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(CapacityPath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            return HttpUtility.ParseQueryString(transport.Uri.Query);
        }

        private sealed class CollectionTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal string Authority;
            internal int AcquireCount;
            internal int RequestCount;
            internal Uri Uri;
            internal HttpMethod Method;
            internal bool HasBody;
            internal TrackingStream ResponseStream;

            internal CollectionTransport(string payload, string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-capacity-profiles-list.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                var status = failure == "404" ? HttpStatusCode.NotFound : failure == "406" ? HttpStatusCode.NotAcceptable :
                    failure == "500" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); client?.Dispose(); }
                base.Dispose(disposing);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed;
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
