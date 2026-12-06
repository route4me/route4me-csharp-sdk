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
    public class RouteScheduleCreateTests
    {
        private const string AssignmentPath = "/modules/api/v5.0/recurring-routes/route-schedules";
        private const string ResponseJson = @"{
            'data':[
                {'route_id':'fixture-route','schedule_uid':'fixture-schedule','member_id':9007199254740993,
                    'vehicle_id':null,'enabled':false,'at':'2100-01-01T10:15:30+02:00'},
                {'route_id':'another-fixture','schedule_uid':'another-schedule','member_id':0,'vehicle_id':''}
            ],
            'future':{'amount':0.1234567890123456789012345678,'values':[false,0,null,{},[]]}
        }";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void PreservesThePublishedAssignmentAndCompleteEnvelope(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var request = Request();
                request["route_id"] = "fixture /?&=+# café 日本語";
                request["schedule_uid"] = "fixture \"schedule\" \\ %2F";
                request["member_id"] = 9007199254740993L;
                request["vehicle_id"] = "fixture-vehicle";
                request["future"] = Parse("{'at':'2100-01-01T00:00:00Z','amount':0.1234567890123456789012345678}");
                var owner = new JObject { ["request"] = request };
                var parent = request.Parent;
                var nested = request["future"];
                var before = request.ToString(Formatting.None);
                using (var transport = new ScheduleTransport(ResponseJson))
                {
                    var result = transport.Manager.CreateRouteSchedule(request, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(ResponseJson), result));
                    Assert.Equal(2, ((JArray)result["data"]).Count);
                    Assert.Equal(9007199254740993L, (long)result["data"][0]["member_id"]);
                    Assert.Equal(JTokenType.String, result["data"][0]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                    Assert.Equal(before, transport.Body);
                    Assert.Equal(before, request.ToString(Formatting.None));
                    Assert.Same(parent, request.Parent);
                    Assert.Same(nested, request["future"]);
                    Assert.Same(request, owner["request"]);
                    AssertPost(transport);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new ScheduleTransport("{}", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.CreateRouteSchedule(Request(), out var error));
                Assert.Null(error);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{'member_id':null,'vehicle_id':null}")]
        [InlineData("{'member_id':0,'vehicle_id':''}")]
        [InlineData("{'future':{'enabled':false,'count':0,'value':null,'items':[]}}")]
        public void RetainsOmittedAndExplicitOptionalValues(string optionalJson)
        {
            var request = Request();
            foreach (var property in Parse(optionalJson).Properties())
                request.Add(property.Name, property.Value.DeepClone());
            var before = request.ToString(Formatting.None);
            using (var transport = new ScheduleTransport("{}"))
            {
                Assert.Empty(transport.Manager.CreateRouteSchedule(request, out var error));
                Assert.Null(error);
                Assert.Equal(before, transport.Body);
                Assert.Equal(before, request.ToString(Formatting.None));
                AssertPost(transport);
            }
        }

        [Fact]
        public void RejectsANullRequestBeforeTransport()
        {
            using (var transport = new ScheduleTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateRouteSchedule(null, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("route_id", "missing")]
        [InlineData("route_id", "null")]
        [InlineData("route_id", "number")]
        [InlineData("route_id", "object")]
        [InlineData("schedule_uid", "missing")]
        [InlineData("schedule_uid", "null")]
        [InlineData("schedule_uid", "number")]
        [InlineData("schedule_uid", "object")]
        public void RequiresBothPublishedStringIds(string field, string invalid)
        {
            var request = Request();
            if (invalid == "missing") request.Remove(field);
            else if (invalid == "null") request[field] = JValue.CreateNull();
            else if (invalid == "number") request[field] = 1;
            else request[field] = new JObject();
            var before = request.ToString(Formatting.None);
            using (var transport = new ScheduleTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateRouteSchedule(request, out var error));
                Assert.False(error.Status);
                Assert.Contains(field, Assert.Single(error.Messages["Error"]));
                Assert.Equal(before, request.ToString(Formatting.None));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("route_id")]
        [InlineData("schedule_uid")]
        public void LeavesIdValueValidationToTheApi(string field)
        {
            var request = Request();
            request[field] = "";
            using (var transport = new ScheduleTransport("{}"))
            {
                Assert.Empty(transport.Manager.CreateRouteSchedule(request, out var error));
                Assert.Null(error);
                Assert.Equal("", (string)Parse(transport.Body)[field]);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{'data':[]}")]
        [InlineData("{'data':null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesEmptyAndNullResponseSemantics(string json)
        {
            using (var transport = new ScheduleTransport(json))
            {
                var result = transport.Manager.CreateRouteSchedule(Request(), out var error);
                Assert.Null(error);
                if (string.IsNullOrWhiteSpace(json) || json == "null") Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData(403, false)]
        [InlineData(406, true)]
        [InlineData(500, false)]
        public void PreservesStructuredAndRawMutationErrors(int status, bool streamContent)
        {
            const string json = "{\"status\":false,\"code\":406,\"messages\":{\"fixture\":[\"Invalid assignment\"]}}";
            using (var transport = new ScheduleTransport(json, status, streamContent))
            {
                Assert.Null(transport.Manager.CreateRouteSchedule(Request(), out var error));
                Assert.False(error.Status);
                if (streamContent)
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Invalid assignment", Assert.Single(error.Messages["fixture"]));
                }
                else Assert.Equal(json, Assert.Single(error.Messages["ErrorMessageContent"]));
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void PreservesTransportErrors(string failure)
        {
            using (var transport = new ScheduleTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.CreateRouteSchedule(Request(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                if (failure == "transport")
                    Assert.Contains("Fixture transport failed", Assert.Single(error.Messages["Error"]));
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("{\"invalid\":]}")]
        [InlineData("[]")]
        [InlineData("42")]
        public void MapsInvalidJsonToTheExistingErrorShape(string json)
        {
            using (var transport = new ScheduleTransport(json))
            {
                Assert.Null(transport.Manager.CreateRouteSchedule(Request(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("get")]
        [InlineData("update")]
        [InlineData("master")]
        public void ExistingScheduleOperationsKeepTheirWireContracts(string operation)
        {
            using (var transport = new ScheduleTransport("{\"data\":[]}"))
            {
                JObject result;
                Route4MeSDK.DataTypes.V5.ResultResponse error;
                if (operation == "get")
                    result = transport.Manager.GetRouteSchedule("fixture-route", out error);
                else if (operation == "update")
                    result = transport.Manager.UpdateRouteSchedule("fixture-route",
                        new JObject { ["vehicle_id"] = JValue.CreateNull() }, out error);
                else
                    result = transport.Manager.CreateRecurringMasterRoute(
                        new JObject { ["route_id"] = "fixture-route", ["schedule"] = "{}" }, out error);
                Assert.Null(error);
                Assert.Empty((JArray)result["data"]);
                AssertCommon(transport);
                Assert.Equal(operation == "get" ? HttpMethod.Get : operation == "update" ? HttpMethod.Put : HttpMethod.Post,
                    transport.Method);
                Assert.Equal(operation == "master"
                    ? "/modules/api/v5.0/recurring-routes/master-routes"
                    : AssignmentPath + "/fixture-route", transport.Uri.AbsolutePath);
                if (operation == "get") Assert.Null(transport.Body);
                else
                {
                    Assert.Equal("application/json", transport.MediaType);
                    Assert.False(transport.RequestStream.CanRead);
                    Assert.Equal(operation == "update" ? "{\"vehicle_id\":null}" :
                        "{\"route_id\":\"fixture-route\",\"schedule\":\"{}\"}", transport.Body);
                }
            }
        }

        private static JObject Request() => new JObject
        {
            ["route_id"] = "fixture-route",
            ["schedule_uid"] = "fixture-schedule"
        };

        private static JObject Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JObject.Load(reader);
        }

        private static void AssertPost(ScheduleTransport transport)
        {
            AssertCommon(transport);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(AssignmentPath, transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.False(transport.RequestStream.CanRead);
        }

        private static void AssertCommon(ScheduleTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.True(transport.CanBeCanceled);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? 0 : 1, query.Count);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? null : transport.ApiKey, query["api_key"]);
            if (!string.IsNullOrEmpty(transport.ApiKey))
                Assert.Equal(new[] { transport.ApiKey }, query.GetValues("api_key"));
        }

        private sealed class ScheduleTransport : IDisposable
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

            internal ScheduleTransport(string payload, int status = 200, bool streamContent = true,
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
                return new HttpClientHolder(Client, "offline-route-schedule-create.invalid");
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
                private readonly ScheduleTransport owner;
                internal FakeHandler(ScheduleTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
