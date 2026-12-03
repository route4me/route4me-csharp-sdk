using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookBatchUpdateTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SendsFlatChangesAndExactIdsWithoutChangingCallerValues(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var changes = (JObject)ParseJson(@"{
                    'address_alias':'West depot + café & gate=1/#',
                    'address_2':'','cached_lat':0,'cached_lng':-79.102999,
                    'service_time':0,'eligible_pickup':false,'eligible_depot':false,
                    'customer_id':null,'tags':[],
                    'schedule':[{'enabled':false,'mode':'daily','daily':{'every':0}}],
                    'schedule_blacklist':['2019-12-12',['2019-12-22','2019-12-31']],
                    'address_custom_data':{'door':'west','empty':'','optional':null},
                    'future_field':{'value':null,'values':[false,0,[],{},'2026-12-03T12:34:56Z'],
                        'integer':9007199254740993,'decimal':0.1234567890123456789012345678}
                }");
                var owner = new JObject { ["changes"] = changes };
                var originalParent = changes.Parent;
                var originalChanges = changes.DeepClone();
                var ids = new long[] { 17, 9007199254740993, 17 };
                using (var transport = new UpdateTransport("{\"results\":[]}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.NotNull(manager.UpdateAddressBookContactsByIds(ids, changes, out var error));
                    Assert.Null(error);
                    AssertPutRequest(transport);
                    var body = (JObject)ParseJson(transport.Body);
                    var expected = (JObject)originalChanges.DeepClone();
                    expected["address_ids"] = new JArray(ids);
                    Assert.True(JToken.DeepEquals(expected, body));
                    Assert.Null(body["data"]);
                    Assert.False(body["eligible_pickup"].Value<bool>());
                    Assert.Equal(JTokenType.Null, body["customer_id"].Type);
                    Assert.Equal(0, body["service_time"].Value<int>());
                    Assert.Same(originalParent, changes.Parent);
                    Assert.Same(changes, owner["changes"]);
                    Assert.True(JToken.DeepEquals(originalChanges, changes));
                    Assert.Equal(new long[] { 17, 9007199254740993, 17 }, ids);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void ExplicitIdsDetermineTargetsWithoutChangingTheReservedCallerProperty()
        {
            var originalIds = new JArray(999, 1000);
            var changes = new JObject { ["address_ids"] = originalIds, ["address_alias"] = "Depot" };
            var original = changes.DeepClone();
            using (var transport = new UpdateTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.UpdateAddressBookContactsByIds(new long[] { 17, 18 }, changes, out var error));
                Assert.Null(error);
                AssertPutRequest(transport);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(2, body.Count);
                Assert.True(JToken.DeepEquals(new JArray(17, 18), body["address_ids"]));
                Assert.Equal("Depot", body["address_alias"].Value<string>());
                Assert.Same(originalIds, changes["address_ids"]);
                Assert.True(JToken.DeepEquals(original, changes));
            }
        }

        [Fact]
        public void EmptyIdsAndEmptyChangesRemainExplicit()
        {
            using (var transport = new UpdateTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.UpdateAddressBookContactsByIds(new long[0], new JObject(), out var error));
                Assert.Null(error);
                AssertPutRequest(transport);
                Assert.Equal("{\"address_ids\":[]}", transport.Body);
            }
        }

        [Fact]
        public void NullChangesSendsOnlyIdsWithoutInventingUpdateFields()
        {
            using (var transport = new UpdateTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.UpdateAddressBookContactsByIds(new long[] { 17 }, null, out var error));
                Assert.Null(error);
                AssertPutRequest(transport);
                Assert.Equal("{\"address_ids\":[17]}", transport.Body);
            }
        }

        [Fact]
        public void MissingIdsReturnsAnErrorWithoutSending()
        {
            var changes = new JObject { ["address_alias"] = "Depot" };
            using (var transport = new UpdateTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateAddressBookContactsByIds(null, changes, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("addressIds", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
                Assert.Equal("Depot", changes["address_alias"].Value<string>());
            }
        }

        [Fact]
        public void RetainsResultsOnlyEnvelopeAndCompleteContactRows()
        {
            const string payload = "{\"results\":[{\"address_id\":9007199254740993,\"address_alias\":\"Depot\"," +
                "\"schedule_blacklist\":[\"2019-12-12\",[\"2019-12-22\",\"2019-12-31\"]]," +
                "\"customer_id\":null,\"address_custom_data\":{\"door\":\"west\",\"enabled\":false}," +
                "\"facilities\":[{\"facility_id\":\"ABC\",\"future_facility\":null}]," +
                "\"future_field\":{\"decimal\":0.1234567890123456789012345678," +
                "\"values\":[null,false,0,\"2026-12-03T12:34:56Z\"]}},{\"address_id\":18}]}";
            using (var transport = new UpdateTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.UpdateAddressBookContactsByIds(new long[] { 9007199254740993, 18 }, null, out var error);
                Assert.Null(error);
                Assert.Equal(2, result.Results.Length);
                var row = result.Results[0];
                Assert.Equal(9007199254740993L, row["address_id"].Value<long>());
                Assert.Equal(JTokenType.String, row["future_field"]["values"][3].Type);
                Assert.Equal(0.1234567890123456789012345678m, row["future_field"]["decimal"].Value<decimal>());
                var expected = ParseJson(payload);
                Assert.True(JToken.DeepEquals(expected["results"][0], row));
                Assert.True(JToken.DeepEquals(expected["results"][1], result.Results[1]));
                var serialized = (JObject)ParseJson(R4MeUtils.SerializeObjectToJson(result, true));
                Assert.True(JToken.DeepEquals(expected, serialized));
                Assert.Single(serialized.Properties());
                AssertPutRequest(transport);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("{\"results\":null}")]
        [InlineData("{\"results\":[]}")]
        public void PreservesEmptyAndMissingResults(string payload)
        {
            using (var transport = new UpdateTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.UpdateAddressBookContactsByIds(new long[] { 17 }, null, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else if (payload.Contains("[]")) Assert.Empty(result.Results);
                else Assert.Null(result.Results);
                AssertPutRequest(transport);
            }
        }

        [Theory]
        [InlineData(403)]
        [InlineData(406)]
        public void HttpFailuresRetainTheExistingErrorRepresentation(int status)
        {
            var payload = status == 403
                ? "{\"status\":false,\"code\":403,\"error\":\"Read-only access\",\"messages\":[\"Fixture forbidden\"]}"
                : "{\"status\":false,\"code\":406,\"messages\":{\"address_ids\":[\"Fixture rejected\"]}}";
            using (var transport = new UpdateTransport(payload, status: (HttpStatusCode)status, stringContent: status == 403))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateAddressBookContactsByIds(new long[] { 17 }, null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (status == 403)
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["address_ids"]));
                }
                AssertPutRequest(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("wrong-shape")]
        [InlineData("invalid-row")]
        public void TransportAndParsingFailuresReturnTheExistingErrorResponse(string failure)
        {
            var payload = failure == "wrong-shape" ? "[]" : failure == "invalid-row" ? "{\"results\":[1]}" : "{";
            using (var transport = new UpdateTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateAddressBookContactsByIds(new long[] { 17 }, null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertPutRequest(transport);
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

        private static void AssertPutRequest(UpdateTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/address-book/addresses/batch-update", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal("?api_key=fixture-key", transport.Uri.Query);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.NotNull(transport.Body);
        }

        private sealed class UpdateTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly HttpStatusCode status;
            private readonly bool stringContent;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal UpdateTransport(string payload, string failure = null, HttpStatusCode status = HttpStatusCode.OK,
                bool stringContent = false)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                this.stringContent = stringContent;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-batch-update.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType.MediaType;
                    Charset = request.Content.Headers.ContentType.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(status)
                {
                    Content = stringContent
                        ? (HttpContent)new StringContent(payload, Encoding.UTF8, "application/json")
                        : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
