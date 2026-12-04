using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteBreaksTests
    {
        private const string BreaksPath = "/modules/api/v5.0/route-breaks";

        [Theory]
        [InlineData("certain_number_of_locations", 7L)]
        [InlineData("certain_number_of_travel_time", 1800L)]
        [InlineData("certain_number_of_service_time", 3600L)]
        [InlineData("certain_number_of_total_elapsed_time", 3600L)]
        public void SendsAllFourPublishedModes(string type, long threshold)
        {
            var request = CreateRequest();
            request.RouteIds = new[] { "fixture-second-route", "fixture-first-route" };
            request.Breaks[0].Type = type;
            request.Breaks[0].Parameters = new[] { threshold, threshold + 1 };
            using (var transport = new BreaksTransport("{\"status\":true}"))
            {
                Assert.True(transport.Manager.InsertRouteBreaks(request, out var error).status);
                Assert.Null(error);
                var body = AssertPost(transport);
                Assert.Equal(3, body.Count);
                Assert.Equal(new[] { "fixture-second-route", "fixture-first-route" },
                    body["route_id"].ToObject<string[]>());
                Assert.False((bool)body["replace_existing_breaks"]);
                var definition = (JObject)Assert.Single((JArray)body["breaks"]);
                Assert.Equal(3, definition.Count);
                Assert.Equal(type, (string)definition["type"]);
                Assert.Equal(900L, (long)definition["duration"]);
                Assert.Equal(JTokenType.Integer, definition["duration"].Type);
                Assert.Equal(new[] { threshold, threshold + 1 }, definition["params"].ToObject<long[]>());
                Assert.All((JArray)definition["params"], value => Assert.Equal(JTokenType.Integer, value.Type));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PreservesReplacementAndResponseBooleans(bool replace)
        {
            var request = CreateRequest();
            request.ReplaceExistingBreaks = replace;
            using (var transport = new BreaksTransport(replace ? "{\"status\":true}" : "{\"status\":false}"))
            {
                var result = transport.Manager.InsertRouteBreaks(request, out var error);
                Assert.Null(error);
                Assert.Equal(replace, result.status);
                var body = AssertPost(transport);
                Assert.Equal(JTokenType.Boolean, body["replace_existing_breaks"].Type);
                Assert.Equal(replace, (bool)body["replace_existing_breaks"]);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void PreservesIntegerValuesOrderAndCallerOwnership(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var ids = new[] { "second /?#+ café", "first", "second /?#+ café", null };
                var parameters = new[] { long.MaxValue, 0L, -1L, long.MinValue };
                var first = new RouteBreakDefinition
                {
                    Type = "certain_number_of_locations", Duration = 0, Parameters = parameters
                };
                var second = new RouteBreakDefinition
                {
                    Type = "certain_number_of_service_time", Duration = long.MaxValue, Parameters = new long[0]
                };
                var definitions = new[] { first, second };
                var request = new RouteBreaksRequest
                {
                    RouteIds = ids, Breaks = definitions, ReplaceExistingBreaks = false
                };
                using (var transport = new BreaksTransport("{\"status\":true}"))
                {
                    Assert.NotNull(transport.Manager.InsertRouteBreaks(request, out var error));
                    Assert.Null(error);
                    var body = AssertPost(transport);
                    Assert.Equal(ids, body["route_id"].ToObject<string[]>());
                    var actual = (JArray)body["breaks"];
                    Assert.Equal(2, actual.Count);
                    Assert.Equal(first.Type, (string)actual[0]["type"]);
                    Assert.Equal(0L, (long)actual[0]["duration"]);
                    Assert.Equal(parameters, actual[0]["params"].ToObject<long[]>());
                    Assert.All((JArray)actual[0]["params"], value => Assert.Equal(JTokenType.Integer, value.Type));
                    Assert.Equal(second.Type, (string)actual[1]["type"]);
                    Assert.Equal(long.MaxValue, (long)actual[1]["duration"]);
                    Assert.Empty((JArray)actual[1]["params"]);
                    Assert.Same(ids, request.RouteIds);
                    Assert.Same(definitions, request.Breaks);
                    Assert.Same(first, request.Breaks[0]);
                    Assert.Same(second, request.Breaks[1]);
                    Assert.Same(parameters, first.Parameters);
                    Assert.Equal(new[] { "second /?#+ café", "first", "second /?#+ café", null }, ids);
                    Assert.Equal(new[] { long.MaxValue, 0L, -1L, long.MinValue }, parameters);
                    Assert.Equal(0L, first.Duration);
                    Assert.Equal(long.MaxValue, second.Duration);
                    Assert.False(request.ReplaceExistingBreaks.Value);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void SendsEmptyArraysWithoutInventingLengthRules()
        {
            var request = new RouteBreaksRequest
            {
                RouteIds = new string[0], Breaks = new RouteBreakDefinition[0], ReplaceExistingBreaks = false
            };
            using (var transport = new BreaksTransport("{\"status\":false}"))
            {
                Assert.False(transport.Manager.InsertRouteBreaks(request, out var error).status);
                Assert.Null(error);
                var body = AssertPost(transport);
                Assert.Empty((JArray)body["route_id"]);
                Assert.Empty((JArray)body["breaks"]);
                Assert.False((bool)body["replace_existing_breaks"]);
            }
        }

        [Theory]
        [InlineData("request")]
        [InlineData("routes")]
        [InlineData("breaks")]
        [InlineData("replacement")]
        [InlineData("definition")]
        [InlineData("type")]
        [InlineData("duration")]
        [InlineData("parameters")]
        public void RejectsMissingRequiredFieldsBeforeTransport(string missing)
        {
            var request = CreateRequest();
            switch (missing)
            {
                case "request": request = null; break;
                case "routes": request.RouteIds = null; break;
                case "breaks": request.Breaks = null; break;
                case "replacement": request.ReplaceExistingBreaks = null; break;
                case "definition": request.Breaks[0] = null; break;
                case "type": request.Breaks[0].Type = null; break;
                case "duration": request.Breaks[0].Duration = null; break;
                case "parameters": request.Breaks[0].Parameters = null; break;
            }
            using (var transport = new BreaksTransport("{\"status\":true}"))
            {
                Assert.Null(transport.Manager.InsertRouteBreaks(request, out var error));
                Assert.False(error.Status);
                Assert.Contains("must contain", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void EmptyAndNullResponsesKeepExistingParserSemantics(string payload)
        {
            using (var transport = new BreaksTransport(payload))
            {
                Assert.Null(transport.Manager.InsertRouteBreaks(CreateRequest(), out var error));
                Assert.Null(error);
                AssertPost(transport);
            }
        }

        [Fact]
        public void MissingStatusKeepsTheExistingStatusModelDefault()
        {
            using (var transport = new BreaksTransport("{}"))
            {
                Assert.False(transport.Manager.InsertRouteBreaks(CreateRequest(), out var error).status);
                Assert.Null(error);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData(404, true)]
        [InlineData(404, false)]
        [InlineData(406, true)]
        [InlineData(406, false)]
        public void DocumentedHttpErrorsKeepExistingRawErrorConventions(int status, bool streamContent)
        {
            var payload = "{\"status\":false,\"code\":" + status + "}";
            using (var transport = new BreaksTransport(payload, status: status, streamContent: streamContent))
            {
                Assert.Null(transport.Manager.InsertRouteBreaks(CreateRequest(), out var error));
                Assert.False(error.Status);
                Assert.Equal(payload, Assert.Single(error.Messages[streamContent ? "Response" : "ErrorMessageContent"]));
                AssertPost(transport);
            }
        }

        [Fact]
        public void StructuredValidationMessagesRemainAvailable()
        {
            using (var transport = new BreaksTransport(
                "{\"status\":false,\"code\":406,\"messages\":{\"breaks\":[\"Fixture rejected\"]}}", status: 406))
            {
                Assert.Null(transport.Manager.InsertRouteBreaks(CreateRequest(), out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["breaks"]));
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepExistingErrors(string failure)
        {
            using (var transport = new BreaksTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.InsertRouteBreaks(CreateRequest(), out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertPost(transport);
            }
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("false")]
        public void InvalidResponseJsonKeepsExistingErrors(string payload)
        {
            using (var transport = new BreaksTransport(payload))
            {
                Assert.Null(transport.Manager.InsertRouteBreaks(CreateRequest(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertPost(transport);
            }
        }

        [Fact]
        public void ExistingRouteStatusRemainsABodylessGet()
        {
            using (var transport = new BreaksTransport("{\"route_id\":\"fixture-route\",\"status\":\"planned\"}"))
            {
                var result = transport.Manager.GetRouteStatus("fixture-route", out var error);
                Assert.Null(error);
                Assert.Equal("fixture-route", result.RouteId);
                Assert.Equal("planned", result.Status);
                AssertRequest(transport, HttpMethod.Get, "/modules/api/v5.0/route-status/fixture-route");
                Assert.False(transport.HasContent);
            }
        }

        [Fact]
        public void ExistingPlannedStatusKeepsItsPostBodyAndCollection()
        {
            using (var transport = new BreaksTransport(
                "{\"data\":[{\"route_id\":\"fixture-route\",\"status\":\"planned\"}]}"))
            {
                var result = transport.Manager.SetPlannedRouteStatus(new[] { "fixture-route" }, out var error);
                Assert.Null(error);
                Assert.Equal("fixture-route", Assert.Single(result.Data).RouteId);
                AssertRequest(transport, HttpMethod.Post, "/modules/api/v5.0/route-status/planned");
                var body = JObject.Parse(transport.Body);
                Assert.Single(body);
                Assert.Equal("fixture-route", (string)Assert.Single((JArray)body["route_ids"]));
                Assert.Equal("application/json", transport.MediaType);
            }
        }

        private static RouteBreaksRequest CreateRequest()
        {
            return new RouteBreaksRequest
            {
                RouteIds = new[] { "fixture-route" },
                Breaks = new[]
                {
                    new RouteBreakDefinition
                    {
                        Type = "certain_number_of_locations", Duration = 900, Parameters = new[] { 7L }
                    }
                },
                ReplaceExistingBreaks = false
            };
        }

        private static JObject AssertPost(BreaksTransport transport)
        {
            AssertRequest(transport, HttpMethod.Post, BreaksPath);
            Assert.True(transport.HasContent);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            var body = JObject.Parse(transport.Body);
            Assert.Null(body["api_key"]);
            return body;
        }

        private static void AssertRequest(BreaksTransport transport, HttpMethod method, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(method, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class BreaksTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool streamContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal readonly HttpClient Client;
            internal readonly Route4MeManagerV5 Manager;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasContent;
            internal string Body;
            internal string MediaType;
            internal string Charset;
            internal string Accept;

            internal BreaksTransport(string payload, int status = 200, bool streamContent = true,
                string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.streamContent = streamContent;
                this.failure = failure;
                Client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", new FakeHandler(this));
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(Client, "offline-route-breaks.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                HasContent = request.Content != null;
                if (HasContent)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage((HttpStatusCode)status);
                response.Content = streamContent
                    ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                    : new StringContent(payload, Encoding.UTF8, "application/json");
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                Client.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly BreaksTransport owner;
                internal FakeHandler(BreaksTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken)
                {
                    return owner.SendAsync(request);
                }
            }
        }
    }
}
