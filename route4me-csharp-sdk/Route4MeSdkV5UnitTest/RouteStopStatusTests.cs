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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteStopStatusTests
    {
        private const string StopPath = "/modules/api/v5.0/route-stop-status";

        [Theory]
        [InlineData("Skipped", "en-US")]
        [InlineData("Completed", "fr-FR")]
        [InlineData("Failed", "ar-SA")]
        [InlineData("Empty", "en-US")]
        public void SendsPublishedStatusesAndFullWidthIdsWithoutChangingTheArray(string status, string cultureName)
        {
            const string response = "{\"status\":false,\"status_code\":207,\"is_success_status_code\":false," +
                "\"future\":{\"at\":\"2100-01-01T00:00:00Z\",\"amount\":0.1234567890123456789012345678," +
                "\"values\":[false,0,null,[],{}]}}";
            var ids = new[] { 9007199254740993L, long.MaxValue, 0, -1, long.MinValue, 9007199254740993L };
            var original = (long[])ids.Clone();
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new StatusTransport(response))
                {
                    var result = transport.Manager.SetRouteStopStatus(ids, status, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(response), result));
                    Assert.False((bool)result["status"]);
                    Assert.Equal(207, (int)result["status_code"]);
                    Assert.False((bool)result["is_success_status_code"]);
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                    Assert.Equal(original, ids);
                    AssertPost(transport, ids, status);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Fact]
        public void KeepsAnEmptyDestinationArrayForApiValidation()
        {
            using (var transport = new StatusTransport("{}"))
            {
                Assert.NotNull(transport.Manager.SetRouteStopStatus(Array.Empty<long>(), "Empty", out var error));
                Assert.Null(error);
                AssertPost(transport, Array.Empty<long>(), "Empty");
            }
        }

        [Fact]
        public void RejectsNullDestinationIdsBeforeTransport()
        {
            using (var transport = new StatusTransport("{}"))
            {
                Assert.Null(transport.Manager.SetRouteStopStatus(null, "Completed", out var error));
                Assert.False(error.Status);
                Assert.Contains("destinationIds", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("completed")]
        [InlineData("SKIPPED")]
        [InlineData(" Completed ")]
        [InlineData("Unknown")]
        [InlineData("0")]
        public void RejectsStatusesOutsideThePublishedValuesBeforeTransport(string status)
        {
            using (var transport = new StatusTransport("{}"))
            {
                Assert.Null(transport.Manager.SetRouteStopStatus(new[] { 42L }, status, out var error));
                Assert.False(error.Status);
                Assert.Contains("status", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"status\":false}")]
        [InlineData("{\"status\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesFalseNullAndEmptyResponseMeanings(string json)
        {
            using (var transport = new StatusTransport(json))
            {
                var result = transport.Manager.SetRouteStopStatus(new[] { 42L }, "Completed", out var error);
                Assert.Null(error);
                if (json == "null" || string.IsNullOrWhiteSpace(json)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertPost(transport, new[] { 42L }, "Completed");
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesConfiguredKeysOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new StatusTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.SetRouteStopStatus(new[] { 42L }, "Completed", out var error));
                Assert.Null(error);
                AssertPost(transport, new[] { 42L }, "Completed");
            }
        }

        [Theory]
        [InlineData("{\"status\":]}")]
        [InlineData("[]")]
        [InlineData("true")]
        public void InvalidJsonUsesTheExistingErrorShape(string json)
        {
            using (var transport = new StatusTransport(json))
            {
                Assert.Null(transport.Manager.SetRouteStopStatus(new[] { 42L }, "Completed", out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(Assert.Single(error.Messages["Error"]));
                AssertPost(transport, new[] { 42L }, "Completed");
            }
        }

        [Theory]
        [InlineData(404, true)]
        [InlineData(406, true)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresKeepStructuredAndRawErrors(int status, bool streamContent)
        {
            var json = status == 404 ? "{\"status\":false,\"code\":404}" :
                "{\"status\":false,\"code\":" + status.ToString(CultureInfo.InvariantCulture) +
                ",\"messages\":{\"destination_ids\":[\"Fixture rejected\"]}}";
            using (var transport = new StatusTransport(json, status, streamContent))
            {
                Assert.Null(transport.Manager.SetRouteStopStatus(new[] { 42L }, "Completed", out var error));
                Assert.False(error.Status);
                if (!streamContent) Assert.Equal(json, Assert.Single(error.Messages["ErrorMessageContent"]));
                else if (status == 404) Assert.Equal(json, Assert.Single(error.Messages["Response"]));
                else
                {
                    Assert.Equal(status, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["destination_ids"]));
                }
                AssertPost(transport, new[] { 42L }, "Completed");
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepErrorsAndDisposeContent(string failure)
        {
            using (var transport = new StatusTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.SetRouteStopStatus(new[] { 42L }, "Completed", out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(Assert.Single(error.Messages["Error"]));
                AssertPost(transport, new[] { 42L }, "Completed");
            }
        }

        [Theory]
        [InlineData("visited")]
        [InlineData("planned")]
        [InlineData("route")]
        public void ExistingVisitAndRouteStatusOperationsKeepTheirContracts(string operation)
        {
            var payload = operation == "planned"
                ? "{\"data\":[{\"route_id\":\"fixture-route\",\"status\":\"planned\"}]}"
                : "{\"route_id\":\"fixture-route\",\"status\":\"started\",\"is_visited\":true}";
            using (var transport = new StatusTransport(payload))
            {
                ResultResponse error;
                if (operation == "visited")
                {
                    var result = transport.Manager.MarkRouteDestinationVisited("fixture-route", 42, 0m, 0m, out error);
                    Assert.True((bool)result["is_visited"]);
                }
                else if (operation == "planned")
                {
                    var result = transport.Manager.SetPlannedRouteStatus(new[] { "fixture-route" }, out error);
                    Assert.Equal("planned", Assert.Single(result.Data).Status);
                }
                else
                {
                    var result = transport.Manager.UpdateRouteStatus("fixture-route", new RouteStatusUpdateRequest
                    {
                        Status = "started", Latitude = 0, Longitude = 0, EventTimestamp = null
                    }, out error);
                    Assert.Equal("started", result.Status);
                }
                Assert.Null(error);
                AssertCommon(transport);
                Assert.Equal(operation == "visited" ? HttpMethod.Put : HttpMethod.Post, transport.Method);
                Assert.Equal(operation == "visited" ? "/modules/api/v5.0/route-destinations" :
                    operation == "planned" ? "/modules/api/v5.0/route-status/planned" :
                    "/modules/api/v5.0/route-status/fixture-route", transport.Uri.AbsolutePath);
                var body = (JObject)Parse(transport.Body);
                if (operation == "visited")
                {
                    Assert.Equal(5, body.Count);
                    Assert.Equal("fixture-route", (string)body["route_id"]);
                    Assert.Equal(42L, (long)body["route_destination_id"]);
                    Assert.True((bool)body["is_visited"]);
                    Assert.Equal(0m, (decimal)body["lat"]);
                    Assert.Equal(0m, (decimal)body["lng"]);
                }
                else if (operation == "planned")
                {
                    Assert.Equal(1, body.Count);
                    Assert.Equal("fixture-route", (string)Assert.Single((JArray)body["route_ids"]));
                }
                else
                {
                    Assert.Equal(4, body.Count);
                    Assert.Equal("started", (string)body["status"]);
                    Assert.Equal(0m, (decimal)body["lat"]);
                    Assert.Equal(0m, (decimal)body["lng"]);
                    Assert.Equal(JTokenType.Null, body["event_timestamp"].Type);
                }
                Assert.False(transport.RequestStream.CanRead);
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

        private static void AssertPost(StatusTransport transport, long[] ids, string status)
        {
            AssertCommon(transport);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(StopPath, transport.Uri.AbsolutePath);
            var body = (JObject)Parse(transport.Body);
            Assert.Equal(2, body.Count);
            Assert.Equal(status, (string)body["status"]);
            var sent = Assert.IsType<JArray>(body["destination_ids"]);
            Assert.Equal(ids.Length, sent.Count);
            for (var index = 0; index < ids.Length; index++)
            {
                Assert.Equal(JTokenType.Integer, sent[index].Type);
                Assert.Equal(ids[index], (long)sent[index]);
            }
            Assert.False(transport.RequestStream.CanRead);
        }

        private static void AssertCommon(StatusTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.True(transport.CanBeCanceled);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? 0 : 1, query.Count);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? null : transport.ApiKey, query["api_key"]);
            if (!string.IsNullOrEmpty(transport.ApiKey)) Assert.Equal(new[] { transport.ApiKey }, query.GetValues("api_key"));
        }

        private sealed class StatusTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool streamContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal readonly Route4MeManagerV5 Manager;
            internal readonly string ApiKey;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Body;
            internal string Accept;
            internal string MediaType;
            internal string Charset;
            internal bool CanBeCanceled;
            internal Stream RequestStream;

            internal StatusTransport(string payload, int status = 200, bool streamContent = true,
                string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.status = status;
                this.streamContent = streamContent;
                this.failure = failure;
                ApiKey = apiKey;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-route-stop-status.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                CanBeCanceled = token.CanBeCanceled;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = streamContent
                        ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                        : new StringContent(payload, Encoding.UTF8, "application/json")
                };
                return response;
            }

            public void Dispose() { response?.Dispose(); Client?.Dispose(); }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly StatusTransport owner;
                internal FakeHandler(StatusTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
