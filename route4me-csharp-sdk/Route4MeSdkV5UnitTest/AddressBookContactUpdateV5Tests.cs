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
    public class AddressBookContactUpdateV5Tests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsFullPayloadAtInvariantIdWithoutChangingCallerState(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var contact = (JObject)ParseJson(@"{
                    'address_1':'717 5th Ave + café & west=1/#','cached_lat':0,'cached_lng':-73.9693864,
                    'address_2':'','service_time':0,'eligible_pickup':false,'eligible_depot':false,
                    'customer_id':null,'parent_location_id':null,'tags':[],
                    'schedule':[{'enabled':false,'mode':'daily','daily':{'every':0}}],
                    'schedule_blacklist':['2019-12-12','2019-12-31'],
                    'address_custom_data':{'door':'west','empty':''},
                    'future_field':{'value':null,'values':[false,0,[],{},'2026-12-03T12:34:56Z'],
                        'integer':9007199254740993,'decimal':0.1234567890123456789012345678}
                }");
                var owner = new JObject { ["contact"] = contact };
                var originalParent = contact.Parent;
                var original = contact.DeepClone();
                using (var transport = new ContactTransport("{}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.NotNull(manager.UpdateAddressBookContactById(9007199254740993, contact, out var error));
                    Assert.Null(error);
                    AssertPutRequest(transport, "9007199254740993");
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.True(JToken.DeepEquals(original, body));
                    Assert.Null(body["address_id"]);
                    Assert.Null(body["data"]);
                    Assert.False(body["eligible_pickup"].Value<bool>());
                    Assert.Equal(JTokenType.Null, body["customer_id"].Type);
                    Assert.Equal(JTokenType.Null, body["parent_location_id"].Type);
                    Assert.Equal(0m, body["cached_lat"].Value<decimal>());
                    Assert.Same(originalParent, contact.Parent);
                    Assert.Same(contact, owner["contact"]);
                    Assert.True(JToken.DeepEquals(original, contact));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("address_1")]
        [InlineData("cached_lat")]
        [InlineData("cached_lng")]
        public void MissingRequiredPropertyReturnsAnErrorWithoutSending(string missingProperty)
        {
            var contact = RequiredContact();
            contact.Remove(missingProperty);
            var original = contact.DeepClone();
            using (var transport = new ContactTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateAddressBookContactById(42, contact, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains(missingProperty, Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
                Assert.True(JToken.DeepEquals(original, contact));
            }
        }

        [Fact]
        public void MissingContactReturnsAnErrorWithoutSending()
        {
            using (var transport = new ContactTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateAddressBookContactById(42, null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("contact", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void ZeroCoordinatesRemainPresentWithoutInventingOptionalFields()
        {
            using (var transport = new ContactTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.UpdateAddressBookContactById(42, RequiredContact(), out var error));
                Assert.Null(error);
                AssertPutRequest(transport);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(3, body.Count);
                Assert.Equal("Example address", body["address_1"].Value<string>());
                Assert.Equal(0m, body["cached_lat"].Value<decimal>());
                Assert.Equal(0m, body["cached_lng"].Value<decimal>());
                Assert.Null(body["service_time"]);
                Assert.Null(body["eligible_pickup"]);
            }
        }

        [Fact]
        public void RetainsTheCompleteContactResponseWithoutAnEnvelope()
        {
            const string payload = "{\"address_id\":9007199254740993,\"address_alias\":\"Depot\"," +
                "\"schedule_blacklist\":[\"2019-12-12\",[\"2019-12-22\",\"2019-12-31\"]]," +
                "\"customer_id\":null,\"address_custom_data\":{\"door\":\"west\",\"enabled\":false}," +
                "\"facilities\":[{\"facility_id\":\"ABC\",\"future_facility\":null}]," +
                "\"future_field\":{\"decimal\":0.1234567890123456789012345678," +
                "\"values\":[null,false,0,\"2026-12-03T12:34:56Z\"]}}";
            using (var transport = new ContactTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.UpdateAddressBookContactById(42, RequiredContact(), out var error);
                Assert.Null(error);
                Assert.Equal(9007199254740993L, result["address_id"].Value<long>());
                Assert.Equal(JTokenType.String, result["future_field"]["values"][3].Type);
                Assert.Equal(0.1234567890123456789012345678m, result["future_field"]["decimal"].Value<decimal>());
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Null(result["results"]);
                AssertPutRequest(transport);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("{}")]
        public void PreservesNullAndEmptyResponseObjects(string payload)
        {
            using (var transport = new ContactTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.UpdateAddressBookContactById(42, RequiredContact(), out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else Assert.Empty(result);
                AssertPutRequest(transport);
            }
        }

        [Theory]
        [InlineData(403)]
        [InlineData(404)]
        [InlineData(406)]
        public void HttpFailuresRetainTheExistingErrorRepresentation(int status)
        {
            var payload = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"cached_lat\":[\"Fixture rejected\"]}}"
                : "{\"status\":false,\"code\":" + status + ",\"error\":\"Fixture failure\",\"messages\":[\"Fixture rejection\"]}";
            using (var transport = new ContactTransport(payload, status: (HttpStatusCode)status, stringContent: status != 406))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateAddressBookContactById(42, RequiredContact(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (status != 406)
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["cached_lat"]));
                }
                AssertPutRequest(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void TransportAndParsingFailuresReturnTheExistingErrorResponse(string failure)
        {
            var payload = failure == "array" ? "[]" : failure == "scalar" ? "42" : "{";
            using (var transport = new ContactTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateAddressBookContactById(42, RequiredContact(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertPutRequest(transport);
            }
        }

        private static JObject RequiredContact()
        {
            return new JObject { ["address_1"] = "Example address", ["cached_lat"] = 0, ["cached_lng"] = 0 };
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

        private static void AssertPutRequest(ContactTransport transport, string addressId = "42")
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/address-book/addresses/" + addressId, transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal("?api_key=fixture-key", transport.Uri.Query);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.NotNull(transport.Body);
        }

        private sealed class ContactTransport : HttpMessageHandler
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

            internal ContactTransport(string payload, string failure = null, HttpStatusCode status = HttpStatusCode.OK,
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
                return new HttpClientHolder(client, "offline-contact-update.invalid");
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
