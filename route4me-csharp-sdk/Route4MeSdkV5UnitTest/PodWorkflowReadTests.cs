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
    public class PodWorkflowReadTests
    {
        private const string WorkflowGuid = "22222222-2222-2222-2222-222222222222";
        private const string WorkflowPath = "/modules/api/v5.0/workflows/";
        private const string Payload = "{\"data\":{\"workflow_guid\":\"" + WorkflowGuid +
            "\",\"workflow_id\":\"delivery-process\",\"root_member_id\":9007199254740993," +
            "\"is_enabled\":false,\"is_default\":true,\"title\":\"Café deliveries 日本語\"," +
            "\"done_actions\":[{\"title\":\"Recipient\",\"type\":\"signeeName\",\"required\":true}," +
            "{\"type\":\"singleChoice\",\"options\":[{\"label\":\"Yes\",\"value\":0},null]}]," +
            "\"failed_actions\":[],\"last_updated_timestamp\":4102444800," +
            "\"future\":{\"date\":\"2100-01-01T12:34:56+02:00\"," +
            "\"amount\":0.1234567890123456789012345678,\"values\":[false,0,null,{},[]]}}," +
            "\"extra\":{\"enabled\":false,\"nullable\":null}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void RetainsTheCompleteDataEnvelopeAndActionValues(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new WorkflowTransport(Payload))
                {
                    var result = transport.Manager.GetPodWorkflow(WorkflowGuid, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(Payload), result));
                    var data = Assert.IsType<JObject>(result["data"]);
                    Assert.Equal(WorkflowGuid, (string)data["workflow_guid"]);
                    Assert.Equal("delivery-process", (string)data["workflow_id"]);
                    Assert.Equal(9007199254740993L, (long)data["root_member_id"]);
                    Assert.False((bool)data["is_enabled"]);
                    Assert.True((bool)data["is_default"]);
                    Assert.Equal(4102444800L, (long)data["last_updated_timestamp"]);
                    Assert.Equal(2, Assert.IsType<JArray>(data["done_actions"]).Count);
                    Assert.Empty(Assert.IsType<JArray>(data["failed_actions"]));
                    Assert.Equal(JTokenType.String, data["future"]["date"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)data["future"]["amount"]);
                    Assert.Equal(JTokenType.Null, result["extra"]["nullable"].Type);
                    Assert.Null(result["workflow_guid"]);
                    AssertRequest(transport, WorkflowGuid);
                    Assert.True(transport.Handler.ResponseStream.IsDisposed);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("opaque-workflow-guid")]
        [InlineData("workflow /?#+ café 日本語")]
        [InlineData("%2F%3F%23")]
        [InlineData("A\\B:C;D")]
        public void EncodesTheOpaqueGuidAsOnePathSegment(string workflowGuid)
        {
            using (var transport = new WorkflowTransport("{\"data\":{}}"))
            {
                Assert.NotNull(transport.Manager.GetPodWorkflow(workflowGuid, out var error));
                Assert.Null(error);
                AssertRequest(transport, workflowGuid);
                Assert.Equal(WorkflowPath + Uri.EscapeDataString(workflowGuid),
                    transport.Handler.RequestUri.AbsolutePath);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotIdsBeforeTransport(string workflowGuid)
        {
            using (var transport = new WorkflowTransport(Payload))
            {
                Assert.Null(transport.Manager.GetPodWorkflow(workflowGuid, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("workflow GUID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.Handler.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":{}}")]
        [InlineData("{\"data\":null}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesMissingEmptyAndNullResponseMeanings(string payload)
        {
            using (var transport = new WorkflowTransport(payload))
            {
                var result = transport.Manager.GetPodWorkflow(WorkflowGuid, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertRequest(transport, WorkflowGuid);
                Assert.True(transport.Handler.ResponseStream.IsDisposed);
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
        public void UsesExistingGetAndJsonErrorConventions(string failure)
        {
            var payload = failure == "malformed" ? "{\"data\":]" :
                failure == "array" ? "[]" : failure == "scalar" ? "true" :
                "{\"status\":false,\"messages\":{\"fixture\":[\"Rejected\"]}}";
            using (var transport = new WorkflowTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetPodWorkflow(WorkflowGuid, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrWhiteSpace(message));
                if (failure == "404" || failure == "406" || failure == "500")
                    Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, WorkflowGuid);
                if (failure == "malformed" || failure == "array" || failure == "scalar")
                    Assert.True(transport.Handler.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingScheduleLookupKeepsItsPathAndEnvelope()
        {
            const string payload = "{\"data\":[{\"schedule_uid\":\"fixture-schedule\",\"name\":\"Schedule\"}]}";
            using (var transport = new WorkflowTransport(payload))
            {
                var result = transport.Manager.GetSchedule("fixture-schedule", out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.Equal("/modules/api/v5.0/recurring-routes/schedules/fixture-schedule",
                    transport.Handler.RequestUri.AbsolutePath);
                AssertCommonRequest(transport);
                Assert.True(transport.Handler.ResponseStream.IsDisposed);
            }
        }

        private static void AssertRequest(WorkflowTransport transport, string workflowGuid)
        {
            AssertCommonRequest(transport);
            Assert.StartsWith(WorkflowPath, transport.Handler.RequestUri.AbsolutePath);
            Assert.Equal(workflowGuid, Uri.UnescapeDataString(
                transport.Handler.RequestUri.AbsolutePath.Substring(WorkflowPath.Length)));
        }

        private static void AssertCommonRequest(WorkflowTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.Handler.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Handler.Method);
            Assert.False(transport.Handler.HasBody);
            Assert.Equal("application/json", transport.Handler.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Timeout);
            Assert.Equal(string.Empty, transport.Handler.RequestUri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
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

        private sealed class WorkflowTransport : IDisposable
        {
            private readonly HttpClient client;
            internal RecordingHandler Handler { get; }
            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount { get; private set; }
            internal string Authority { get; private set; }
            internal TimeSpan Timeout => client.Timeout;

            internal WorkflowTransport(string payload, string failure = null)
            {
                Handler = new RecordingHandler(payload, failure);
                client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", Handler);
                Manager = new Route4MeManagerV5("fixture-key", authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-pod-workflow-read.invalid");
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
