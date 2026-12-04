using System;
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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookIdsRawTests
    {
        private const string CompleteResponse = @"{
            'results':[{
                'address_id':9007199254740993,'address_alias':'Test contact',
                'schedule_blacklist':['2030-01-01',['2030-01-02','2030-01-05'],[null,'2030-01-07']],
                'schedule':[{'enabled':false,'mode':'daily','daily':{'every':0}}],
                'cached_lat':0,'cached_lng':-0.1234567890123456789012345678,
                'facilities':[{'facility_id':'fixture-facility','future':null}],
                'address_custom_data':{'enabled':false,'zero':0,'missing':null},
                'future':{'when':'2030-01-01T10:15:30+02:00','values':[null,false,0,[],{}]}
            },null,{'address_id':42}],
            'total':9007199254740993,'future_page':{'complete':false}
        }";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void PreservesFullWidthIdsMixedBlacklistsAndCompleteJson(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var ids = new[] { 42L, 9007199254740993L, long.MaxValue, long.MinValue, 0L, -1L, 42L };
                var original = (long[])ids.Clone();
                using (var transport = new LookupTransport(CompleteResponse))
                {
                    var result = transport.Manager.GetAddressBookContactsByIdsRaw(ids, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(CompleteResponse), result));
                    Assert.Equal(9007199254740993L, (long)result["total"]);
                    Assert.Equal(9007199254740993L, (long)result["results"][0]["address_id"]);
                    Assert.Equal(JTokenType.Array, result["results"][0]["schedule_blacklist"][1].Type);
                    Assert.Equal(JTokenType.Null, result["results"][0]["schedule_blacklist"][2][0].Type);
                    Assert.Equal(-0.1234567890123456789012345678m, (decimal)result["results"][0]["cached_lng"]);
                    Assert.Equal(JTokenType.String, result["results"][0]["future"]["when"].Type);
                    Assert.Equal(original, ids);
                    AssertRequest(transport);
                    Assert.Equal("{\"address_ids\":[42,9007199254740993,9223372036854775807,-9223372036854775808,0,-1,42]}",
                        transport.Body);
                    Assert.False(transport.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PreservesOmittedAndEmptyIdLists(bool empty)
        {
            using (var transport = new LookupTransport("{\"results\":[],\"total\":0}"))
            {
                Assert.NotNull(transport.Manager.GetAddressBookContactsByIdsRaw(
                    empty ? Array.Empty<long>() : null, out var error));
                Assert.Null(error);
                Assert.Equal(empty ? "{\"address_ids\":[]}" : "{}", transport.Body);
                AssertRequest(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \r\n\t")]
        [InlineData("{}")]
        [InlineData("{\"results\":null,\"total\":null}")]
        [InlineData("{\"results\":[],\"total\":0}")]
        [InlineData("{\"results\":[null],\"total\":1}")]
        public void PreservesEmptyMissingAndNullResponseValues(string payload)
        {
            using (var transport = new LookupTransport(payload))
            {
                var result = transport.Manager.GetAddressBookContactsByIdsRaw(new[] { 42L }, out var error);
                Assert.Null(error);
                if (string.IsNullOrWhiteSpace(payload) || payload == "null") Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertRequest(transport);
                Assert.Equal("{\"address_ids\":[42]}", transport.Body);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(406, false)]
        [InlineData(404, false)]
        [InlineData(500, true)]
        public void HttpFailuresRetainTheExistingErrorRepresentation(int status, bool stringContent)
        {
            var payload = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"address_ids\":[\"Fixture rejected\"]}}"
                : "{\"status\":false,\"code\":" + status + ",\"messages\":[\"Fixture failure\"]}";
            using (var transport = new LookupTransport(payload, status, stringContent: stringContent))
            {
                Assert.Null(transport.Manager.GetAddressBookContactsByIdsRaw(new[] { 42L }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (status == 406)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["address_ids"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[stringContent ? "ErrorMessageContent" : "Response"]));
                AssertRequest(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("primitive")]
        public void TransportAndParsingFailuresRetainTheExistingErrorShape(string failure)
        {
            var payload = failure == "array" ? "[]" : failure == "primitive" ? "true" : "{\"results\":]}";
            using (var transport = new LookupTransport(payload, failure: failure))
            {
                Assert.Null(transport.Manager.GetAddressBookContactsByIdsRaw(new[] { 42L }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                if (failure == "transport")
                    Assert.Contains("Fixture transport failed", Assert.Single(error.Messages["Error"]));
                AssertRequest(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%2F%3F%26")]
        public void EncodesTheApiKeyOnceAsOneQueryValue(string apiKey)
        {
            using (var transport = new LookupTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.GetAddressBookContactsByIdsRaw(new[] { 42L }, out var error));
                Assert.Null(error);
                AssertRequest(transport, apiKey: apiKey);
                Assert.Equal("{\"address_ids\":[42]}", transport.Body);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void OmitsAnAbsentApiKey(string apiKey)
        {
            using (var transport = new LookupTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.GetAddressBookContactsByIdsRaw(new[] { 42L }, out var error));
                Assert.Null(error);
                AssertRequest(transport, apiKey: apiKey);
                Assert.Equal("{\"address_ids\":[42]}", transport.Body);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("[]", true)]
        [InlineData("[\"2030-01-01\"]", true)]
        [InlineData("[[\"2030-01-01\",\"2030-01-05\"]]", false)]
        public void ExistingTypedLookupRetainsItsWireAndBlacklistBehavior(string blacklist, bool supported)
        {
            var payload = "{\"results\":[{\"address_id\":42,\"address_alias\":\"Test contact\"," +
                "\"schedule_blacklist\":" + blacklist + "}],\"total\":1}";
            using (var transport = new LookupTransport(payload))
            {
                var result = transport.Manager.GetAddressBookContactsByIds(new[] { 42 }, out var error);
                if (supported)
                {
                    Assert.Null(error);
                    Assert.Equal(1, result.Total);
                    Assert.Equal(42, Assert.Single(result.Results).AddressId);
                    Assert.Equal(blacklist == "[]" ? Array.Empty<string>() : new[] { "2030-01-01" },
                        result.Results[0].ScheduleBlacklist);
                }
                else
                {
                    Assert.Null(result);
                    Assert.NotNull(error);
                    Assert.False(error.Status);
                    Assert.NotEmpty(error.Messages);
                }
                AssertRequest(transport, legacy: true);
                Assert.Equal("{\"address_ids\":[42]}", transport.Body);
            }
        }

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(LookupTransport transport, bool legacy = false, string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-book/addresses/show", transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 0 : 1, query.Count);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? null : apiKey, query["api_key"]);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal(legacy ? null : "utf-8", transport.Charset);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.True(transport.CanBeCanceled);
        }

        private sealed class LookupTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly string failure;
            private readonly bool stringContent;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Accept;
            internal string MediaType;
            internal string Charset;
            internal string Body;
            internal Stream RequestStream;
            internal bool CanBeCanceled;

            internal LookupTransport(string payload, int status = 200, string failure = null, bool stringContent = false,
                string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                this.stringContent = stringContent;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-address-book-ids-raw.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                MediaType = request.Content.Headers.ContentType.MediaType;
                Charset = request.Content.Headers.ContentType.CharSet;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                CanBeCanceled = cancellationToken.CanBeCanceled;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = stringContent
                        ? (HttpContent)new StringContent(payload)
                        : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly LookupTransport owner;
                internal FakeHandler(LookupTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
