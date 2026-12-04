using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class CustomerReadTests
    {
        private const string CustomerId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData(CustomerId)]
        [InlineData("0123456789abcdef0123456789abcdef")]
        public void ReadsTheBareCustomerAndPreservesValues(string id)
        {
            var payload = "{\"customer_id\":\"" + id + "\",\"name\":\"Café 東\"," +
                "\"root_member_id\":9007199254740993,\"customer_location_count\":0," +
                "\"accountable_person_first_name\":null,\"accountable_person_last_name\":\"\"," +
                "\"custom_data\":{\"created\":\"2026-10-08T10:15:30Z\"," +
                "\"decimal\":0.1234567890123456789012345678,\"unknown\":[false,null,{}]}}";
            using (var transport = new CustomerTransport(payload))
            {
                var customer = transport.Manager.GetCustomerById(id, out var error);

                Assert.Null(error);
                Assert.Equal(id, customer["customer_id"].Value<string>());
                Assert.Equal("Café 東", customer["name"].Value<string>());
                Assert.Equal(9007199254740993L, customer["root_member_id"].Value<long>());
                Assert.Equal(0, customer["customer_location_count"].Value<int>());
                Assert.Equal(JTokenType.Null, customer["accountable_person_first_name"].Type);
                Assert.Equal(string.Empty, customer["accountable_person_last_name"].Value<string>());
                var customData = Assert.IsType<JObject>(customer["custom_data"]);
                Assert.Equal(JTokenType.String, customData["created"].Type);
                Assert.Equal("2026-10-08T10:15:30Z", customData["created"].Value<string>());
                Assert.Equal(0.1234567890123456789012345678m, customData["decimal"].Value<decimal>());
                Assert.False(customData["unknown"][0].Value<bool>());
                Assert.Equal(JTokenType.Null, customData["unknown"][1].Type);
                Assert.Empty(Assert.IsType<JObject>(customData["unknown"][2]));
                Assert.Null(customer["data"]);
                transport.AssertRequest(id);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("0123456789ABCDEF0123456789ABCDE")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData("0123456789ABCDEF0123456789AB/..?")]
        public void RejectsInvalidIdsBeforeAcquiringTransport(string id)
        {
            using (var transport = new CustomerTransport("{}"))
            {
                Assert.Null(transport.Manager.GetCustomerById(id, out var error));
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal customer ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}", true)]
        [InlineData("null", false)]
        [InlineData("", false)]
        public void PreservesEmptyAndNullResponses(string body, bool hasObject)
        {
            using (var transport = new CustomerTransport(body))
            {
                var customer = transport.Manager.GetCustomerById(CustomerId, out var error);

                Assert.Null(error);
                if (hasObject) Assert.Empty(customer);
                else Assert.Null(customer);
                transport.AssertRequest(CustomerId);
            }
        }

        [Theory]
        [InlineData(404, "{}")]
        [InlineData(406, "{}")]
        [InlineData(500, "{}")]
        [InlineData(200, "{")]
        [InlineData(200, "[]")]
        public void ReturnsExistingErrorResponseOnHttpAndParsingFailures(int status, string body)
        {
            using (var transport = new CustomerTransport(body, (HttpStatusCode)status))
            {
                Assert.Null(transport.Manager.GetCustomerById(CustomerId, out var error));

                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (status != 200) Assert.Contains(status.ToString(), message);
                transport.AssertRequest(CustomerId);
            }
        }

        private sealed class CustomerTransport : HttpMessageHandler
        {
            private readonly HttpResponseMessage response;
            private HttpClient client;
            private Uri requestUri;
            private HttpMethod method;
            private string authority;
            private bool hasBody;

            internal CustomerTransport(string body, HttpStatusCode status = HttpStatusCode.OK)
            {
                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
                };
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount { get; private set; }
            internal int RequestCount { get; private set; }

            internal void AssertRequest(string customerId)
            {
                Assert.Equal(1, AcquireCount);
                Assert.Equal(1, RequestCount);
                Assert.Equal("https://wh.route4me.com", authority);
                Assert.Equal(HttpMethod.Get, method);
                Assert.False(hasBody);
                Assert.Equal("/modules/api/v5.0/customers/" + customerId, requestUri.AbsolutePath);
                Assert.Equal(string.Empty, requestUri.Fragment);
                var query = HttpUtility.ParseQueryString(requestUri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }

            private HttpClientHolder Acquire(string requestAuthority)
            {
                AcquireCount++;
                authority = requestAuthority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(requestAuthority) };
                return new HttpClientHolder(client, "offline-customer-read.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                requestUri = request.RequestUri;
                method = request.Method;
                hasBody = request.Content != null;
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
