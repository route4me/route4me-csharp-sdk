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
    public class PodWorkflowWriteTests
    {
        private const string WorkflowsPath = "/modules/api/v5.0/workflows";
        private const string WorkflowGuid = "fixture-workflow-guid";
        private const string Payload = @"{
            'data':{
                'workflow_guid':'returned-workflow-guid','workflow_id':'fixture-workflow-id',
                'root_member_id':9007199254740993,'is_enabled':false,'is_default':true,
                'title':'Fixture café 日本語',
                'done_actions':[{'title':'Signature','type':'signature','required':false}],
                'failed_actions':[{'title':'Reason','type':'text','required':true}],
                'last_updated_timestamp':4102444800,
                'future':{'at':'2030-01-01T10:15:30+02:00',
                    'amount':0.1234567890123456789012345678,'missing':null}
            },
            'extra':{'count':0,'enabled':false,'missing':null}
        }";

        [Theory]
        [InlineData(false, "en-US")]
        [InlineData(false, "fr-FR")]
        [InlineData(false, "ar-SA")]
        [InlineData(true, "en-US")]
        [InlineData(true, "fr-FR")]
        [InlineData(true, "ar-SA")]
        public void SendsPublishedPayloadAndRetainsTheCompleteEnvelope(bool update, string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var workflow = (JObject)Parse(@"{
                    'workflow_id':'fixture-workflow-id','is_enabled':false,'is_default':true,
                    'title':'Fixture café 日本語',
                    'done_actions':[{'title':'Signature','type':'signature','required':false}],
                    'failed_actions':[{'title':'Reason','type':'text','required':true}],
                    'root_member_id':9007199254740993,
                    'future':{'zero':0,'missing':null,'values':[null,false,0,[],{}],
                        'at':'2030-01-01T10:15:30+02:00','amount':0.1234567890123456789012345678}
                }");
                var owner = new JObject { ["workflow"] = workflow };
                var parent = workflow.Parent;
                var actions = workflow["done_actions"];
                var before = workflow.DeepClone();
                var beforeText = workflow.ToString(Formatting.None);
                using (var transport = new WorkflowTransport(Payload))
                {
                    var result = Invoke(transport.Manager, update, workflow, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(Payload), result));
                    Assert.Null(result["workflow_guid"]);
                    Assert.Equal("returned-workflow-guid", (string)result["data"]["workflow_guid"]);
                    Assert.Equal("fixture-workflow-id", (string)result["data"]["workflow_id"]);
                    Assert.Equal(9007199254740993L, (long)result["data"]["root_member_id"]);
                    Assert.Equal(4102444800L, (long)result["data"]["last_updated_timestamp"]);
                    Assert.False((bool)result["data"]["is_enabled"]);
                    Assert.True((bool)result["data"]["is_default"]);
                    Assert.False((bool)result["data"]["done_actions"][0]["required"]);
                    Assert.True((bool)result["data"]["failed_actions"][0]["required"]);
                    Assert.Equal(JTokenType.String, result["data"]["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["data"]["future"]["amount"]);
                    Assert.Equal(JTokenType.Null, result["extra"]["missing"].Type);
                    Assert.Equal(beforeText, transport.Body);
                    Assert.True(JToken.DeepEquals(before, Parse(transport.Body)));
                    Assert.Same(parent, workflow.Parent);
                    Assert.Same(workflow, owner["workflow"]);
                    Assert.Same(actions, workflow["done_actions"]);
                    Assert.True(JToken.DeepEquals(before, workflow));
                    Assert.Null(Parse(transport.Body)["workflow_guid"]);
                    AssertWriteRequest(transport, update, WorkflowGuid);
                    Assert.False(transport.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(false, "{}")]
        [InlineData(true, "{}")]
        [InlineData(false, "{\"title\":\"Fixture\"}")]
        [InlineData(true, "{\"title\":\"Fixture\"}")]
        [InlineData(false, "{\"is_enabled\":false,\"is_default\":false,\"title\":\"\",\"done_actions\":[],\"failed_actions\":[]}")]
        [InlineData(true, "{\"is_enabled\":false,\"is_default\":false,\"title\":\"\",\"done_actions\":[],\"failed_actions\":[]}")]
        [InlineData(false, "{\"workflow_id\":null,\"root_member_id\":null,\"title\":null,\"done_actions\":null,\"failed_actions\":null}")]
        [InlineData(true, "{\"workflow_id\":null,\"root_member_id\":null,\"title\":null,\"done_actions\":null,\"failed_actions\":null}")]
        public void PreservesOmittedNullAndEmptyValuesWithoutInventingRequiredFields(bool update, string json)
        {
            var workflow = (JObject)Parse(json);
            using (var transport = new WorkflowTransport("{}"))
            {
                Assert.NotNull(Invoke(transport.Manager, update, workflow, out var error));
                Assert.Null(error);
                Assert.Equal(workflow.ToString(Formatting.None), transport.Body);
                Assert.True(JToken.DeepEquals(workflow, Parse(transport.Body)));
                AssertWriteRequest(transport, update, WorkflowGuid);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RejectsNullPayloadBeforeTransport(bool update)
        {
            using (var transport = new WorkflowTransport("{}"))
            {
                Assert.Null(Invoke(transport.Manager, update, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("workflow", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData("opaque-workflow-guid")]
        [InlineData("workflow /?#+ café 日本語")]
        [InlineData("%2F%3F%23")]
        [InlineData("A\\B:C;D")]
        public void EncodesTheUpdateGuidAsOnePathSegment(string workflowGuid)
        {
            using (var transport = new WorkflowTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdatePodWorkflow(workflowGuid, new JObject(), out var error));
                Assert.Null(error);
                AssertWriteRequest(transport, true, workflowGuid);
                Assert.Equal(WorkflowsPath + "/" + Uri.EscapeDataString(workflowGuid), transport.Uri.AbsolutePath);
                Assert.Equal("{}", transport.Body);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotGuidsBeforeTransport(string workflowGuid)
        {
            using (var transport = new WorkflowTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdatePodWorkflow(workflowGuid, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Contains("workflow GUID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(false, "{}")]
        [InlineData(true, "{}")]
        [InlineData(false, "{\"data\":null}")]
        [InlineData(true, "{\"data\":null}")]
        [InlineData(false, "{\"data\":{}}")]
        [InlineData(true, "{\"data\":{}}")]
        [InlineData(false, "null")]
        [InlineData(true, "null")]
        [InlineData(false, "")]
        [InlineData(true, "")]
        [InlineData(false, " \t\r\n")]
        [InlineData(true, " \t\r\n")]
        public void PreservesEmptyAndNullResponseMeanings(bool update, string payload)
        {
            using (var transport = new WorkflowTransport(payload))
            {
                var result = Invoke(transport.Manager, update, new JObject(), out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertWriteRequest(transport, update, WorkflowGuid);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false, "{\"data\":]}")]
        [InlineData(true, "{\"data\":]}")]
        [InlineData(false, "[]")]
        [InlineData(true, "[]")]
        [InlineData(false, "true")]
        [InlineData(true, "true")]
        public void InvalidResponseJsonUsesTheExistingErrorShape(bool update, string payload)
        {
            using (var transport = new WorkflowTransport(payload))
            {
                Assert.Null(Invoke(transport.Manager, update, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertWriteRequest(transport, update, WorkflowGuid);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false, 406, true)]
        [InlineData(true, 406, true)]
        [InlineData(false, 500, true)]
        [InlineData(true, 500, true)]
        [InlineData(false, 404, true)]
        [InlineData(true, 404, true)]
        [InlineData(false, 500, false)]
        [InlineData(true, 500, false)]
        public void HttpFailuresKeepStructuredAndRawErrors(bool update, int status, bool streamContent)
        {
            var payload = status == 404 ? "{\"status\":false,\"code\":404}" :
                "{\"status\":false,\"code\":" + status.ToString(CultureInfo.InvariantCulture) +
                ",\"exit_code\":9,\"messages\":{\"title\":[\"Fixture rejected\"]}}";
            using (var transport = new WorkflowTransport(payload, status, streamContent))
            {
                Assert.Null(Invoke(transport.Manager, update, new JObject(), out var error));
                Assert.False(error.Status);
                if (!streamContent)
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else if (status == 404)
                    Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                else
                {
                    Assert.Equal(status, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["title"]));
                }
                AssertWriteRequest(transport, update, WorkflowGuid);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false, "transport")]
        [InlineData(true, "transport")]
        [InlineData(false, "canceled")]
        [InlineData(true, "canceled")]
        public void TransportFailuresDisposeTheRequestContent(bool update, string failure)
        {
            using (var transport = new WorkflowTransport("{}", failure: failure))
            {
                Assert.Null(Invoke(transport.Manager, update, new JObject(), out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrWhiteSpace(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertWriteRequest(transport, update, WorkflowGuid);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingWorkflowReadsKeepTheirPathsAndResponseEnvelopes(bool list)
        {
            const string workflowGuid = "existing /?#+ café";
            var payload = list
                ? "{\"data\":[{\"workflow_guid\":\"existing\"}],\"next_page_cursor\":null,\"total_items_count\":1}"
                : Payload;
            using (var transport = new WorkflowTransport(payload))
            {
                ResultResponse error;
                var result = list
                    ? transport.Manager.GetPodWorkflows(null, out error)
                    : transport.Manager.GetPodWorkflow(workflowGuid, out error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(list ? WorkflowsPath : WorkflowsPath + "/" + Uri.EscapeDataString(workflowGuid),
                    transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                AssertCommonRequest(transport);
            }
        }

        private static JObject Invoke(Route4MeManagerV5 manager, bool update, JObject workflow,
            out ResultResponse error)
        {
            return update
                ? manager.UpdatePodWorkflow(WorkflowGuid, workflow, out error)
                : manager.CreatePodWorkflow(workflow, out error);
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

        private static void AssertWriteRequest(WorkflowTransport transport, bool update, string workflowGuid)
        {
            AssertCommonRequest(transport);
            Assert.Equal(update ? HttpMethod.Put : HttpMethod.Post, transport.Method);
            Assert.Equal(update ? WorkflowsPath + "/" + Uri.EscapeDataString(workflowGuid) : WorkflowsPath,
                transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertCommonRequest(WorkflowTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class WorkflowTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool streamContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager;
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

            internal WorkflowTransport(string payload, int status = 200, bool streamContent = true, string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.streamContent = streamContent;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-pod-workflow-write.invalid");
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
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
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

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly WorkflowTransport owner;
                internal FakeHandler(WorkflowTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
