using System;
using System.Collections.Specialized;
using System.IO;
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
    public class LegacyAddressBookGroupSearchTests
    {
        [Fact]
        public void PreservesTheRequestAndTheCompletePublishedResponse()
        {
            const string response =
                "{\"results\":[[9007199254740993,\"North\"],[42,null]]," +
                "\"fields\":[\"address_id\",\"address_group\"],\"total\":9007199254740993," +
                "\"extra\":{\"at\":\"2026-12-04T10:15:30+02:00\",\"set\":false,\"number\":1.234567890123456789}}";
            using (var transport = new SearchTransport(response))
            {
                var options = new JObject
                {
                    ["fields"] = new JArray("address_id", "address_group"),
                    ["offset"] = 0,
                    ["limit"] = 10,
                    ["filter"] = new JObject
                    {
                        ["query"] = "A & B+/ café?%26",
                        ["display"] = "all",
                        ["explicit"] = false,
                        ["extra"] = JValue.CreateNull()
                    }
                };
                var snapshot = options.DeepClone();

                var result = transport.Manager.SearchAddressBookGroups(options, out var error);

                Assert.Empty(error);
                var rows = Assert.IsType<JArray>(result["results"]);
                Assert.Equal(9007199254740993L, (long)rows[0][0]);
                Assert.Equal("North", (string)rows[0][1]);
                Assert.Equal(JTokenType.Null, rows[1][1].Type);
                Assert.Equal("address_group", (string)result["fields"][1]);
                Assert.Equal(9007199254740993L, (long)result["total"]);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal("2026-12-04T10:15:30+02:00", (string)result["extra"]["at"]);
                Assert.False((bool)result["extra"]["set"]);
                Assert.Equal(1.234567890123456789m, (decimal)result["extra"]["number"]);
                Assert.True(JToken.DeepEquals(snapshot, options));
                var query = AssertSearch(transport, snapshot);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        [Theory]
        [InlineData("835")]
        [InlineData("")]
        [InlineData("v%2f+?/&=例")]
        public void EncodesSuppliedVersionAsOneQueryValue(string appVersion)
        {
            const string apiKey = "fixture%2f+?/&=名字";
            using (var transport = new SearchTransport("{}", apiKey: apiKey))
            {
                var options = new JObject();
                Assert.NotNull(transport.Manager.SearchAddressBookGroups(options, out var error, appVersion));
                Assert.Empty(error);
                var query = AssertSearch(transport, options);
                Assert.Equal(2, query.Count);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(appVersion, Assert.Single(query.GetValues("app_version")));
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void OmitsAbsentKeysWithoutAddingBodyDefaults(string apiKey)
        {
            using (var transport = new SearchTransport("{}", apiKey: apiKey))
            {
                var options = new JObject { ["filter"] = JValue.CreateNull() };

                Assert.NotNull(transport.Manager.SearchAddressBookGroups(options, out var error));
                Assert.Empty(error);
                Assert.Equal(0, AssertSearch(transport, options).Count);
            }
        }

        [Fact]
        public void RejectsNullBodyWithoutMakingARequest()
        {
            using (var transport = new SearchTransport("{}"))
            {
                Assert.Null(transport.Manager.SearchAddressBookGroups(null, out var error));
                Assert.Contains("options", error);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void PreservesEmptyOrJsonNullResponses(string body)
        {
            using (var transport = new SearchTransport(body))
            {
                var options = new JObject();

                Assert.Null(transport.Manager.SearchAddressBookGroups(options, out var error));
                Assert.Empty(error);
                AssertSearch(transport, options);
            }
        }

        [Theory]
        [InlineData(400, "{\"private\":\"fixture-private-response\"}")]
        [InlineData(404, "{}")]
        [InlineData(406, "{}")]
        [InlineData(500, "{}")]
        [InlineData(0, "{}")]
        [InlineData(200, "[]")]
        [InlineData(200, "{\"malformed\": ]}")]
        public void ReturnsFixedErrorsWithoutRequestOrResponseValues(int status, string response)
        {
            using (var transport = new SearchTransport(response, status))
            {
                var options = new JObject();

                Assert.Null(transport.Manager.SearchAddressBookGroups(options, out var error));
                Assert.NotEmpty(error);
                Assert.DoesNotContain("fixture", error);
                AssertSearch(transport, options);
            }
        }

        [Fact]
        public void ExistingLegacyGroupListStillUsesItsBodylessGet()
        {
            using (var transport = new SearchTransport("[]"))
            {
                Assert.Empty(transport.Manager.GetAddressBookGroups(new AddressBookGroupParameters(), out var error));
                Assert.True(string.IsNullOrEmpty(error));
                Assert.Equal(1, transport.Count);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api.v4/address_book_group.php", transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                Assert.Null(transport.MediaType);
            }
        }

        private static NameValueCollection AssertSearch(SearchTransport transport, JToken expected)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("api.route4me.com", transport.Uri.Host);
            Assert.Equal("/api.v4/address_book.php", transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.True(JToken.DeepEquals(expected, JObject.Parse(transport.Body)));
            return HttpUtility.ParseQueryString(transport.Uri.Query);
        }

        private sealed class SearchTransport : HttpMessageHandler
        {
            private readonly string response;
            private readonly int status;
            private readonly HttpClient client;

            internal Route4MeManager Manager { get; }
            internal int Count { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }

            internal SearchTransport(string response, int status = 200, string apiKey = "fixture-key")
            {
                this.response = response;
                this.status = status;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://api.route4me.com") };
                Manager = new Route4MeManager(apiKey,
                    _ => new HttpClientHolder(client, "offline-legacy-address-book-group-search.invalid"));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Method = request.Method;
                Uri = request.RequestUri;
                MediaType = request.Content?.Headers.ContentType?.MediaType;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (status == 0) throw new HttpRequestException("Fixture transport failure.");

                return new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(response)))
                };
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
