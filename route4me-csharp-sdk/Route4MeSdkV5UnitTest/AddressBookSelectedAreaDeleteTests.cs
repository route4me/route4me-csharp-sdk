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
    public class AddressBookSelectedAreaDeleteTests
    {
        private const string DeletePath = "/modules/api/v5.0/address-book/addresses/delete-by-areas";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void PreservesSelectedAreasAndOptionalFilters(string cultureName)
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
                var before = filter.DeepClone();
                using (var transport = new AreaTransport("{}"))
                {
                    var result = transport.Manager.DeleteAddressBookContactsByAreas(filter, out var error);
                    Assert.Null(error);
                    Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                    AssertRequest(transport);
                    var body = JObject.Parse(transport.Body);
                    Assert.Single(body.Properties());
                    Assert.True(JToken.DeepEquals(before, body["filter"]));
                    Assert.True(JToken.DeepEquals(before, filter));
                    Assert.Equal(0, (int)body["filter"]["selected_areas"][0]["value"]["center"]["lat"]);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("/modules/api/v5.0/jobs/fixture?cursor=a%2Fb", true)]
        [InlineData("https://unrequested.example.invalid/job?cursor=a%2Fb#part", false)]
        [InlineData("https://UNREQUESTED.example.invalid:443/jobs/../job?cursor=a%2fb#part", true)]
        [InlineData(null, false)]
        public void ReturnsLocationWithoutRequestingIt(string location, bool streamContent)
        {
            const string payload = " \n{\"future_field\":null,\"value\":\"2026-12-04T10:15:30Z\"}\r\n";
            using (var transport = new AreaTransport(payload, location: location, streamContent: streamContent))
            {
                var result = transport.Manager.DeleteAddressBookContactsByAreas(MakeFilter(), out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal(location, result.Location);
                Assert.Equal(payload, result.RawBody);
                AssertRequest(transport);
                var filter = (JObject)JObject.Parse(transport.Body)["filter"];
                Assert.Single(filter.Properties());
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("[]")]
        [InlineData("not JSON")]
        [InlineData("{")]
        public void AcceptedBodiesRemainRaw(string payload)
        {
            using (var transport = new AreaTransport(payload, location: "/jobs/fixture"))
            {
                var result = transport.Manager.DeleteAddressBookContactsByAreas(MakeFilter(), out var error);
                Assert.Null(error);
                Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
                Assert.Equal("/jobs/fixture", result.Location);
                Assert.Equal(payload, result.RawBody);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(200)]
        [InlineData(204)]
        public void PreservesOtherSuccessfulHttpStatuses(int status)
        {
            using (var transport = new AreaTransport("", status))
            {
                var result = transport.Manager.DeleteAddressBookContactsByAreas(MakeFilter(), out var error);
                Assert.Null(error);
                Assert.Equal((HttpStatusCode)status, result.StatusCode);
                Assert.Equal(string.Empty, result.RawBody);
                Assert.Null(result.Location);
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
                Assert.Null(transport.Manager.DeleteAddressBookContactsByAreas(filter, out var error));
                Assert.False(error.Status);
                Assert.Contains("nonempty selected_areas", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PreservesExistingStructuredAndRawValidationErrors(bool streamContent)
        {
            const string payload = "{\"status\":false,\"code\":406,\"exit_code\":7,\"messages\":{\"filter.selected_areas\":[\"Fixture rejected\"]}}";
            using (var transport = new AreaTransport(payload, 406, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.DeleteAddressBookContactsByAreas(MakeFilter(), out var error));
                Assert.False(error.Status);
                if (streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal(7, error.ExitCode);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["filter.selected_areas"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData(403, true)]
        [InlineData(403, false)]
        [InlineData(404, true)]
        [InlineData(404, false)]
        public void RetainsDocumentedArrayMessageErrors(int status, bool streamContent)
        {
            const string payload = "{\"status\":false,\"messages\":[\"Fixture failure\"]}";
            using (var transport = new AreaTransport(payload, status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.DeleteAddressBookContactsByAreas(MakeFilter(), out var error));
                Assert.False(error.Status);
                Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("<html>Fixture error</html>")]
        [InlineData("{")]
        [InlineData("{\"status\":false}")]
        [InlineData("")]
        public void PreservesRawErrorFallback(string payload)
        {
            using (var transport = new AreaTransport(payload, 500))
            {
                Assert.Null(transport.Manager.DeleteAddressBookContactsByAreas(MakeFilter(), out var error));
                Assert.False(error.Status);
                Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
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
                Assert.Null(transport.Manager.DeleteAddressBookContactsByAreas(MakeFilter(), out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport);
                Assert.False(transport.RequestBodyStream.CanRead);
            }
        }

        [Fact]
        public void DisposesRequestAndResponseWithoutChangingClientTimeout()
        {
            using (var transport = new AreaTransport("{}"))
            {
                var result = transport.Manager.DeleteAddressBookContactsByAreas(MakeFilter(), out var error);
                Assert.NotNull(result);
                Assert.Null(error);
                AssertRequest(transport);
                Assert.False(transport.RequestBodyStream.CanRead);
                Assert.True(transport.ResponseBodyStream.IsDisposed);
                Assert.Equal(TimeSpan.FromMinutes(7), transport.Client.Timeout);
            }
        }

        [Fact]
        public void ExistingContactIdDeletionKeepsItsRequest()
        {
            using (var transport = new AreaTransport("{\"status\":true}", 200))
            {
                Assert.True(transport.Manager.RemoveAddressBookContacts(new[] { 17, 29 }, out var error));
                Assert.Null(error);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal(HttpMethod.Delete, transport.Method);
                Assert.Equal("/modules/api/v5.0/address-book/addresses/delete", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("fixture-key", query["api_key"]);
                var ids = (JArray)JObject.Parse(transport.Body)["address_ids"];
                Assert.Equal(2, ids.Count);
                Assert.Equal(17, (int)ids[0]);
                Assert.Equal(29, (int)ids[1]);
            }
        }

        private static JObject MakeFilter()
        {
            return new JObject
            {
                ["selected_areas"] = new JArray(new JObject
                {
                    ["type"] = "circle",
                    ["value"] = new JObject
                    {
                        ["center"] = new JObject { ["lat"] = 0, ["lng"] = -74.0011966m },
                        ["distance"] = 1000
                    }
                })
            };
        }

        private static void AssertRequest(AreaTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Delete, transport.Method);
            Assert.Equal(DeletePath, transport.Uri.AbsolutePath);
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

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = new HttpClient(this, false)
                {
                    BaseAddress = new Uri(authority), Timeout = TimeSpan.FromMinutes(7)
                };
                return new HttpClientHolder(Client, "offline-selected-area-delete.invalid");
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
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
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
                if (disposing)
                {
                    response?.Dispose();
                    Client?.Dispose();
                }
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
