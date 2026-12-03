using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AddressBookCustomFieldsTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LoadsAvailableFieldDefinitions(bool empty)
        {
            const string populated = "{\"custom_fields\":[{\"label\":\"Delivery Zone\",\"value\":\"zone\"," +
                                     "\"kind\":\"dynamic\",\"type\":\"string\",\"operators_exclude\":[\"between\"]}]}";
            using (var handler = new RecordingHandler(HttpStatusCode.OK, empty ? "{\"custom_fields\":[]}" : populated))
            using (var client = new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") })
            {
                string authority = null;
                var manager = new Route4MeManagerV5("fixture-key",
                    requestedAuthority =>
                    {
                        authority = requestedAuthority;
                        return new HttpClientHolder(client, "offline.invalid");
                    });
                var result = manager.GetAddressBookCustomFields(out var error);

                Assert.Null(error);
                Assert.Equal("https://wh.route4me.com", authority);
                Assert.Equal(HttpMethod.Get, handler.Method);
                Assert.Equal("/modules/api/v5.0/address-book/addresses/custom-fields", handler.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(handler.Uri.Query);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(1, query.Count);
                Assert.False(handler.HasContent);
                if (empty)
                {
                    Assert.Empty(result.CustomFields);
                    return;
                }

                var field = Assert.Single(result.CustomFields);
                Assert.Equal("Delivery Zone", field.Label);
                Assert.Equal("zone", field.Value);
                Assert.Equal("dynamic", field.Kind);
                Assert.Equal("string", field.Type);
                Assert.Equal("between", Assert.Single(field.OperatorsExclude));
            }
        }

        [Fact]
        public void ReportsHttpFailureThroughTheExistingResultResponse()
        {
            using (var handler = new RecordingHandler(HttpStatusCode.Forbidden, "{}"))
            using (var client = new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") })
            {
                var manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline.invalid"));
                Assert.Null(manager.GetAddressBookCustomFields(out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
            }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode status;
            private readonly string body;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasContent;

            internal RecordingHandler(HttpStatusCode status, string body)
            {
                this.status = status;
                this.body = body;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Method = request.Method;
                Uri = request.RequestUri;
                HasContent = request.Content != null;
                return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
            }
        }
    }
}
