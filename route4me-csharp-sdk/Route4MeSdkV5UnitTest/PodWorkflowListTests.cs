using System;
using System.Collections.Specialized;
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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class PodWorkflowListTests
    {
        private const string WorkflowPath = "/modules/api/v5.0/workflows";
        private const string Payload = "{\"data\":[{\"workflow_guid\":\"fixture-guid\",\"workflow_id\":\"delivery\"," +
            "\"root_member_id\":9007199254740993,\"is_enabled\":false,\"is_default\":true,\"title\":\"Café 日本語\"," +
            "\"done_actions\":[{\"type\":\"signeeName\",\"required\":true},{\"type\":\"singleChoice\",\"options\":[null,0,false]}]," +
            "\"failed_actions\":[],\"future\":{\"at\":\"2100-01-01T12:34:56+02:00\"," +
            "\"ratio\":0.1234567890123456789012345678}},null]," +
            "\"next_page_cursor\":\"next /?&=+# café\",\"total_items_count\":9007199254740993," +
            "\"extra\":{\"values\":[null,0,false,{},[]]}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void PreservesTheCompletePageAndDocumentedQueryFields(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var options = new PodWorkflowListOptions
                {
                    PerPage = 10,
                    Cursor = "cursor /?&=+# café 日本語",
                    SearchQuery = "Example delivery /?&=+# café 日本語",
                    OrderBy = new[] { new[] { "title", "asc" }, new[] { "last_updated_timestamp", "desc" } }
                };
                using (var transport = new ListTransport(Payload))
                {
                    var result = transport.Manager.GetPodWorkflows(options, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(Payload), result));
                    var rows = Assert.IsType<JArray>(result["data"]);
                    Assert.Equal(2, rows.Count);
                    Assert.Equal(JTokenType.Null, rows[1].Type);
                    Assert.Equal(9007199254740993L, (long)rows[0]["root_member_id"]);
                    Assert.False((bool)rows[0]["is_enabled"]);
                    Assert.True((bool)rows[0]["is_default"]);
                    Assert.Equal(2, ((JArray)rows[0]["done_actions"]).Count);
                    Assert.Empty((JArray)rows[0]["failed_actions"]);
                    Assert.Equal(JTokenType.String, rows[0]["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)rows[0]["future"]["ratio"]);
                    Assert.Equal(9007199254740993L, (long)result["total_items_count"]);
                    Assert.Equal("next /?&=+# café", (string)result["next_page_cursor"]);
                    var query = AssertListRequest(transport, 8);
                    Assert.Equal("10", query["per_page"]);
                    Assert.Equal(options.Cursor, query["cursor"]);
                    Assert.Equal(options.SearchQuery, query["search_query"]);
                    Assert.Equal("title", query["order_by[0][0]"]);
                    Assert.Equal("asc", query["order_by[0][1]"]);
                    Assert.Equal("last_updated_timestamp", query["order_by[1][0]"]);
                    Assert.Equal("desc", query["order_by[1][1]"]);
                    Assert.Null(query["order_by"]);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("empty")]
        [InlineData("empty-sort")]
        public void UnsetOptionsLeaveDefaultsToTheServer(string kind)
        {
            var options = kind == "null" ? null : new PodWorkflowListOptions();
            if (kind == "empty-sort") options.OrderBy = new string[0][];
            using (var transport = new ListTransport("{\"data\":[],\"next_page_cursor\":null,\"total_items_count\":0}"))
            {
                var result = transport.Manager.GetPodWorkflows(options, out var error);
                Assert.Null(error);
                Assert.Empty((JArray)result["data"]);
                Assert.Equal(0L, (long)result["total_items_count"]);
                Assert.Equal(JTokenType.Null, result["next_page_cursor"].Type);
                var query = AssertListRequest(transport, 1);
                Assert.Null(query["per_page"]);
                Assert.Null(query["cursor"]);
                Assert.Null(query["search_query"]);
                Assert.Null(query["order_by"]);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(int.MinValue)]
        [InlineData(int.MaxValue)]
        public void SuppliedPageSizesRemainIntegersForServerValidation(int perPage)
        {
            using (var transport = new ListTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetPodWorkflows(
                    new PodWorkflowListOptions { PerPage = perPage }, out var error));
                Assert.Null(error);
                Assert.Equal(perPage.ToString(CultureInfo.InvariantCulture),
                    AssertListRequest(transport, 2)["per_page"]);
            }
        }

        [Fact]
        public void ExplicitEmptyCursorAndSearchAreRetained()
        {
            using (var transport = new ListTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetPodWorkflows(
                    new PodWorkflowListOptions { Cursor = "", SearchQuery = "" }, out var error));
                Assert.Null(error);
                var query = AssertListRequest(transport, 3);
                Assert.Contains("cursor", query.AllKeys);
                Assert.Contains("search_query", query.AllKeys);
                Assert.Equal("", query["cursor"]);
                Assert.Equal("", query["search_query"]);
                Assert.Null(query["per_page"]);
            }
        }

        [Theory]
        [InlineData("per_page")]
        [InlineData("cursor")]
        [InlineData("search_query")]
        [InlineData("order_by")]
        public void OptionalFieldsAreIndependent(string field)
        {
            var options = new PodWorkflowListOptions();
            if (field == "per_page") options.PerPage = 25;
            if (field == "cursor") options.Cursor = "%2F%3F%23";
            if (field == "search_query") options.SearchQuery = "one phrase";
            if (field == "order_by") options.OrderBy = new[] { new[] { "title", "asc" } };
            using (var transport = new ListTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetPodWorkflows(options, out var error));
                Assert.Null(error);
                var query = AssertListRequest(transport, field == "order_by" ? 3 : 2);
                Assert.Equal(field == "per_page" ? "25" : null, query["per_page"]);
                Assert.Equal(options.Cursor, query["cursor"]);
                Assert.Equal(options.SearchQuery, query["search_query"]);
                Assert.Equal(field == "order_by" ? "title" : null, query["order_by[0][0]"]);
                Assert.Equal(field == "order_by" ? "asc" : null, query["order_by[0][1]"]);
            }
        }

        [Fact]
        public void SortPairsKeepTheirEncodingOrderAndCallerOwnership()
        {
            var first = new[] { "field /?&=+# café", "direction /?&=+# 日本語" };
            var second = new[] { "title", "" };
            var third = new[] { "", "desc" };
            var pairs = new[] { first, second, third };
            var options = new PodWorkflowListOptions { OrderBy = pairs };
            using (var transport = new ListTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetPodWorkflows(options, out var error));
                Assert.Null(error);
                var query = AssertListRequest(transport, 7);
                Assert.Equal("field /?&=+# café", query["order_by[0][0]"]);
                Assert.Equal("direction /?&=+# 日本語", query["order_by[0][1]"]);
                Assert.Equal("title", query["order_by[1][0]"]);
                Assert.Equal("", query["order_by[1][1]"]);
                Assert.Equal("", query["order_by[2][0]"]);
                Assert.Equal("desc", query["order_by[2][1]"]);
                Assert.Same(pairs, options.OrderBy);
                Assert.Same(first, pairs[0]);
                Assert.Same(second, pairs[1]);
                Assert.Same(third, pairs[2]);
                Assert.Equal(new[] { "field /?&=+# café", "direction /?&=+# 日本語" }, first);
                Assert.Equal(new[] { "title", "" }, second);
                Assert.Equal(new[] { "", "desc" }, third);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("empty")]
        [InlineData("one")]
        [InlineData("three")]
        [InlineData("null-field")]
        [InlineData("null-direction")]
        public void RejectsMalformedSortPairsBeforeTransport(string kind)
        {
            var pair = kind == "null" ? null :
                kind == "empty" ? new string[0] :
                kind == "one" ? new[] { "title" } :
                kind == "three" ? new[] { "title", "asc", "extra" } :
                kind == "null-field" ? new[] { null, "asc" } : new[] { "title", null };
            using (var transport = new ListTransport("{}"))
            {
                Assert.Null(transport.Manager.GetPodWorkflows(
                    new PodWorkflowListOptions { OrderBy = new[] { pair } }, out var error));
                Assert.False(error.Status);
                Assert.Contains("field and direction", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.Handler.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":[],\"next_page_cursor\":\"\",\"total_items_count\":0}")]
        [InlineData("{\"data\":null,\"next_page_cursor\":null,\"total_items_count\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptyAndNullResponsesRetainTheirWireMeaning(string payload)
        {
            using (var transport = new ListTransport(payload))
            {
                var result = transport.Manager.GetPodWorkflows(null, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertListRequest(transport, 1);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void UsesExistingGetAndParsingErrors(string failure)
        {
            var payload = failure == "malformed" ? "{\"data\":]" :
                failure == "array" ? "[]" : failure == "scalar" ? "true" : "{\"status\":false}";
            using (var transport = new ListTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetPodWorkflows(null, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrWhiteSpace(message));
                if (failure == "404" || failure == "406" || failure == "500") Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertCommonRequest(transport);
                Assert.Equal(WorkflowPath, transport.Handler.RequestUri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
                Assert.Single(query.AllKeys);
                Assert.Equal("fixture-key", query["api_key"]);
                if (failure == "malformed" || failure == "array" || failure == "scalar")
                    Assert.True(transport.Handler.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingWorkflowLookupKeepsItsGuidPathAndEnvelope()
        {
            const string guid = "opaque /?#+ café";
            const string payload = "{\"data\":{\"workflow_guid\":\"fixture-guid\",\"done_actions\":[]}}";
            using (var transport = new ListTransport(payload))
            {
                var result = transport.Manager.GetPodWorkflow(guid, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertCommonRequest(transport);
                Assert.Equal(WorkflowPath + "/" + Uri.EscapeDataString(guid), transport.Handler.RequestUri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
                Assert.Single(query.AllKeys);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.True(transport.Handler.ResponseStream.IsDisposed);
            }
        }

        private static NameValueCollection AssertListRequest(ListTransport transport, int queryCount)
        {
            AssertCommonRequest(transport);
            Assert.Equal(WorkflowPath, transport.Handler.RequestUri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
            Assert.Equal(queryCount, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.True(transport.Handler.ResponseStream.IsDisposed);
            return query;
        }

        private static void AssertCommonRequest(ListTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.Handler.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Handler.Method);
            Assert.False(transport.Handler.HasBody);
            Assert.Equal("application/json", transport.Handler.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Timeout);
            Assert.Equal(string.Empty, transport.Handler.RequestUri.Fragment);
        }

        private static JToken Parse(string payload)
        {
            using (var text = new StringReader(payload))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class ListTransport : IDisposable
        {
            private readonly HttpClient client;
            internal RecordingHandler Handler { get; }
            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount { get; private set; }
            internal string Authority { get; private set; }
            internal TimeSpan Timeout => client.Timeout;

            internal ListTransport(string payload, string failure = null)
            {
                Handler = new RecordingHandler(payload, failure);
                client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", Handler);
                Manager = new Route4MeManagerV5("fixture-key", authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-pod-workflow-list.invalid");
                });
            }

            public void Dispose()
            {
                Handler.Response?.Dispose();
                client.Dispose();
            }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            internal int RequestCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal bool HasBody { get; private set; }
            internal string Accept { get; private set; }
            internal HttpResponseMessage Response { get; private set; }
            internal TrackingStream ResponseStream { get; private set; }

            internal RecordingHandler(string payload, string failure)
            {
                this.payload = payload;
                this.failure = failure;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable :
                    failure == "500" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                Response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return Task.FromResult(Response);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed { get; private set; }
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
