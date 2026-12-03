using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookLocationListTests
    {
        private const string Path = "/modules/api/v5.0/address-book/locations/list";
        private const string EmptyList = "{\"items\":[],\"total_items_count\":0}";

        [Fact]
        public void SendsTheLocationListOptionsAsJsonWithoutChangingTheFilters()
        {
            var filters = JObject.Parse("{\"include_unassigned\":false,\"nested\":{\"amount\":0,\"owner\":null}}");
            var original = filters.DeepClone();
            var handler = new LocationHandler(EmptyList);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).ListAddressBookLocations(new AddressBookLocationListRequest
                {
                    Filters = filters,
                    OrderBy = new[] { new[] { "address_1", "asc" }, new[] { "address_id", "desc" } },
                    Page = 2,
                    PerPage = 25,
                    GroupBy = "customer",
                    SelectedFields = new[] { "address_id", "customer_id" }
                }, out var error);

                Assert.Null(error);
                Assert.Empty(result.Items);
                Assert.Equal(HttpMethod.Post, handler.Method);
                Assert.Equal(Path, handler.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(handler.Uri.Query);
                Assert.Equal("fixture", query["api_key"]);
                Assert.Single(query.AllKeys);
                Assert.Equal("application/json", handler.MediaType);
                Assert.True(JToken.DeepEquals(JObject.Parse(
                    "{\"filters\":{\"include_unassigned\":false,\"nested\":{\"amount\":0,\"owner\":null}}," +
                    "\"order_by\":[[\"address_1\",\"asc\"],[\"address_id\",\"desc\"]],\"page\":2,\"per_page\":25," +
                    "\"group_by\":\"customer\",\"selected_fields\":[\"address_id\",\"customer_id\"]}"), JObject.Parse(handler.Body)));
                Assert.True(JToken.DeepEquals(original, filters));
                Assert.Null(filters.Parent);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void EmptyOptionsSendAnEmptyJsonObject(bool nullOptions)
        {
            var handler = new LocationHandler(EmptyList);
            using (var client = CreateClient(handler))
            {
                var parameters = nullOptions ? null : new AddressBookLocationListRequest();
                var result = CreateManager(client).ListAddressBookLocations(parameters, out var error);

                Assert.NotNull(result);
                Assert.Null(error);
                Assert.Empty(JObject.Parse(handler.Body).Properties());
            }
        }

        [Fact]
        public void ReturnsLocationJsonAndTheTotalAcrossPages()
        {
            const string json = "{\"items\":[{\"address_id\":5,\"customer_name\":null," +
                "\"cached_lat\":12.3456789012345678901,\"schedule\":{\"start\":\"2025-05-01T12:30:00Z\"}," +
                "\"facility_ids\":[\"facility-1\"],\"new_field\":false}],\"total_items_count\":2147483650}";
            var handler = new LocationHandler(json);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).ListAddressBookLocations(null, out var error);

                Assert.Null(error);
                Assert.Equal(2147483650L, result.TotalItemsCount);
                var item = Assert.Single(result.Items);
                Assert.Equal(5, (int)item["address_id"]);
                Assert.Equal(JTokenType.Null, item["customer_name"].Type);
                Assert.Equal(12.3456789012345678901m, (decimal)item["cached_lat"]);
                Assert.Equal(JTokenType.String, item["schedule"]["start"].Type);
                Assert.Equal("2025-05-01T12:30:00Z", (string)item["schedule"]["start"]);
                Assert.Equal("facility-1", (string)Assert.Single((JArray)item["facility_ids"]));
                Assert.False((bool)item["new_field"]);
            }
        }

        [Fact]
        public void EmptyResultAndZeroCountArePreserved()
        {
            var handler = new LocationHandler(EmptyList);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).ListAddressBookLocations(null, out var error);

                Assert.Null(error);
                Assert.Equal(0L, result.TotalItemsCount);
                Assert.Empty(result.Items);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"items\":null,\"total_items_count\":null}")]
        public void MissingOrNullResultFieldsRemainNull(string json)
        {
            var handler = new LocationHandler(json);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).ListAddressBookLocations(null, out var error);

                Assert.Null(error);
                Assert.Null(result.Items);
                Assert.Null(result.TotalItemsCount);
            }
        }

        [Theory]
        [InlineData("validation")]
        [InlineData("transport")]
        [InlineData("malformed")]
        public void FailedRequestsReturnTheSdkErrorResponse(string failure)
        {
            const string validation = "{\"status\":false,\"messages\":{\"page\":[\"Invalid page\"]}}";
            var handler = failure == "validation"
                ? new LocationHandler(validation, HttpStatusCode.NotAcceptable)
                : new LocationHandler("{broken", transportFailure: failure == "transport");
            using (var client = CreateClient(handler))
            {
                AddressBookLocationListResponse result = CreateManager(client).ListAddressBookLocations(null, out var error);

                Assert.Null(result);
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages);
                if (failure == "validation")
                    Assert.Equal("Invalid page", Assert.Single(error.Messages["page"]));
            }
        }

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };
        }

        private static Route4MeManagerV5 CreateManager(HttpClient client)
        {
            return new Route4MeManagerV5("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
        }

        private sealed class LocationHandler : HttpMessageHandler
        {
            private readonly string json;
            private readonly HttpStatusCode status;
            private readonly bool transportFailure;

            internal LocationHandler(string json, HttpStatusCode status = HttpStatusCode.OK, bool transportFailure = false)
            {
                this.json = json;
                this.status = status;
                this.transportFailure = transportFailure;
            }

            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Method = request.Method;
                Uri = request.RequestUri;
                MediaType = request.Content?.Headers.ContentType?.MediaType;
                if (request.Content != null)
                    Body = await request.Content.ReadAsStringAsync();

                if (transportFailure)
                    throw new HttpRequestException("Offline location list transport failure.");

                return new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json)))
                };
            }
        }
    }
}
