using System;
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
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookGroupsTests
    {
        [Fact]
        public void ListsGroupsAndPreservesRecursiveFilterValues()
        {
            const string payload = "{\"results\":[{\"group_id\":\"79E506E7A696B3C7A47D2D287D91C040\"," +
                "\"group_name\":\"Caf\u00e9 \\\"East\\\"\",\"group_color\":\"#000000\",\"group_icon\":\"emoji/emoji-thumbsup\"," +
                "\"member_id\":9007199254740993,\"filter\":{\"condition\":\"AND\",\"rules\":[" +
                "{\"id\":\"address_1\",\"field\":\"address_1\",\"type\":\"string\",\"input\":\"text\",\"operator\":\"contains\",\"value\":\"usa\"}," +
                "{\"condition\":\"OR\",\"rules\":[{\"field\":\"custom_data.window\",\"value\":[" +
                "\"2026-12-24T17:00:00+02:00\",17,false,null,{\"code\":\"west\"}]}]}],\"valid\":true," +
                "\"future\":{\"rank\":42,\"fraction\":0.1234567890123456789012345678}}}," +
                "{\"member_id\":0,\"filter\":{}},{}]}";
            using (var transport = new GroupsTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAddressBookGroups(out var error);

                Assert.Null(error);
                Assert.Equal(3, response.Results.Length);
                var group = response.Results[0];
                Assert.Equal("79E506E7A696B3C7A47D2D287D91C040", group.GroupId);
                Assert.Equal("Caf\u00e9 \"East\"", group.GroupName);
                Assert.Equal("#000000", group.GroupColor);
                Assert.Equal("emoji/emoji-thumbsup", group.GroupIcon);
                Assert.Equal(9007199254740993L, group.MemberId);
                Assert.Equal("AND", (string)group.Filter["condition"]);
                Assert.True((bool)group.Filter["valid"]);
                Assert.Equal("usa", (string)group.Filter["rules"][0]["value"]);
                Assert.Equal("OR", (string)group.Filter["rules"][1]["condition"]);
                var values = group.Filter["rules"][1]["rules"][0]["value"];
                Assert.Equal(JTokenType.String, values[0].Type);
                Assert.Equal("2026-12-24T17:00:00+02:00", (string)values[0]);
                Assert.Equal(17, (int)values[1]);
                Assert.False((bool)values[2]);
                Assert.Equal(JTokenType.Null, values[3].Type);
                Assert.Equal("west", (string)values[4]["code"]);
                Assert.Equal(42, (int)group.Filter["future"]["rank"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)group.Filter["future"]["fraction"]);
                Assert.True(JToken.DeepEquals(ParseJson(payload)["results"][0]["filter"], group.Filter));
                var roundTrip = ParseJson(R4MeUtils.SerializeObjectToJson(response, true));
                Assert.True(JToken.DeepEquals(group.Filter, roundTrip["results"][0]["filter"]));
                Assert.Equal(0L, response.Results[1].MemberId);
                Assert.Empty(response.Results[1].Filter);
                Assert.Null(response.Results[2].GroupId);
                Assert.Null(response.Results[2].GroupName);
                Assert.Null(response.Results[2].GroupColor);
                Assert.Null(response.Results[2].GroupIcon);
                Assert.Null(response.Results[2].MemberId);
                Assert.Null(response.Results[2].Filter);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("{\"results\":[]}")]
        [InlineData("{\"results\":null}")]
        [InlineData("{}")]
        [InlineData("null")]
        public void PreservesEmptyMissingAndNullResults(string payload)
        {
            using (var transport = new GroupsTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var response = manager.GetAddressBookGroups(out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(response);
                else if (payload == "{\"results\":[]}") Assert.Empty(response.Results);
                else Assert.Null(response.Results);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("invalid-json")]
        [InlineData("wrong-envelope")]
        [InlineData("filter-array")]
        [InlineData("filter-string")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "wrong-envelope" ? "[]"
                : failure == "filter-array" ? "{\"results\":[{\"filter\":[]}]}"
                : failure == "filter-string" ? "{\"results\":[{\"filter\":\"unexpected\"}]}" : "{";
            using (var transport = new GroupsTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBookGroups(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("400", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void LegacyGroupListingKeepsItsExistingEndpointAndArrayResponse()
        {
            using (var transport = new GroupsTransport("[{\"group_id\":\"fixture-group\",\"member_id\":\"7\"}]"))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var result = manager.GetAddressBookGroups(new AddressBookGroupParameters(), out var error);
                Assert.Equal(string.Empty, error);
                var group = Assert.Single(result);
                Assert.Equal("fixture-group", group.GroupId);
                Assert.Equal("7", group.MemberId);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal("/api.v4/address_book_group.php", transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.False(transport.HasBody);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(GroupsTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-book/groups", transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.False(transport.HasBody);
        }

        private sealed class GroupsTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public bool HasBody { get; private set; }

            public GroupsTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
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
