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
    public class LocationTypeListTests
    {
        private const string Endpoint = "https://wh.route4me.com/modules/api/v5.0/address-book/locations/types";

        [Fact]
        public void GetsTheCompleteServerSelectedPageWithoutFollowingLinks()
        {
            var payload = new JObject
            {
                ["data"] = new JArray(
                    new JObject
                    {
                        ["location_type_id"] = "0123456789ABCDEF0123456789ABCDEF", ["name"] = "Dépôt east",
                        ["description"] = "日本語 & dispatch\nSecond line", ["is_parent_type"] = false,
                        ["is_child_type"] = true, ["root_member_id"] = 0
                    },
                    new JObject
                    {
                        ["location_type_id"] = "abcdef0123456789abcdef0123456789", ["name"] = "Store",
                        ["description"] = "", ["is_parent_type"] = true, ["is_child_type"] = false,
                        ["root_member_id"] = int.MaxValue
                    }),
                ["meta"] = new JObject
                {
                    ["current_page"] = 7, ["from"] = 13, ["last_page"] = 12, ["path"] = Endpoint,
                    ["per_page"] = 2, ["to"] = 14, ["total"] = 23,
                    ["links"] = new JArray(
                        new JObject { ["url"] = null, ["label"] = "Previous", ["active"] = false },
                        new JObject { ["url"] = Endpoint + "?page=7", ["label"] = "7", ["active"] = true })
                },
                ["links"] = new JObject
                {
                    ["first"] = Endpoint + "?page=1", ["last"] = Endpoint + "?page=12",
                    ["prev"] = Endpoint + "?page=6", ["next"] = Endpoint + "?page=8"
                }
            }.ToString();
            using (var transport = new ListTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetLocationTypes(out var error);

                Assert.Null(error);
                Assert.Equal(2, result.Data.Length);
                var first = Assert.IsType<LocationTypeResponse>(result.Data[0]);
                Assert.Equal("0123456789ABCDEF0123456789ABCDEF", first.LocationTypeId);
                Assert.Equal("Dépôt east", first.Name);
                Assert.Equal("日本語 & dispatch\nSecond line", first.Description);
                Assert.Equal(false, first.IsParentType);
                Assert.Equal(true, first.IsChildType);
                Assert.Equal(0, first.RootMemberId);
                Assert.Equal("abcdef0123456789abcdef0123456789", result.Data[1].LocationTypeId);
                Assert.Equal("Store", result.Data[1].Name);
                Assert.Equal(string.Empty, result.Data[1].Description);
                Assert.Equal(true, result.Data[1].IsParentType);
                Assert.Equal(false, result.Data[1].IsChildType);
                Assert.Equal(int.MaxValue, result.Data[1].RootMemberId);
                Assert.Equal(7L, result.Meta.CurrentPage);
                Assert.Equal(13L, result.Meta.From);
                Assert.Equal(12L, result.Meta.LastPage);
                Assert.Equal(Endpoint, result.Meta.Path);
                Assert.Equal(2L, result.Meta.PerPage);
                Assert.Equal(14L, result.Meta.To);
                Assert.Equal(23L, result.Meta.Total);
                Assert.Equal(2, result.Meta.Links.Length);
                Assert.Null(result.Meta.Links[0].Url);
                Assert.Equal("Previous", result.Meta.Links[0].Label);
                Assert.Equal(false, result.Meta.Links[0].Active);
                Assert.Equal(Endpoint + "?page=7", result.Meta.Links[1].Url);
                Assert.Equal("7", result.Meta.Links[1].Label);
                Assert.Equal(true, result.Meta.Links[1].Active);
                Assert.Equal(Endpoint + "?page=1", result.Links.First);
                Assert.Equal(Endpoint + "?page=12", result.Links.Last);
                Assert.Equal(Endpoint + "?page=6", result.Links.Prev);
                Assert.Equal(Endpoint + "?page=8", result.Links.Next);
                AssertGetRequest(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("{\"data\":null,\"meta\":null,\"links\":null}")]
        [InlineData("{\"data\":[],\"meta\":{},\"links\":{}}")]
        public void PreservesMissingNullAndEmptyCollectionValues(string payload)
        {
            using (var transport = new ListTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetLocationTypes(out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else if (payload.Contains("[]"))
                {
                    Assert.Empty(result.Data);
                    AssertNullMetadata(result.Meta);
                    Assert.Null(result.Meta.Links);
                    AssertNullLinks(result.Links);
                }
                else
                {
                    Assert.NotNull(result);
                    Assert.Null(result.Data);
                    Assert.Null(result.Meta);
                    Assert.Null(result.Links);
                }
                AssertGetRequest(transport);
            }
        }

        [Fact]
        public void PreservesNullRowsAndExplicitlyNullPageFields()
        {
            const string payload = "{\"data\":[null,{\"location_type_id\":null,\"name\":null,\"description\":null," +
                "\"is_parent_type\":null,\"is_child_type\":null,\"root_member_id\":null}]," +
                "\"meta\":{\"current_page\":null,\"from\":null,\"last_page\":null,\"path\":null," +
                "\"per_page\":null,\"to\":null,\"total\":null," +
                "\"links\":[null,{\"url\":null,\"label\":null,\"active\":null}]}," +
                "\"links\":{\"first\":null,\"last\":null,\"prev\":null,\"next\":null}}";
            using (var transport = new ListTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetLocationTypes(out var error);
                Assert.Null(error);
                Assert.Equal(2, result.Data.Length);
                Assert.Null(result.Data[0]);
                Assert.Null(result.Data[1].LocationTypeId);
                Assert.Null(result.Data[1].Name);
                Assert.Null(result.Data[1].Description);
                Assert.Null(result.Data[1].IsParentType);
                Assert.Null(result.Data[1].IsChildType);
                Assert.Null(result.Data[1].RootMemberId);
                AssertNullMetadata(result.Meta);
                Assert.Equal(2, result.Meta.Links.Length);
                Assert.Null(result.Meta.Links[0]);
                Assert.Null(result.Meta.Links[1].Url);
                Assert.Null(result.Meta.Links[1].Label);
                Assert.Null(result.Meta.Links[1].Active);
                AssertNullLinks(result.Links);
                AssertGetRequest(transport);
            }
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(2147483648L)]
        [InlineData(9007199254740993L)]
        public void PreservesWideIntegerMetadataAndExplicitEmptyValues(long value)
        {
            var payload = new JObject
            {
                ["data"] = new JArray(),
                ["meta"] = new JObject
                {
                    ["current_page"] = value, ["from"] = value, ["last_page"] = value, ["path"] = "",
                    ["per_page"] = value, ["to"] = value, ["total"] = value, ["links"] = new JArray()
                },
                ["links"] = new JObject { ["first"] = "", ["last"] = "", ["prev"] = "", ["next"] = "" }
            }.ToString();
            using (var transport = new ListTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.GetLocationTypes(out var error);
                Assert.Null(error);
                Assert.Empty(result.Data);
                Assert.Equal(value, result.Meta.CurrentPage);
                Assert.Equal(value, result.Meta.From);
                Assert.Equal(value, result.Meta.LastPage);
                Assert.Equal(string.Empty, result.Meta.Path);
                Assert.Equal(value, result.Meta.PerPage);
                Assert.Equal(value, result.Meta.To);
                Assert.Equal(value, result.Meta.Total);
                Assert.Empty(result.Meta.Links);
                Assert.Equal(string.Empty, result.Links.First);
                Assert.Equal(string.Empty, result.Links.Last);
                Assert.Equal(string.Empty, result.Links.Prev);
                Assert.Equal(string.Empty, result.Links.Next);
                AssertGetRequest(transport);
            }
        }

        [Theory]
        [InlineData(403)]
        [InlineData(500)]
        public void HttpFailuresUseTheExistingGetErrorHandling(int status)
        {
            using (var transport = new ListTransport("{\"status\":false,\"messages\":[\"Fixture error\"]}", status: (HttpStatusCode)status))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetLocationTypes(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains(status.ToString(), Assert.Single(error.Messages["Error"]));
                AssertGetRequest(transport);
            }
        }

        [Theory]
        [InlineData("transport", "{}")]
        [InlineData("canceled", "{}")]
        [InlineData("malformed", "{")]
        [InlineData("wrong-shape", "[]")]
        [InlineData("invalid-data", "{\"data\":{}}")]
        [InlineData("invalid-meta", "{\"meta\":[]}")]
        public void TransportAndParsingFailuresReturnTheExistingErrorResponse(string failure, string payload)
        {
            using (var transport = new ListTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetLocationTypes(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertGetRequest(transport);
            }
        }

        [Fact]
        public void ExistingCreateLocationTypeStillPostsRequiredFalseFlags()
        {
            using (var transport = new ListTransport("{\"name\":\"Fixture\",\"is_parent_type\":false,\"is_child_type\":false}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.CreateLocationType(new LocationTypeCreateRequest
                {
                    Name = "Fixture", IsParentType = false, IsChildType = false
                }, out var error);
                Assert.Null(error);
                Assert.Equal("Fixture", result.Name);
                Assert.Equal(false, result.IsParentType);
                Assert.Equal(false, result.IsChildType);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal(Endpoint, transport.Uri.GetLeftPart(UriPartial.Path));
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                var body = JObject.Parse(transport.Body);
                Assert.Equal("Fixture", body["name"].Value<string>());
                Assert.False(body["is_parent_type"].Value<bool>());
                Assert.False(body["is_child_type"].Value<bool>());
            }
        }

        private static void AssertNullMetadata(LocationTypeCollectionMeta meta)
        {
            Assert.NotNull(meta);
            Assert.Null(meta.CurrentPage);
            Assert.Null(meta.From);
            Assert.Null(meta.LastPage);
            Assert.Null(meta.Path);
            Assert.Null(meta.PerPage);
            Assert.Null(meta.To);
            Assert.Null(meta.Total);
        }

        private static void AssertNullLinks(LocationTypeCollectionLinks links)
        {
            Assert.NotNull(links);
            Assert.Null(links.First);
            Assert.Null(links.Last);
            Assert.Null(links.Prev);
            Assert.Null(links.Next);
        }

        private static void AssertGetRequest(ListTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(Endpoint, transport.Uri.GetLeftPart(UriPartial.Path));
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Null(transport.Body);
        }

        private sealed class ListTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly HttpStatusCode status;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;

            internal ListTransport(string payload, string failure = null, HttpStatusCode status = HttpStatusCode.OK)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-location-type-list.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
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
