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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LocationTypeListOptionsTests
    {
        [Theory]
        [InlineData(null, "{}")]
        [InlineData("{}", "{}")]
        [InlineData("{\"filters\":{}}", "{\"filters\":{}}")]
        [InlineData("{\"page\":3,\"per_page\":25}", "{\"page\":3,\"per_page\":25}")]
        [InlineData(
            "{\"filters\":{\"is_parent_type\":false,\"is_child_type\":true,\"only_custom_types\":false,\"search_query\":null},\"page\":2}",
            "{\"filters\":{\"is_parent_type\":false,\"is_child_type\":true,\"only_custom_types\":false,\"search_query\":null},\"page\":2}")]
        public void SendsTheSuppliedBodyWithoutAddingDefaults(string body, string expected)
        {
            using (var transport = new ListTransport("{}"))
            {
                var options = body == null ? null : JObject.Parse(body);
                var snapshot = options?.DeepClone();

                Assert.NotNull(transport.Manager.GetLocationTypes(options, out var error));
                Assert.Null(error);
                AssertBodyRequest(transport, expected);
                Assert.True(JToken.DeepEquals(snapshot, options));
            }
        }

        [Fact]
        public void PreservesCompletePageMetadataAndDoesNotFollowLinks()
        {
            const string response =
                "{\"data\":[{\"location_type_id\":\"fixture-id\",\"name\":\"Example\"," +
                "\"is_child_type\":false,\"root_member_id\":9007199254740993,\"extra\":null}]," +
                "\"meta\":{\"current_page\":2,\"per_page\":25,\"total\":50,\"future_at\":\"2026-12-04T10:15:30+02:00\"}," +
                "\"links\":{\"next\":\"https://wh.route4me.com/unused-page\",\"prev\":null}," +
                "\"extra\":1.234567890123456789}";
            using (var transport = new ListTransport(response))
            {
                var input = JObject.Parse("{\"filters\":{\"search_query\":\"名 & café\"},\"page\":2}");
                var result = transport.Manager.GetLocationTypes(input, out var error);

                Assert.Null(error);
                Assert.Equal("fixture-id", (string)result["data"][0]["location_type_id"]);
                Assert.False((bool)result["data"][0]["is_child_type"]);
                Assert.Equal(9007199254740993L, (long)result["data"][0]["root_member_id"]);
                Assert.Equal(JTokenType.Null, result["data"][0]["extra"].Type);
                Assert.Equal(2, (int)result["meta"]["current_page"]);
                Assert.Equal(25, (int)result["meta"]["per_page"]);
                Assert.Equal(50, (int)result["meta"]["total"]);
                Assert.Equal(JTokenType.String, result["meta"]["future_at"].Type);
                Assert.Equal("2026-12-04T10:15:30+02:00", (string)result["meta"]["future_at"]);
                Assert.Equal("https://wh.route4me.com/unused-page", (string)result["links"]["next"]);
                Assert.Equal(JTokenType.Null, result["links"]["prev"].Type);
                Assert.Equal(1.234567890123456789m, (decimal)result["extra"]);
                AssertBodyRequest(transport, input.ToString());
            }
        }

        [Theory]
        [InlineData("key%2f+/&?=例")]
        [InlineData("with&delimiter")]
        [InlineData("")]
        [InlineData(null)]
        public void PreservesConfiguredApiKeyAsOneEncodedValue(string apiKey)
        {
            using (var transport = new ListTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.GetLocationTypes(null, out var error));
                Assert.Null(error);
                AssertBodyRequest(transport, "{}", apiKey);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void PreservesEmptyAndJsonNullResponses(string response)
        {
            using (var transport = new ListTransport(response))
            {
                Assert.Null(transport.Manager.GetLocationTypes(new JObject(), out var error));
                Assert.Null(error);
                AssertBodyRequest(transport, "{}");
            }
        }

        [Theory]
        [InlineData(406, "{}")]
        [InlineData(500, "{}")]
        [InlineData(0, "{}")]
        [InlineData(200, "[]")]
        [InlineData(200, "{\"malformed\": ]}")]
        public void ReportsHttpTransportAndJsonFailures(int status, string response)
        {
            using (var transport = new ListTransport(response, status))
            {
                Assert.Null(transport.Manager.GetLocationTypes(new JObject(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertBodyRequest(transport, "{}");
            }
        }

        [Fact]
        public void ExistingListingSendsTheSameBodylessGet()
        {
            using (var transport = new ListTransport("{\"data\":[],\"meta\":{},\"links\":{}}"))
            {
                Assert.NotNull(transport.Manager.GetLocationTypes(out var error));
                Assert.Null(error);
                Assert.Equal(1, transport.Count);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/address-book/locations/types", transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                Assert.Null(transport.MediaType);
            }
        }

        private static void AssertBodyRequest(ListTransport transport, string expected, string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("wh.route4me.com", transport.Uri.Host);
            Assert.Equal("/modules/api/v5.0/address-book/locations/types", transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.True(JToken.DeepEquals(JToken.Parse(expected), JToken.Parse(transport.Body)));
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey))
            {
                Assert.Equal(0, query.Count);
            }
            else
            {
                Assert.Equal(1, query.Count);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class ListTransport : HttpMessageHandler
        {
            private readonly string response;
            private readonly int status;
            private readonly HttpClient client;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }

            internal ListTransport(string response, int status = 200, string apiKey = "fixture-key")
            {
                this.response = response;
                this.status = status;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5(apiKey,
                    _ => new HttpClientHolder(client, "offline-location-type-list-options.invalid"));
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
