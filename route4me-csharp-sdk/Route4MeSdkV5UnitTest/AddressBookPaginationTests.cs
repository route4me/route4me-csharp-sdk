using System;
using System.Collections.Generic;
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
    public class AddressBookPaginationTests
    {
        [Fact]
        public void RetainsPaginationAndEveryReturnedRowValue()
        {
            const string payload = "{\"results\":[{\"address_id\":12,\"address_alias\":\"Depot\"," +
                "\"schedule_blacklist\":[\"2019-12-12\",[\"2019-12-22\",\"2019-12-31\"]]," +
                "\"facility_ids\":[\"one\",\"two\"],\"customer_name\":null,\"required_skills\":[\"lift\"]," +
                "\"address_custom_data\":{\"door\":\"west\",\"freeform\":{\"enabled\":false}}," +
                "\"future_field\":{\"values\":[null,false,0,9007199254740993,\"2026-12-03T12:34:56Z\"]}}]," +
                "\"total\":61,\"current_page\":2,\"last_page\":3,\"per_page\":30," +
                "\"fields\":[\"address_id\",\"schedule_blacklist\",\"future_field\"]}";
            using (var transport = new PaginationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var page = manager.GetAddressBookContactsPaginated(new AddressBookPaginationParameters { Page = 2 }, out var error);

                Assert.Null(error);
                Assert.Equal(61, page.Total);
                Assert.Equal(2, page.CurrentPage);
                Assert.Equal(3, page.LastPage);
                Assert.Equal(30, page.PerPage);
                Assert.Equal(new[] { "address_id", "schedule_blacklist", "future_field" }, page.Fields);
                var row = Assert.Single(page.Results);
                var expected = ParseJson(payload);
                Assert.True(JToken.DeepEquals(expected["results"][0], row));
                Assert.Equal(JTokenType.String, row["future_field"]["values"][4].Type);
                Assert.Equal(9007199254740993L, (long)row["future_field"]["values"][3]);
                Assert.Equal(JTokenType.Array, row["schedule_blacklist"][1].Type);
                Assert.True(JToken.DeepEquals(expected, ParseJson(R4MeUtils.SerializeObjectToJson(page, true))));
                AssertPaginationRequest(Assert.Single(transport.Requests));
            }
        }

        [Fact]
        public void EncodesEveryArrayValueAsASeparateEscapedQueryKey()
        {
            var fields = new[] { "address_id", "custom field/é&=+" };
            var displayList = new[] { "routed", "unrouted" };
            const string phrase = "O'Hare + café & depot=west/#";
            var parameters = new AddressBookPaginationParameters
            {
                Page = 2,
                PerPage = 7,
                Fields = fields,
                Display = "all",
                DisplayList = displayList,
                Query = phrase
            };
            using (var transport = new PaginationTransport("{\"results\":[],\"total\":0}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsPaginated(parameters, out var error));
                Assert.Null(error);
                var request = Assert.Single(transport.Requests);
                AssertPaginationRequest(request);
                var query = HttpUtility.ParseQueryString(request.Uri.Query);
                Assert.Equal(7, query.Count);
                Assert.Equal(fields, query.GetValues("fields"));
                Assert.Equal(displayList, query.GetValues("display_list"));
                Assert.Equal("2", query["page"]);
                Assert.Equal("7", query["per_page"]);
                Assert.Equal("all", query["display"]);
                Assert.Equal(phrase, query["query"]);
                var raw = request.Uri.Query.ToLowerInvariant();
                Assert.Contains("fields=address_id&fields=custom+field%2f%c3%a9%26%3d%2b", raw);
                Assert.Contains("display_list=routed&display_list=unrouted", raw);
                Assert.DoesNotContain("system.string", raw);
                Assert.DoesNotContain("fields%5b", raw);
                Assert.Same(fields, parameters.Fields);
                Assert.Same(displayList, parameters.DisplayList);
                Assert.Equal(new[] { "address_id", "custom field/é&=+" }, fields);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AbsentOptionsLeaveTheServerDefaultsUntouched(bool emptyObject)
        {
            var parameters = emptyObject
                ? new AddressBookPaginationParameters { Fields = new string[0], DisplayList = new string[0] }
                : null;
            using (var transport = new PaginationTransport("{\"results\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Empty(manager.GetAddressBookContactsPaginated(parameters, out var error).Results);
                Assert.Null(error);
                var request = Assert.Single(transport.Requests);
                AssertPaginationRequest(request);
                Assert.Equal("?api_key=fixture-key", request.Uri.Query);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"results\":[],\"total\":0,\"current_page\":1,\"last_page\":0,\"per_page\":30,\"fields\":[]}")]
        public void PreservesEmptyAndMissingResponseValues(string payload)
        {
            using (var transport = new PaginationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var page = manager.GetAddressBookContactsPaginated(null, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(page);
                else if (payload == "{}")
                {
                    Assert.Null(page.Results);
                    Assert.Null(page.Total);
                    Assert.Null(page.CurrentPage);
                    Assert.Null(page.LastPage);
                    Assert.Null(page.PerPage);
                    Assert.Null(page.Fields);
                }
                else
                {
                    Assert.Empty(page.Results);
                    Assert.Equal(0, page.Total);
                    Assert.Equal(1, page.CurrentPage);
                    Assert.Equal(0, page.LastPage);
                    Assert.Equal(30, page.PerPage);
                    Assert.Empty(page.Fields);
                }
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("malformed")]
        [InlineData("wrong-shape")]
        public void FailuresReturnTheExistingErrorResponse(string failure)
        {
            var payload = failure == "wrong-shape" ? "{\"results\":[1]}" : "{";
            using (var transport = new PaginationTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBookContactsPaginated(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "http") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertPaginationRequest(Assert.Single(transport.Requests));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NullArrayElementsReturnAnErrorBeforeSending(bool fields)
        {
            var parameters = new AddressBookPaginationParameters();
            if (fields) parameters.Fields = new string[] { null };
            else parameters.DisplayList = new[] { "routed", null };
            using (var transport = new PaginationTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetAddressBookContactsPaginated(parameters, out var error));
                Assert.False(error.Status);
                Assert.Contains("null entries", Assert.Single(error.Messages["Error"]));
                Assert.Empty(transport.Requests);
            }
        }

        [Fact]
        public void ExistingContactListKeepsItsEndpointAndResponseModel()
        {
            using (var transport = new PaginationTransport("{\"results\":[],\"total\":0,\"fields\":[]}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetAddressBookContactsPaginated(null, out var firstError));
                Assert.Null(firstError);
                var legacy = manager.GetAddressBookContacts(new AddressBookParameters(), out var secondError);
                Assert.Null(secondError);
                Assert.Empty(legacy.Results);
                Assert.Equal(0, legacy.Total);
                Assert.Equal(2, transport.Requests.Count);
                AssertPaginationRequest(transport.Requests[0]);
                Assert.Equal(new Uri(R4MEInfrastructureSettingsV5.ContactsGetAll).AbsolutePath, transport.Requests[1].Uri.AbsolutePath);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                return JToken.ReadFrom(reader);
        }

        private static void AssertPaginationRequest(CapturedRequest request)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://wh.route4me.com", request.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal("/modules/api/v5.0/address-book/addresses/index/pagination", request.Uri.AbsolutePath);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(request.Uri.Query)["api_key"]);
            Assert.False(request.HasBody);
        }

        private sealed class CapturedRequest
        {
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
        }

        private sealed class PaginationTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly List<HttpClient> clients = new List<HttpClient>();
            private readonly List<HttpResponseMessage> responses = new List<HttpResponseMessage>();
            internal readonly List<CapturedRequest> Requests = new List<CapturedRequest>();

            internal PaginationTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Assert.Equal("https://wh.route4me.com", authority);
                var client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                clients.Add(client);
                return new HttpClientHolder(client, "offline-pagination.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add(new CapturedRequest { Method = request.Method, Uri = request.RequestUri, HasBody = request.Content != null });
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                var response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                responses.Add(response);
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    foreach (var response in responses) response.Dispose();
                    foreach (var client in clients) client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
