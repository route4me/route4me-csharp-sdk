using System;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookDisplaySearchTests
    {
        [Theory]
        [InlineData("all")]
        [InlineData("routed")]
        [InlineData("unrouted")]
        public void SendsTheExplicitFilterAndPreservesTheCompleteResponse(string display)
        {
            const string response =
                "{\"results\":[[\"Example\",null],[\"Another\",\"fixture@example.invalid\"]]," +
                "\"fields\":[\"first_name\",\"address_email\"],\"total\":9007199254740993," +
                "\"extra\":{\"at\":\"2026-12-04T10:15:30+02:00\",\"present\":false,\"value\":1.234567890123456789}}";
            using (var transport = new SearchTransport(response))
            {
                var input = new AddressBookParameters { Fields = "first_name,address_email", Display = display };
                var result = transport.Manager.SearchAddressBookLocationsByDisplay(input, out var error);

                Assert.Empty(error);
                Assert.Equal(2, result["results"].Count());
                Assert.Equal("Example", (string)result["results"][0][0]);
                Assert.Equal(JTokenType.Null, result["results"][0][1].Type);
                Assert.Equal("address_email", (string)result["fields"][1]);
                Assert.Equal(9007199254740993L, (long)result["total"]);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal("2026-12-04T10:15:30+02:00", (string)result["extra"]["at"]);
                Assert.False((bool)result["extra"]["present"]);
                Assert.Equal(1.234567890123456789m, (decimal)result["extra"]["value"]);
                var query = AssertRequest(transport);
                Assert.Equal(3, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(display, query["display"]);
                Assert.Equal("first_name,address_email", query["fields"]);
                Assert.Equal(display, input.Display);
            }
        }

        [Fact]
        public void PreservesExplicitSearchPaginationAndTheApiKeyAsSingleValues()
        {
            const string key = "fixture%2f+?/&=名字";
            const string search = "A & B+/ café?%26";
            using (var transport = new SearchTransport("{}", key))
            {
                var input = new AddressBookParameters
                {
                    Display = "routed", Fields = "first_name,address_email", Query = search, Offset = 0,
                    Limit = uint.MaxValue, AddressId = "123"
                };

                Assert.NotNull(transport.Manager.SearchAddressBookLocationsByDisplay(input, out var error));
                Assert.Empty(error);
                var query = AssertRequest(transport);
                Assert.Equal(6, query.Count);
                Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(search, Assert.Single(query.GetValues("query")));
                Assert.Equal("0", query["offset"]);
                Assert.Equal("4294967295", query["limit"]);
                Assert.Null(query["address_id"]);
                Assert.Equal(search, input.Query);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void OmitsAnAbsentApiKeyAndPreservesExplicitEmptySearchText(string key)
        {
            using (var transport = new SearchTransport("{}", key))
            {
                var input = new AddressBookParameters { Display = "all", Fields = "first_name", Query = "" };

                Assert.NotNull(transport.Manager.SearchAddressBookLocationsByDisplay(input, out var error));
                Assert.Empty(error);
                var query = AssertRequest(transport);
                Assert.Equal(3, query.Count);
                Assert.Null(query["api_key"]);
                Assert.Equal("", query["query"]);
                Assert.Null(query["offset"]);
                Assert.Null(query["limit"]);
            }
        }

        [Fact]
        public void RejectsNullParametersWithoutMakingARequest()
        {
            using (var transport = new SearchTransport("{}"))
            {
                Assert.Null(transport.Manager.SearchAddressBookLocationsByDisplay(null, out var error));
                Assert.Contains("fields", error);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t ")]
        public void RejectsMissingFieldsWithoutMakingARequest(string fields)
        {
            using (var transport = new SearchTransport("{}"))
            {
                var input = new AddressBookParameters { Display = "all", Fields = fields };
                Assert.Null(transport.Manager.SearchAddressBookLocationsByDisplay(input, out var error));
                Assert.Contains("fields", error);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Routed")]
        [InlineData("all&routed=yes")]
        public void RejectsOtherDisplayValuesWithoutMakingARequest(string display)
        {
            using (var transport = new SearchTransport("{}"))
            {
                var input = new AddressBookParameters { Display = display, Fields = "first_name" };
                Assert.Null(transport.Manager.SearchAddressBookLocationsByDisplay(input, out var error));
                Assert.Contains("display", error);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void PreservesEmptyOrNullSuccessResponses(string body)
        {
            using (var transport = new SearchTransport(body))
            {
                var input = new AddressBookParameters { Fields = "first_name", Display = "all" };
                Assert.Null(transport.Manager.SearchAddressBookLocationsByDisplay(input, out var error));
                Assert.Empty(error);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(400, "{\"private\":\"fixture-private-response\"}")]
        [InlineData(500, "{}")]
        [InlineData(0, "{}")]
        [InlineData(200, "[]")]
        [InlineData(200, "{\"malformed\": ]}")]
        public void ReturnsFixedErrorsWithoutRequestOrResponseValues(int status, string payload)
        {
            using (var transport = new SearchTransport(payload, status: status))
            {
                var input = new AddressBookParameters { Fields = "first_name", Display = "all" };
                Assert.Null(transport.Manager.SearchAddressBookLocationsByDisplay(input, out var error));
                Assert.NotEmpty(error);
                Assert.DoesNotContain("fixture", error);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExistingSelectedFieldSearchRetainsItsRequest()
        {
            using (var transport = new SearchTransport("{\"results\":[],\"fields\":[\"first_name\"],\"total\":0}"))
            {
                var input = new AddressBookParameters
                {
                    Display = "unrouted", Fields = "first_name", Query = "legacy", Offset = 1, Limit = 2
                };

                Assert.NotNull(transport.Manager.SearchAddressBookLocation(input, out var mapped, out var error));
                Assert.Empty(mapped);
                Assert.True(string.IsNullOrEmpty(error));
                var query = AssertRequest(transport);
                Assert.Null(query["display"]);
                Assert.Equal("first_name", query["fields"]);
                Assert.Equal("legacy", query["query"]);
                Assert.Equal("1", query["offset"]);
                Assert.Equal("2", query["limit"]);
            }
        }

        [Fact]
        public void ExistingFullContactListStillSendsItsDisplayField()
        {
            using (var transport = new SearchTransport("{\"results\":[],\"total\":0}"))
            {
                var input = new AddressBookParameters { Display = "routed" };

                Assert.Empty(transport.Manager.GetAddressBookContacts(input, out var total, out var error));
                Assert.Equal(0u, total);
                Assert.True(string.IsNullOrEmpty(error));
                var query = AssertRequest(transport);
                Assert.Equal("routed", query["display"]);
                Assert.Null(query["fields"]);
            }
        }

        private static NameValueCollection AssertRequest(SearchTransport transport)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("api.route4me.com", transport.Uri.Host);
            Assert.Equal("/api.v4/address_book.php", transport.Uri.AbsolutePath);
            Assert.False(transport.HadContent);
            return HttpUtility.ParseQueryString(transport.Uri.Query);
        }

        private sealed class SearchTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int status;
            private readonly HttpClient client;

            internal Route4MeManager Manager { get; }
            internal int Count { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal bool HadContent { get; private set; }

            internal SearchTransport(string payload, string key = "fixture-key", int status = 200)
            {
                this.payload = payload;
                this.status = status;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://api.route4me.com") };
                Manager = new Route4MeManager(key,
                    _ => new HttpClientHolder(client, "offline-legacy-address-book-search.invalid"));
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                HadContent = request.Content != null;
                if (status == 0) throw new HttpRequestException("fixture-private-response");

                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                });
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
