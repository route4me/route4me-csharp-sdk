using System;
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
    public class OaAccountResourceUpdateTests
    {
        private const string Key = "fixture +&?% 雪";
        private const string Id = "009007199254740993 /?&=+#%2F café";
        private const string ConnectionId = "connection /?&=+#%2F 日本語";
        private const string Name = "Fixture \"connection\" \\ + 雪";
        private static readonly string[] Operations = { "affiliate", "participant", "connection", "vendor" };
        private const string ResponseJson = @"{
            'data':{'user_id':'009007199254740993','company_name':'Fixture','name':'Fixture connection',
                'is_active':false,'website':null,'vendor_id':0,'updated_at':'2100-01-01T10:15:30+02:00'},
            'metadata':{'user_id':'fixture-participant','count':9007199254740993},
            'future':{'amount':0.1234567890123456789012345678,'values':[false,0,null,{},[]]}}";

        [Theory]
        [InlineData("affiliate", false)]
        [InlineData("affiliate", true)]
        [InlineData("participant", false)]
        [InlineData("participant", true)]
        [InlineData("connection", false)]
        [InlineData("connection", true)]
        [InlineData("vendor", false)]
        [InlineData("vendor", true)]
        public void SendsOneExactPutAndRetainsTheCompleteObject(string operation, bool streamContent)
        {
            var changes = Changes();
            var owner = new JObject { ["changes"] = changes };
            var parent = changes.Parent;
            var nested = changes["future"];
            var before = changes.ToString(Formatting.None);
            using (var transport = new UpdateTransport(ResponseJson, streamContent: streamContent))
            {
                var result = Call(transport.Manager, operation, changes, out var error);
                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(Parse(ResponseJson), result));
                Assert.False((bool)result["data"]["is_active"]);
                Assert.Equal(JTokenType.Null, result["data"]["website"].Type);
                Assert.Equal(JTokenType.String, result["data"]["updated_at"].Type);
                Assert.Equal("2100-01-01T10:15:30+02:00", (string)result["data"]["updated_at"]);
                Assert.Equal(9007199254740993L, (long)result["metadata"]["count"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                AssertRequest(transport, operation, operation == "connection"
                    ? new JObject { ["name"] = Name }.ToString(Formatting.None) : before);
                Assert.Equal(before, changes.ToString(Formatting.None));
                Assert.Same(parent, changes.Parent);
                Assert.Same(nested, changes["future"]);
                Assert.Same(changes, owner["changes"]);
                Assert.True(transport.ResponseDisposed);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{'is_active':false,'vendor_id':0,'website':null,'company_name':''}")]
        [InlineData("{'future':{'amount':0.1234567890123456789012345678,'at':'2100-01-01T00:00:00Z','items':[]}}")]
        public void PreservesPartialAndExplicitValuesWithoutAddingFields(string json)
        {
            foreach (var operation in new[] { "affiliate", "participant", "vendor" })
            {
                var changes = Parse(json);
                var before = changes.ToString(Formatting.None);
                using (var transport = new UpdateTransport("{}"))
                {
                    Assert.Empty(Call(transport.Manager, operation, changes, out var error));
                    Assert.Empty(error);
                    AssertRequest(transport, operation, before);
                    Assert.Equal(before, changes.ToString(Formatting.None));
                }
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(Name)]
        [InlineData("2100-01-01T00:00:00Z")]
        public void ConnectionUpdateSendsOnlyTheExplicitName(string name)
        {
            using (var transport = new UpdateTransport("{}"))
            {
                Assert.Empty(transport.Manager.UpdateOaParticipantTelematicsConnectionName(Id, ConnectionId,
                    name, out var error));
                Assert.Empty(error);
                var body = Parse(transport.Body);
                Assert.Single(body.Properties());
                Assert.Equal(name, (string)body["name"]);
                Assert.Equal(JTokenType.String, body["name"].Type);
                AssertRequest(transport, "connection", new JObject { ["name"] = name }.ToString(Formatting.None));
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        public void EncodesTheApiKeyAsExactlyOneQueryValue(string key)
        {
            foreach (var operation in Operations)
            using (var transport = new UpdateTransport("{}", key: key))
            {
                Assert.Empty(Call(transport.Manager, operation, Changes(), out var error));
                Assert.Empty(error);
                AssertRequest(transport, operation, transport.Body);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingOrDotSegmentIdsBeforeTransport(string id)
        {
            foreach (var operation in Operations)
            using (var transport = new UpdateTransport("{}"))
            {
                Assert.Null(Call(transport.Manager, operation, Changes(), out var error, id));
                Assert.NotEmpty(error);
                Assert.Equal(0, transport.Calls);
            }
            using (var transport = new UpdateTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateOaParticipantTelematicsConnectionName(Id, id, Name,
                    out var error));
                Assert.Equal("An OA telematics connection ID other than a dot segment is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Fact]
        public void RejectsNullJsonBeforeTransport()
        {
            foreach (var operation in new[] { "affiliate", "participant", "vendor" })
            using (var transport = new UpdateTransport("{}"))
            {
                Assert.Null(Call(transport.Manager, operation, null, out var error));
                Assert.Equal("An OA update payload is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Fact]
        public void RejectsANullConnectionNameBeforeTransport()
        {
            using (var transport = new UpdateTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateOaParticipantTelematicsConnectionName(Id, ConnectionId,
                    null, out var error));
                Assert.Equal("An OA telematics connection name is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresTheConfiguredApiKeyBeforeTransport(string key)
        {
            foreach (var operation in Operations)
            using (var transport = new UpdateTransport("{}", key: key))
            {
                Assert.Null(Call(transport.Manager, operation, Changes(), out var error));
                Assert.Equal("A Route4Me API key is required.", error);
                Assert.Equal(0, transport.Calls);
            }
        }

        [Theory]
        [InlineData("http", 403)]
        [InlineData("http", 404)]
        [InlineData("http", 500)]
        [InlineData("http", 302)]
        [InlineData("malformed", 200)]
        [InlineData("array", 200)]
        [InlineData("network", 200)]
        [InlineData("canceled", 200)]
        public void UsesFixedErrorsAndNeverRetriesOrExposesPayloads(string failure, int status)
        {
            var payload = failure == "malformed" ? "{\"fixture-private\":]}" :
                failure == "array" ? "[]" : "fixture-private " + Key;
            foreach (var operation in Operations)
            using (var transport = new UpdateTransport(payload, status: (HttpStatusCode)status, failure: failure))
            {
                Assert.Null(Call(transport.Manager, operation, Changes(), out var error));
                var suffix = failure == "http" ? " request failed (HTTP " + status + ")." :
                    failure == "network" ? " request failed." :
                    failure == "canceled" ? " request was canceled or timed out." :
                    " response was not a JSON object.";
                Assert.Equal(OperationLabel(operation) + suffix, error);
                Assert.DoesNotContain("fixture-private", error);
                Assert.DoesNotContain(Key, error);
                Assert.DoesNotContain(Id, error);
                AssertRequest(transport, operation, transport.Body);
                if (failure != "network" && failure != "canceled") Assert.True(transport.ResponseDisposed);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void KeepsEmptySuccessfulResponsesNullWithoutInventingSuccess(string payload)
        {
            foreach (var operation in Operations)
            using (var transport = new UpdateTransport(payload))
            {
                Assert.Null(Call(transport.Manager, operation, Changes(), out var error));
                Assert.Empty(error);
                AssertRequest(transport, operation, transport.Body);
                if (payload != null) Assert.True(transport.ResponseDisposed);
            }
        }

        [Fact]
        public void CompletesAsyncTransportWithoutPumpingTheCallingContext()
        {
            using (var transport = new UpdateTransport("{}"))
            {
                var call = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var result = transport.Manager.UpdateOaParticipant(Id, Changes(), out var error);
                        Assert.Empty(error);
                        return result;
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(previous); }
                });
                Assert.True(call.Wait(TimeSpan.FromSeconds(10)), "The offline request did not finish.");
                Assert.Empty(call.GetAwaiter().GetResult());
                AssertRequest(transport, "participant", transport.Body);
            }
        }

        [Theory]
        [InlineData("depot")]
        [InlineData("proxy")]
        public void ExistingOaReadsRemainBodylessGetRequests(string operation)
        {
            using (var transport = new UpdateTransport("{\"data\":{},\"metadata\":{\"count\":0}}"))
            {
                string error;
                var result = operation == "depot"
                    ? transport.Manager.GetOaDepot(Id, out error)
                    : transport.Manager.GetOaRouteData(Id, out error);
                Assert.Empty(error);
                Assert.Equal(0, (int)result["metadata"]["count"]);
                AssertCommon(transport);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal((operation == "depot" ? "/api/v1/depot/" : "/api/v1/route-data-proxy/") +
                    Uri.EscapeDataString(Id), transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                Assert.Null(transport.ContentType);
                Assert.True(transport.ResponseDisposed);
            }
        }

        private static JObject Call(Route4MeManager manager, string operation, JObject changes, out string error,
            string id = Id)
        {
            switch (operation)
            {
                case "affiliate": return manager.UpdateOaAffiliate(id, changes, out error);
                case "participant": return manager.UpdateOaParticipant(id, changes, out error);
                case "connection": return manager.UpdateOaParticipantTelematicsConnectionName(id, ConnectionId, Name, out error);
                case "vendor": return manager.UpdateOaVendor(id, changes, out error);
                default: throw new ArgumentException("Unknown fixture operation.");
            }
        }

        private static string OperationLabel(string operation) => operation == "connection"
            ? "OA participant connection name update" : "OA " + operation + " update";

        private static JObject Changes() => Parse(@"{
            'is_active':false,'company_name':'Fixture','website':null,'vendor_id':0,
            'affiliate_user_id':'fixture-affiliate','future':{'count':9007199254740993,
                'amount':0.1234567890123456789012345678,'at':'2100-01-01T00:00:00Z','items':[false,0,null]}}");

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

        private static void AssertRequest(UpdateTransport transport, string operation, string body)
        {
            AssertCommon(transport);
            var resource = operation == "affiliate" ? "affiliates" : operation == "vendor" ? "vendors" : "participants";
            var path = "/api/v1/user/" + resource + "/" + Uri.EscapeDataString(Id);
            if (operation == "connection") path += "/telematics-connection/" + Uri.EscapeDataString(ConnectionId);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal(body, transport.Body);
            Assert.Equal("application/json", transport.ContentType);
            Assert.False(transport.RequestStream.CanRead);
        }

        private static void AssertCommon(UpdateTransport transport)
        {
            Assert.Equal(1, transport.Calls);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            Assert.True(transport.CanBeCanceled);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
            Assert.Equal("api_key", Assert.Single(query.AllKeys));
            Assert.Equal(transport.Key, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class UpdateTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly string failure;
            private readonly bool streamContent;
            private bool disposed;
            internal readonly HttpClient Client;
            internal readonly Route4MeManager Manager;
            internal readonly string Key;
            internal int Calls;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Body;
            internal string ContentType;
            internal string Accept;
            internal bool HasAuthorization;
            internal bool HasCookie;
            internal bool CanBeCanceled;
            internal bool ResponseDisposed;
            internal Stream RequestStream;

            internal UpdateTransport(string payload, HttpStatusCode status = HttpStatusCode.OK,
                string key = OaAccountResourceUpdateTests.Key, string failure = null, bool streamContent = false)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                this.streamContent = streamContent;
                Key = key;
                Client = HttpClientHolderManager.CreateHttpClient("https://oa.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."), Client);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Calls++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                CanBeCanceled = token.CanBeCanceled;
                ContentType = request.Content?.Headers.ContentType?.ToString();
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                }
                await Task.Yield();
                if (failure == "network") throw new HttpRequestException("fixture-private " + Uri.Query);
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                var response = new HttpResponseMessage(status);
                if (payload != null)
                    response.Content = streamContent
                        ? (HttpContent)new TrackedStreamContent(payload, () => ResponseDisposed = true)
                        : new TrackedStringContent(payload, () => ResponseDisposed = true);
                if ((int)status == 302) response.Headers.Location = new Uri("https://offline.invalid/never-follow");
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !disposed)
                {
                    disposed = true;
                    Client.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        private sealed class TrackedStringContent : StringContent
        {
            private readonly Action disposed;
            internal TrackedStringContent(string body, Action disposed) : base(body, Encoding.UTF8, "application/json")
            { this.disposed = disposed; }
            protected override void Dispose(bool disposing)
            {
                if (disposing) disposed();
                base.Dispose(disposing);
            }
        }

        private sealed class TrackedStreamContent : StreamContent
        {
            private readonly Action disposed;
            internal TrackedStreamContent(string body, Action disposed) : base(new MemoryStream(Encoding.UTF8.GetBytes(body)))
            { this.disposed = disposed; }
            protected override void Dispose(bool disposing)
            {
                if (disposing) disposed();
                base.Dispose(disposing);
            }
        }
    }
}
