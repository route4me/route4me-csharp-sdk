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
    public class DriverReviewSettingsUploadTests
    {
        private const string UploadPath = "/modules/api/v5.0/driver-reviews/settings/upload";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsJsonAndPreservesCallerOwnershipAndCompleteResponse(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var settings = (JObject)Parse(@"{
                    'question':'Fixture café 日本語','logo_background_color':'#FFFFFF',
                    'future':{'enabled':false,'count':0,'missing':null,
                        'amount':0.1234567890123456789012345678,
                        'at':'2030-01-01T10:15:30+02:00','values':[null,false,0,[],{}]}
                }");
                var owner = new JObject { ["settings"] = settings };
                var parent = settings.Parent;
                var future = settings["future"];
                var before = settings.DeepClone();
                const string payload = "{\"status\":true,\"code\":200,\"exit_code\":0," +
                    "\"messages\":{\"question\":[\"Fixture stored\"]},\"future\":{\"nullable\":null," +
                    "\"at\":\"2030-01-01T10:15:30+02:00\",\"amount\":0.1234567890123456789012345678}}";
                using (var transport = new UploadTransport(payload))
                {
                    var response = transport.Manager.UploadDriverReviewSettings(settings, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(payload), response));
                    Assert.True((bool)response["status"]);
                    Assert.Equal(200, (int)response["code"]);
                    Assert.Equal(0, (int)response["exit_code"]);
                    Assert.Equal("Fixture stored", (string)response["messages"]["question"][0]);
                    Assert.Equal(JTokenType.Null, response["future"]["nullable"].Type);
                    Assert.Equal(JTokenType.String, response["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)response["future"]["amount"]);
                    Assert.True(JToken.DeepEquals(before, Parse(transport.Body)));
                    Assert.Same(parent, settings.Parent);
                    Assert.Same(settings, owner["settings"]);
                    Assert.Same(future, settings["future"]);
                    Assert.True(JToken.DeepEquals(before, settings));
                    var body = Assert.IsType<JObject>(Parse(transport.Body));
                    Assert.Null(body["_"]);
                    Assert.Null(body["logo_picture"]);
                    AssertUploadRequest(transport);
                    Assert.False(transport.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"question\":\"Fixture question\"}")]
        [InlineData("{\"logo_background_color\":\"#000000\"}")]
        [InlineData("{\"question\":null,\"logo_background_color\":null}")]
        [InlineData("{\"question\":\"\",\"logo_background_color\":\"\"}")]
        public void SendsSuppliedSettingsWithoutInferringRequiredFields(string json)
        {
            var settings = (JObject)Parse(json);
            using (var transport = new UploadTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UploadDriverReviewSettings(settings, out var error));
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(settings, Parse(transport.Body)));
                AssertUploadRequest(transport);
            }
        }

        [Fact]
        public void RejectsNullPayloadBeforeTransport()
        {
            using (var transport = new UploadTransport("{}"))
            {
                Assert.Null(transport.Manager.UploadDriverReviewSettings(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("settings", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("{\"status\":false,\"code\":403,\"exit_code\":7}")]
        [InlineData("{\"messages\":{\"logo_picture\":[\"Fixture validation message\"]}}")]
        public void RetainsResponseFieldsWithoutDerivingSuccess(string payload)
        {
            using (var transport = new UploadTransport(payload))
            {
                var result = transport.Manager.UploadDriverReviewSettings(new JObject(), out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertUploadRequest(transport);
            }
        }

        [Theory]
        [InlineData("{\"status\":]}")]
        [InlineData("[]")]
        [InlineData("true")]
        public void InvalidJsonUsesTheExistingErrorShape(string payload)
        {
            using (var transport = new UploadTransport(payload))
            {
                Assert.Null(transport.Manager.UploadDriverReviewSettings(new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertUploadRequest(transport);
            }
        }

        [Theory]
        [InlineData(406, true)]
        [InlineData(406, false)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresKeepStructuredAndRawPostErrors(int status, bool streamContent)
        {
            var payload = "{\"status\":false,\"code\":" + status.ToString(CultureInfo.InvariantCulture) +
                ",\"exit_code\":9,\"messages\":{\"question\":[\"Fixture rejected\"]}}";
            using (var transport = new UploadTransport(payload, status, streamContent))
            {
                Assert.Null(transport.Manager.UploadDriverReviewSettings(new JObject(), out var error));
                Assert.False(error.Status);
                if (streamContent)
                {
                    Assert.Equal(status, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["question"]));
                }
                else Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                AssertUploadRequest(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepTheExistingErrorShape(string failure)
        {
            using (var transport = new UploadTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.UploadDriverReviewSettings(new JObject(), out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertUploadRequest(transport);
                Assert.False(transport.RequestStream.CanRead);
            }
        }

        [Fact]
        public void ExistingMemberSettingsReadKeepsItsBareObjectAndGetRequest()
        {
            const string payload = "{\"question\":\"Member fixture\",\"logo_path\":null," +
                "\"future\":{\"at\":\"2030-01-01T10:15:30+02:00\"}}";
            using (var transport = new UploadTransport(payload))
            {
                var result = transport.Manager.GetDriverReviewSettingsByMember(out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/driver-reviews/settings/get-by-member", transport.Uri.AbsolutePath);
                Assert.Null(transport.Body);
                AssertCommonRequest(transport);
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

        private static void AssertUploadRequest(UploadTransport transport)
        {
            AssertCommonRequest(transport);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(UploadPath, transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertCommonRequest(UploadTransport transport)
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

        private sealed class UploadTransport : IDisposable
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

            internal UploadTransport(string payload, int status = 200, bool streamContent = true, string failure = null)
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
                return new HttpClientHolder(Client, "offline-driver-review-settings-upload.invalid");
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
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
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
                private readonly UploadTransport owner;
                internal FakeHandler(UploadTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
