using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteFallbackReceiptTests
    {
        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void PreservesBareRoutesAndCompleteEnvelopes(bool envelope, bool stringContent)
        {
            const string rows = "[{\"route_id\":\"00000000000000000000000000000001\"," +
                "\"member_id\":9007199254740993,\"approved_for_execution\":false," +
                "\"route_date\":\"2100-01-02T03:04:05+02:00\",\"optional\":null," +
                "\"custom\":{\"decimal\":0.1234567890123456789012345678,\"values\":[false,0,null,{},[]]}}]";
            var json = envelope ? "{\"data\":" + rows + ",\"future\":{\"count\":9223372036854775807}}" : rows;
            using (var transport = new RecordingTransport(json, stringContent: stringContent))
            {
                var result = transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(
                    new RouteFilterParameters(), out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(json), result));
                var row = envelope ? result["data"][0] : result[0];
                Assert.Equal(9007199254740993L, (long)row["member_id"]);
                Assert.Equal(JTokenType.String, row["route_date"].Type);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)row["custom"]["decimal"]);
                Assert.Equal(JTokenType.Null, row["optional"].Type);
                Assert.False((bool)row["approved_for_execution"]);
                AssertRequest(transport);
                Assert.Throws<ObjectDisposedException>(() => transport.RequestContent.ReadAsStringAsync()
                    .GetAwaiter().GetResult());
                Assert.Throws<ObjectDisposedException>(() => transport.ResponseContent.ReadAsStringAsync()
                    .GetAwaiter().GetResult());
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void UsesTheExistingFilterBodyWithoutChangingTheCaller(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var filters = new RouteFilterParametersFilters { ScheduleDate = new[] { "2100-01-01" } };
                var order = new List<string[]> { new[] { "route_id", "asc" } };
                var request = new RouteFilterParameters
                {
                    Query = "Fixture café 日本語 &+", Filters = filters, Directions = false, Notes = true,
                    Page = 2, PerPage = 25, OrderBy = order, Timezone = "UTC"
                };
                request.ParametersCollection.Add("fixture_parameter", "value /?&=+#");
                var before = R4MeUtils.SerializeObjectToJson(request);
                using (var raw = new RecordingTransport("[]"))
                using (var typed = new RecordingTransport("[]"))
                {
                    Assert.Empty((JArray)raw.Manager.GetRouteDataTableWithoutElasticSearchRaw(request, out var error));
                    Assert.Null(error);
                    Assert.Empty(typed.Manager.GetRouteDataTableWithoutElasticSearch(request, out var typedError));
                    Assert.Null(typedError);
                    Assert.Equal(typed.Body, raw.Body);
                    Assert.Equal(before, raw.Body);
                    Assert.Equal(before, R4MeUtils.SerializeObjectToJson(request));
                    Assert.Same(filters, request.Filters);
                    Assert.Same(order, request.OrderBy);
                    Assert.Equal("value /?&=+#", HttpUtility.ParseQueryString(raw.Uri.Query)["fixture_parameter"]);
                    Assert.Equal("value /?&=+#", request.ParametersCollection["fixture_parameter"]);
                    var body = (JObject)Parse(raw.Body);
                    Assert.Equal(request.Query, (string)body["query"]);
                    Assert.False((bool)body["directions"]);
                    Assert.True((bool)body["notes"]);
                    Assert.Equal(2, (int)body["page"]);
                    Assert.Equal(25, (int)body["per_page"]);
                    Assert.Equal("UTC", (string)body["timezone"]);
                    Assert.NotNull(body["filters"]);
                    Assert.Equal("route_id", (string)body["order_by"][0][0]);
                    Assert.Null(body["fixture_parameter"]);
                    Assert.Null(body["api_key"]);
                    AssertRequest(raw);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void KeepsExistingDefaultAndExplicitEmptyFieldSerialization(bool explicitValues)
        {
            var request = explicitValues
                ? new RouteFilterParameters
                {
                    Query = "", Directions = false, Notes = false, Page = 0, PerPage = 0,
                    OrderBy = new List<string[]>(), Timezone = ""
                }
                : new RouteFilterParameters();
            using (var transport = new RecordingTransport("[]"))
            using (var typed = new RecordingTransport("[]"))
            {
                transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(request, out var error);
                Assert.Null(error);
                typed.Manager.GetRouteDataTableWithoutElasticSearch(request, out var typedError);
                Assert.Null(typedError);
                Assert.Equal(typed.Body, transport.Body);
                var body = (JObject)Parse(transport.Body);
                if (explicitValues)
                {
                    Assert.Equal("", (string)body["query"]);
                    Assert.False((bool)body["directions"]);
                    Assert.False((bool)body["notes"]);
                    Assert.Equal(0, (int)body["page"]);
                    Assert.Equal(0, (int)body["per_page"]);
                    Assert.Empty((JArray)body["order_by"]);
                    Assert.Equal("", (string)body["timezone"]);
                }
            }
        }

        [Fact]
        public void RequiresAFilterObjectBeforeAcquiringAClient()
        {
            using (var transport = new RecordingTransport("[]"))
            {
                Assert.Null(transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void SerializationFailuresHaveFixedErrorsBeforeSending()
        {
            using (var transport = new RecordingTransport("[]"))
            {
                var request = new RouteFilterParameters { Filters = new ThrowingFilters() };
                Assert.Null(transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(request, out var error));
                Assert.Equal("Fallback route datatable request failed.", Assert.Single(error.Messages["Error"]));
                Assert.False(error.Status);
                Assert.Single(error.Messages);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheConfiguredKeyOnceAndOmitsAbsentKeys(string key)
        {
            using (var transport = new RecordingTransport("[]", key: key))
            {
                transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(new RouteFilterParameters(), out var error);
                Assert.Null(error);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(string.IsNullOrEmpty(key) ? null : key, query["api_key"]);
                Assert.Equal(string.IsNullOrEmpty(key) ? 0 : 1, query.Count);
                Assert.Equal(string.Empty, transport.Uri.Fragment);
            }
        }

        [Fact]
        public void KeepsAuthenticationLocalWithoutMutatingAdditionalQueryValues()
        {
            var request = new RouteFilterParameters();
            request.ParametersCollection.Add("api_key", "caller-fixture");
            request.ParametersCollection.Add("fixture", "one");
            request.ParametersCollection.Add("fixture", "two");
            using (var transport = new RecordingTransport("[]"))
            {
                transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(request, out var error);
                Assert.Null(error);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Single(query.GetValues("api_key"));
                Assert.Equal("one,two", query["fixture"]);
                Assert.Equal("caller-fixture", request.ParametersCollection["api_key"]);
                Assert.Equal(new[] { "one", "two" }, request.ParametersCollection.GetValues("fixture"));
            }
        }

        [Fact]
        public void AcceptsAnAbsentAdditionalQueryCollection()
        {
            var request = new RouteFilterParameters { ParametersCollection = null };
            using (var transport = new RecordingTransport("[]"))
            {
                transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(request, out var error);
                Assert.Null(error);
                Assert.Null(((JObject)Parse(transport.Body))["api_key"]);
                Assert.Null(request.ParametersCollection);
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \r\n\t")]
        [InlineData("null")]
        public void LeavesEmptyAndNullReceiptsAbsent(string json)
        {
            using (var transport = new RecordingTransport(json))
            {
                Assert.Null(transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(
                    new RouteFilterParameters(), out var error));
                Assert.Null(error);
            }
        }

        [Fact]
        public void LeavesAMissingResponseBodyAbsent()
        {
            using (var transport = new RecordingTransport("", 204) { NoResponseContent = true })
            {
                Assert.Null(transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(
                    new RouteFilterParameters(), out var error));
                Assert.Null(error);
                Assert.Equal(1, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{}")]
        [InlineData("false")]
        [InlineData("0")]
        public void DoesNotInferRoutesOrSuccessFromOtherJsonValues(string json)
        {
            using (var transport = new RecordingTransport(json))
            {
                var result = transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(
                    new RouteFilterParameters(), out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(json), result));
            }
        }

        [Theory]
        [InlineData("{\"invalid\":]}")]
        [InlineData("[}")]
        [InlineData("not-json")]
        public void MalformedJsonHasFixedErrors(string json)
        {
            using (var transport = new RecordingTransport(json))
            {
                Assert.Null(transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(
                    new RouteFilterParameters(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal("Fallback route datatable response was not valid JSON.",
                    Assert.Single(error.Messages["Error"]));
                Assert.Single(error.Messages);
            }
        }

        [Theory]
        [InlineData(301, false)]
        [InlineData(302, true)]
        [InlineData(400, false)]
        [InlineData(403, true)]
        [InlineData(500, true)]
        public void HttpFailuresHaveFixedErrorsAndDoNotReplay(int status, bool stringContent)
        {
            const string json = "{\"status\":false,\"code\":422,\"messages\":{\"filters\":[\"Fixture rejection\"]}}";
            using (var transport = new RecordingTransport(json, status, stringContent))
            {
                Assert.Null(transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(
                    new RouteFilterParameters(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Equal("Fallback route datatable request failed (HTTP " + status + ").",
                    Assert.Single(error.Messages["Error"]));
                Assert.Single(error.Messages);
                Assert.Equal(1, transport.RequestCount);
                Assert.Throws<ObjectDisposedException>(() => transport.RequestContent.ReadAsStringAsync()
                    .GetAwaiter().GetResult());
                Assert.Throws<ObjectDisposedException>(() => transport.ResponseContent.ReadAsStringAsync()
                    .GetAwaiter().GetResult());
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TransportFailuresDoNotReplayTheRequest(bool canceled)
        {
            using (var transport = new RecordingTransport("[]"))
            {
                transport.Failure = canceled ? (Exception)new TaskCanceledException("Fixture cancellation")
                    : new HttpRequestException("Fixture transport failure");
                Assert.Null(transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(
                    new RouteFilterParameters(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(canceled ? "Fallback route datatable request was canceled or timed out." :
                    "Fallback route datatable request failed.", Assert.Single(error.Messages["Error"]));
                Assert.Single(error.Messages);
                Assert.Equal(1, transport.RequestCount);
                Assert.Throws<ObjectDisposedException>(() => transport.RequestContent.ReadAsStringAsync()
                    .GetAwaiter().GetResult());
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallingContext()
        {
            Exception failure = null;
            var context = new NonPumpingContext();
            var thread = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(context);
                try
                {
                    using (var transport = new RecordingTransport("{\"data\":[]}"))
                    {
                        var result = transport.Manager.GetRouteDataTableWithoutElasticSearchRaw(
                            new RouteFilterParameters(), out var error);
                        Assert.Null(error);
                        Assert.Empty((JArray)result["data"]);
                        AssertRequest(transport);
                    }
                }
                catch (Exception exception) { failure = exception; }
            }) { IsBackground = true };
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "The request did not complete.");
            Assert.Null(failure);
            Assert.Equal(0, context.PostCount);
        }

        private static JToken Parse(string json) => JsonConvert.DeserializeObject<JToken>(json,
            new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            });

        private static void AssertRequest(RecordingTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(0, transport.AcquireCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/routes/fallback/datatable", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("application/json", transport.Accept);
            Assert.True(transport.Cancellable);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public int PostCount;
            public override void Post(SendOrPostCallback callback, object state) => Interlocked.Increment(ref PostCount);
        }

        [DataContract]
        public sealed class ThrowingFilters : RouteFilterParametersFilters
        {
            [DataMember]
            public string Failure
            {
                get { throw new InvalidOperationException("Untrusted fixture serialization detail"); }
                set { }
            }
        }

        private sealed class RecordingTransport : IDisposable
        {
            private readonly string json;
            private readonly int status;
            private readonly bool stringContent;
            private HttpResponseMessage response;
            public RecordingTransport(string json, int status = 200, bool stringContent = false,
                string key = "fixture-key")
            {
                this.json = json;
                this.status = status;
                this.stringContent = stringContent;
                Client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", new Handler(this));
                Manager = new Route4MeManagerV5(key, Acquire, null, Client);
            }
            public Route4MeManagerV5 Manager { get; }
            public HttpClient Client { get; }
            public int AcquireCount { get; private set; }
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public Uri Uri { get; private set; }
            public HttpMethod Method { get; private set; }
            public string Body { get; private set; }
            public string ContentType { get; private set; }
            public string Accept { get; private set; }
            public bool Cancellable { get; private set; }
            public HttpContent RequestContent { get; private set; }
            public HttpContent ResponseContent { get; private set; }
            public bool NoResponseContent { get; set; }
            public Exception Failure { get; set; }
            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                return new HttpClientHolder(Client, "offline-fallback.invalid");
            }
            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Authority = Uri.GetLeftPart(UriPartial.Authority);
                Method = request.Method;
                RequestContent = request.Content;
                ContentType = request.Content.Headers.ContentType.ToString();
                Accept = request.Headers.Accept.ToString();
                Cancellable = token.CanBeCanceled;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                await Task.Yield();
                if (Failure != null) throw Failure;
                ResponseContent = NoResponseContent ? null : stringContent
                    ? (HttpContent)new StringContent(json)
                    : new StreamContent(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
                response = new HttpResponseMessage((HttpStatusCode)status) { Content = ResponseContent };
                if (status >= 300 && status < 400)
                    response.Headers.Location = new Uri("https://offline.invalid/not-requested");
                return response;
            }
            public void Dispose()
            {
                response?.Dispose();
                Client.Dispose();
            }
            private sealed class Handler : HttpMessageHandler
            {
                private readonly RecordingTransport owner;
                public Handler(RecordingTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
