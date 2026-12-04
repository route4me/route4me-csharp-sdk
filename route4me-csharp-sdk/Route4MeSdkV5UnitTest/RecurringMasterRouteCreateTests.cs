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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RecurringMasterRouteCreateTests
    {
        private const string MasterRoutesPath = "/modules/api/v5.0/recurring-routes/master-routes";
        private const string ResponseJson = @"{
            'status':true,
            'data':{'route_id':'fixture-route','route_name':'Fixture route','schedule_uid':'fixture-schedule',
                'member_id':9007199254740993,'vehicle_id':null,
                'schedule':{'enabled':false,'mode':'daily','daily':{'every':2},
                    'from':'2030-01-01','timestamp':4102444800}},
            'future':{'at':'2030-01-01T10:15:30+02:00','amount':0.1234567890123456789012345678,
                'values':[false,0,null,[],{}]}
        }";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsThePublishedFieldsAndPreservesTheFullStatusDataResponse(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var schedule = "{\"enabled\":true,\"mode\":\"daily\",\"daily\":{\"every\":2}," +
                    "\"from\":\"2030-01-01\",\"timestamp\":4102444800}";
                var request = new JObject
                {
                    ["route_id"] = "fixture-route",
                    ["route_name"] = "Fixture café 日本語",
                    ["member_id"] = 9007199254740993L,
                    ["vehicle_id"] = "fixture-vehicle",
                    ["name"] = "Fixture recurrence",
                    ["schedule_blacklist"] = new JArray("2030-02-01"),
                    ["schedule"] = schedule,
                    ["timezone"] = "America/New_York",
                    ["advance_interval"] = 0,
                    ["advance_schedule_interval_days"] = 2,
                    ["sync"] = false,
                    ["future"] = Parse("{\"amount\":0.1234567890123456789012345678,\"missing\":null}")
                };
                var owner = new JObject { ["request"] = request };
                var parent = request.Parent;
                var blacklist = request["schedule_blacklist"];
                var before = request.ToString(Formatting.None);
                using (var transport = new MasterTransport(ResponseJson))
                {
                    var result = transport.Manager.CreateRecurringMasterRoute(request, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(ResponseJson), result));
                    Assert.True((bool)result["status"]);
                    Assert.IsType<JObject>(result["data"]);
                    Assert.Equal("fixture-route", (string)result["data"]["route_id"]);
                    Assert.Equal(9007199254740993L, (long)result["data"]["member_id"]);
                    Assert.Equal(JTokenType.Null, result["data"]["vehicle_id"].Type);
                    Assert.Equal(4102444800L, (long)result["data"]["schedule"]["timestamp"]);
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                    Assert.Null(result["route_id"]);
                    Assert.Equal(before, transport.Body);
                    var sent = Parse(transport.Body);
                    Assert.Equal(JTokenType.String, sent["schedule"].Type);
                    Assert.Equal(schedule, (string)sent["schedule"]);
                    Assert.False((bool)sent["sync"]);
                    Assert.Equal(0, (int)sent["advance_interval"]);
                    Assert.Null(sent["parameters"]);
                    Assert.Null(sent["addresses"]);
                    Assert.Same(parent, request.Parent);
                    Assert.Same(request, owner["request"]);
                    Assert.Same(blacklist, request["schedule_blacklist"]);
                    Assert.Equal(before, request.ToString(Formatting.None));
                    AssertPost(transport);
                    Assert.False(transport.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesConfiguredKeysOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new MasterTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.CreateRecurringMasterRoute(new JObject(), out var error));
                Assert.Null(error);
                AssertPost(transport);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
                else Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            }
        }

        [Fact]
        public void RejectsNullRequestBeforeTransport()
        {
            using (var transport = new MasterTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateRecurringMasterRoute(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("request", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"route_id\":\"fixture-route\"}")]
        [InlineData("{\"schedule\":null,\"vehicle_id\":null,\"sync\":false}")]
        [InlineData("{\"schedule_blacklist\":[],\"advance_interval\":0,\"name\":\"\"}")]
        [InlineData("{\"schedule\":{\"enabled\":false,\"daily\":{\"every\":2}},\"future\":[null,0,false]}")]
        public void PreservesOmissionNullAndSuppliedJsonWithoutCoercion(string json)
        {
            var request = (JObject)Parse(json);
            using (var transport = new MasterTransport("{}"))
            {
                Assert.NotNull(transport.Manager.CreateRecurringMasterRoute(request, out var error));
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(request, Parse(transport.Body)));
                Assert.Equal(request.ToString(Formatting.None), transport.Body);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"status\":false,\"data\":null}")]
        [InlineData("{\"status\":null,\"data\":{}}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RetainsFalseNullAndEmptyResponseMeanings(string json)
        {
            using (var transport = new MasterTransport(json))
            {
                var result = transport.Manager.CreateRecurringMasterRoute(new JObject(), out var error);
                Assert.Null(error);
                if (json == "null" || string.IsNullOrWhiteSpace(json)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertPost(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("{\"status\":]}")]
        [InlineData("[]")]
        [InlineData("true")]
        public void InvalidJsonUsesTheExistingErrorShape(string json)
        {
            using (var transport = new MasterTransport(json))
            {
                Assert.Null(transport.Manager.CreateRecurringMasterRoute(new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertPost(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(404, true)]
        [InlineData(406, true)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresPreserveStructuredAndRawErrors(int status, bool streamContent)
        {
            var payload = status == 404 ? "{\"status\":false,\"code\":404}" :
                "{\"status\":false,\"code\":" + status.ToString(CultureInfo.InvariantCulture) +
                ",\"messages\":{\"route_id\":[\"Fixture rejected\"]}}";
            using (var transport = new MasterTransport(payload, status, streamContent))
            {
                Assert.Null(transport.Manager.CreateRecurringMasterRoute(new JObject(), out var error));
                Assert.False(error.Status);
                if (!streamContent) Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else if (status == 404) Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                else
                {
                    Assert.Equal(status, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["route_id"]));
                }
                AssertPost(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresDisposeTheRequestContent(string failure)
        {
            using (var transport = new MasterTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.CreateRecurringMasterRoute(new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertPost(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingScheduleReadAndReplacementKeepTheirPaths(bool replace)
        {
            const string payload = "{\"data\":[{\"route_id\":\"fixture-route\",\"schedule_uid\":\"fixture-schedule\"}]}";
            const string routeId = "fixture-route";
            using (var transport = new MasterTransport(payload))
            {
                ResultResponse error;
                var result = replace
                    ? transport.Manager.ReplaceRouteSchedule(routeId, new JObject { ["schedule"] = "fixture-schedule" }, out error)
                    : transport.Manager.GetRouteSchedule(routeId, out error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertCommon(transport);
                Assert.Equal(replace ? HttpMethod.Put : HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/recurring-routes/route-schedules/" +
                    (replace ? "replace/" : string.Empty) + routeId, transport.Uri.AbsolutePath);
                if (replace)
                    Assert.Equal("{\"schedule\":\"fixture-schedule\"}", transport.Body);
                else Assert.Null(transport.Body);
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

        private static void AssertPost(MasterTransport transport)
        {
            AssertCommon(transport);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(MasterRoutesPath, transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertCommon(MasterTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? 0 : 1, query.Count);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? null : transport.ApiKey, query["api_key"]);
        }

        private sealed class MasterTransport : IDisposable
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
            internal string MediaType;
            internal string Charset;
            internal string Accept;
            internal bool CanBeCanceled;
            internal Stream RequestStream;

            internal MasterTransport(string payload, int status = 200, bool streamContent = true,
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
                return new HttpClientHolder(Client, "offline-recurring-master-route.invalid");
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
                private readonly MasterTransport owner;
                internal FakeHandler(MasterTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
