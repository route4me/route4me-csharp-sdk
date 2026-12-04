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
    public class AddressBookSelectedAreaUpdateTests
    {
        private const string UpdatePath = "/modules/api/v5.0/address-book/addresses/update-by-areas";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SendsOnlyFilterAndDataWithoutChangingCallerObjects(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var filter = MakeFilter();
                filter["query"] = "Café & /?+ 日本語";
                filter["bounding_box"] = new JObject
                {
                    ["top"] = 40.73m, ["left"] = -74.1m, ["bottom"] = 0, ["right"] = 71.12m
                };
                var areas = (JArray)filter["selected_areas"];
                areas.Add(new JObject
                {
                    ["type"] = "polygon",
                    ["value"] = new JObject
                    {
                        ["points"] = new JArray(new JArray(-74, 40), new JArray(-88, 30), new JArray(-90, 25))
                    }
                });
                areas.Add(new JObject
                {
                    ["type"] = "rect",
                    ["value"] = new JObject { ["top_left"] = new JArray(50, 90), ["bottom_right"] = new JArray(48, 70) }
                });
                var data = new JObject
                {
                    ["first_name"] = "Café 東",
                    ["service_time"] = 0,
                    ["eligible_pickup"] = false,
                    ["group"] = JValue.CreateNull(),
                    ["schedule"] = new JArray(new JObject
                    {
                        ["enabled"] = false, ["mode"] = "daily", ["daily"] = new JObject { ["every"] = 1 }
                    }),
                    ["schedule_blacklist"] = new JArray("2026-12-25", new JArray("2026-12-30", "2026-12-31")),
                    ["custom_data"] = new JObject { ["at"] = "2026-12-04T10:15:30+02:00", ["code"] = "0012" }
                };
                var owner = new JObject { ["selection"] = filter, ["changes"] = data };
                var before = owner.DeepClone();
                var filterParent = filter.Parent;
                var dataParent = data.Parent;
                using (var transport = new AreaTransport("{}"))
                {
                    var result = transport.Manager.UpdateAddressBookContactsByAreas(filter, data, out var error);
                    Assert.Null(error);
                    Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                    AssertRequest(transport);
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.Equal(2, body.Count);
                    Assert.True(JToken.DeepEquals(before["selection"], body["filter"]));
                    Assert.True(JToken.DeepEquals(before["changes"], body["data"]));
                    Assert.True(JToken.DeepEquals(before, owner));
                    Assert.Same(filterParent, filter.Parent);
                    Assert.Same(dataParent, data.Parent);
                    Assert.Same(filter, owner["selection"]);
                    Assert.Same(data, owner["changes"]);
                    Assert.Equal(0, (int)body["data"]["service_time"]);
                    Assert.False((bool)body["data"]["eligible_pickup"]);
                    Assert.Equal(JTokenType.Null, body["data"]["group"].Type);
                    Assert.Equal(JTokenType.String, body["data"]["custom_data"]["at"].Type);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("/modules/api/v5.0/jobs/fixture?cursor=a%2Fb", true)]
        [InlineData("https://unrequested.example.invalid/job?cursor=a%2Fb#part", false)]
        [InlineData("https://UNREQUESTED.example.invalid:443/jobs/../job?cursor=a%2fb#part", true)]
        [InlineData(null, false)]
        public void ReturnsOriginalLocationAndRawBodyWithoutFollowingIt(string location, bool streamContent)
        {
            const string payload = " \n{\"future_field\":null,\"at\":\"2026-12-04T10:15:30Z\"}\r\n";
            using (var transport = new AreaTransport(payload, location: location, streamContent: streamContent))
            {
                var result = transport.Manager.UpdateAddressBookContactsByAreas(MakeFilter(), MakeData(), out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal(location, result.Location);
                Assert.Equal(payload, result.RawBody);
                AssertRequest(transport);
                var body = JObject.Parse(transport.Body);
                Assert.Single(((JObject)body["filter"]).Properties());
                Assert.Single(((JObject)body["data"]).Properties());
            }
        }

        [Fact]
        public void EmptyDataRemainsAnExplicitObjectForApiValidation()
        {
            using (var transport = new AreaTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateAddressBookContactsByAreas(MakeFilter(), new JObject(), out var error));
                Assert.Null(error);
                Assert.Empty((JObject)JObject.Parse(transport.Body)["data"]);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{\"selected_areas\":null}")]
        [InlineData("{\"selected_areas\":[]}")]
        [InlineData("{\"selected_areas\":{}}")]
        [InlineData("{\"selected_areas\":\"all\"}")]
        public void RequiresNonemptySelectedAreasBeforeTransport(string payload)
        {
            using (var transport = new AreaTransport("{}"))
            {
                var filter = payload == null ? null : JObject.Parse(payload);
                Assert.Null(transport.Manager.UpdateAddressBookContactsByAreas(filter, MakeData(), out var error));
                Assert.False(error.Status);
                Assert.Contains("nonempty selected_areas", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void NullDataFailsBeforeTransport()
        {
            using (var transport = new AreaTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateAddressBookContactsByAreas(MakeFilter(), null, out var error));
                Assert.False(error.Status);
                Assert.Contains("data", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("[]")]
        [InlineData("not JSON")]
        [InlineData("{")]
        public void KeepsAcceptedBodiesUnparsed(string payload)
        {
            using (var transport = new AreaTransport(payload, location: "/jobs/fixture"))
            {
                var result = transport.Manager.UpdateAddressBookContactsByAreas(MakeFilter(), MakeData(), out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal("/jobs/fixture", result.Location);
                Assert.Equal(payload, result.RawBody);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(403, true)]
        [InlineData(403, false)]
        [InlineData(404, true)]
        [InlineData(404, false)]
        [InlineData(406, true)]
        [InlineData(406, false)]
        public void RetainsTheExistingMutationErrorConventions(int status, bool streamContent)
        {
            var payload = status == 406
                ? "{\"status\":false,\"code\":406,\"messages\":{\"data.first_name\":[\"Fixture rejected\"]}}"
                : "{\"status\":false,\"messages\":[\"Fixture failure\"]}";
            using (var transport = new AreaTransport(payload, status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.UpdateAddressBookContactsByAreas(MakeFilter(), MakeData(), out var error));
                Assert.False(error.Status);
                if (status == 406 && streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["data.first_name"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void ReturnsExistingExceptionErrors(string failure)
        {
            using (var transport = new AreaTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.UpdateAddressBookContactsByAreas(MakeFilter(), MakeData(), out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport);
                Assert.False(transport.RequestBodyStream.CanRead);
            }
        }

        [Theory]
        [InlineData(200)]
        [InlineData(204)]
        public void PreservesOtherSuccessfulHttpStatuses(int status)
        {
            using (var transport = new AreaTransport("", status))
            {
                var result = transport.Manager.UpdateAddressBookContactsByAreas(MakeFilter(), MakeData(), out var error);
                Assert.Null(error);
                Assert.Equal((HttpStatusCode)status, result.StatusCode);
                Assert.Equal(string.Empty, result.RawBody);
                Assert.Null(result.Location);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void DisposesRequestAndResponseWithoutChangingTheClientTimeout()
        {
            using (var transport = new AreaTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateAddressBookContactsByAreas(MakeFilter(), MakeData(), out var error));
                Assert.Null(error);
                AssertRequest(transport);
                Assert.False(transport.RequestBodyStream.CanRead);
                Assert.True(transport.ResponseBodyStream.IsDisposed);
                Assert.Equal(TimeSpan.FromMinutes(7), transport.Client.Timeout);
            }
        }

        private static JObject MakeFilter() => new JObject
        {
            ["selected_areas"] = new JArray(new JObject
            {
                ["type"] = "circle",
                ["value"] = new JObject
                {
                    ["center"] = new JObject { ["lat"] = 0, ["lng"] = -74.0011966m }, ["distance"] = 1000
                }
            })
        };

        private static JObject MakeData() => new JObject { ["first_name"] = "Updated example" };

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(AreaTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal(UpdatePath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
        }

        private sealed class AreaTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int status;
            private readonly string location;
            private readonly bool streamContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;
            internal string Charset;
            internal Stream RequestBodyStream;
            internal TrackingStream ResponseBodyStream;

            internal AreaTransport(string payload, int status = 202, string location = null,
                bool streamContent = true, string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.location = location;
                this.streamContent = streamContent;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = new HttpClient(this, false) { BaseAddress = new Uri(authority), Timeout = TimeSpan.FromMinutes(7) };
                return new HttpClientHolder(Client, "offline-selected-area-update.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestBodyStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                ContentType = request.Content.Headers.ContentType?.MediaType;
                Charset = request.Content.Headers.ContentType?.CharSet;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage((HttpStatusCode)status);
                if (streamContent)
                {
                    ResponseBodyStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseBodyStream);
                }
                else response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                if (location != null) response.Headers.TryAddWithoutValidation("Location", location);
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); Client?.Dispose(); }
                base.Dispose(disposing);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            internal bool IsDisposed;
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
