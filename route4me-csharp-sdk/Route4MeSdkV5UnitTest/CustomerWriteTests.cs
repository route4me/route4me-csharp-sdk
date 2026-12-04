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
    public class CustomerWriteTests
    {
        private const string CustomerId = "0123456789ABCDEF0123456789ABCDEF";
        private const string CustomerPath = "/modules/api/v5.0/customers";

        [Theory]
        [InlineData(true, "en-US")]
        [InlineData(true, "fr-FR")]
        [InlineData(false, "en-US")]
        [InlineData(false, "fr-FR")]
        public void WritesCompleteJsonAndPreservesCallerAndResponseValues(bool create, string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var customer = (JObject)ParseJson(@"{
                    'name':'Café & 東 delivery','external_id':null,'accountable_person_id':9007199254740993,
                    'contacts':[{'type':'primary','first_name':'Zoë','last_name':'East','phone':'','email':'',
                        'custom_data':{'enabled':false,'date':'2026-12-03T10:15:30+02:00',
                            'precision':0.1234567890123456789012345678,'values':[null,false,0,[],{}]}}],
                    'addresses':[{'type':'billing','address':'Example address'}],
                    'currency':'USD','tax_id':null,'status':0,
                    'contracts':[{'start_date':'12-03-2026','expiration':'12-03-2027'}],
                    'creation_date':'12-03-2026','facilities':['0123456789abcdef0123456789abcdef']
                }");
                var owner = new JObject { ["customer"] = customer };
                var parent = customer.Parent;
                var before = customer.DeepClone();
                var responseBody = (JObject)before.DeepClone();
                responseBody["customer_id"] = CustomerId;
                responseBody["root_member_id"] = 9007199254740993L;
                responseBody["created_timestamp"] = 4102444800L;
                responseBody["created_day_id"] = 0;
                responseBody["created_by_member_id"] = 9007199254740994L;
                responseBody["updated_timestamp"] = 4102444801L;
                responseBody["facility_ids"] = customer["facilities"].DeepClone();
                responseBody["facilities"] = ParseJson(@"[{
                    'facility_id':'0123456789abcdef0123456789abcdef','facility_alias':'Main','status':'active',
                    'status_code':1,'address':'Example facility','coordinates':{'lat':0,'lng':-85.202452123456789},
                    'facility_types':[{'facility_type_id':9007199254740993,'facility_type_alias':'Depot','is_default':false}]
                }]");
                responseBody["future_field"] = ParseJson("{\"text\":\"2026-12-03T00:00:00Z\",\"nullable\":null}");
                using (var transport = new CustomerTransport(responseBody.ToString(Formatting.None)))
                {
                    var result = Write(transport.Manager, create, customer, out var error);
                    Assert.Null(error);
                    transport.AssertRequest(create ? HttpMethod.Post : HttpMethod.Put, create ? "" : "/" + CustomerId);
                    Assert.True(JToken.DeepEquals(before, ParseJson(transport.Body)));
                    Assert.Same(parent, customer.Parent);
                    Assert.Same(customer, owner["customer"]);
                    Assert.True(JToken.DeepEquals(before, customer));
                    Assert.True(JToken.DeepEquals(responseBody, result));
                    Assert.Equal(9007199254740993L, (long)result["accountable_person_id"]);
                    Assert.Equal(4102444800L, (long)result["created_timestamp"]);
                    var custom = result["contacts"][0]["custom_data"];
                    Assert.False((bool)custom["enabled"]);
                    Assert.Equal(JTokenType.String, custom["date"].Type);
                    Assert.Equal("2026-12-03T10:15:30+02:00", (string)custom["date"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)custom["precision"]);
                    Assert.Equal(JTokenType.Null, result["external_id"].Type);
                    Assert.Equal(0, (int)result["status"]);
                    Assert.Equal(JTokenType.Object, result["facilities"][0].Type);
                    Assert.False((bool)result["facilities"][0]["facility_types"][0]["is_default"]);
                    Assert.Equal(JTokenType.String, result["future_field"]["text"].Type);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("Customer")]
        public void CreateSendsOnlyTheRequiredFieldsAndLeavesValueValidationToTheApi(string name)
        {
            var customer = new JObject { ["name"] = name, ["accountable_person_id"] = 0 };
            using (var transport = new CustomerTransport("{}"))
            {
                Assert.NotNull(transport.Manager.CreateCustomer(customer, out var error));
                Assert.Null(error);
                transport.AssertRequest(HttpMethod.Post);
                var body = (JObject)ParseJson(transport.Body);
                Assert.Equal(2, body.Count);
                Assert.Equal(name, (string)body["name"]);
                Assert.Equal(0, (long)body["accountable_person_id"]);
                Assert.Null(body["status"]);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"external_id\":null}")]
        [InlineData("{\"status\":0}")]
        public void UpdateAcceptsPartialOrEmptyBodiesWithoutAddingCreationFields(string json)
        {
            var changes = (JObject)ParseJson(json);
            using (var transport = new CustomerTransport("{}"))
            {
                Assert.NotNull(transport.Manager.UpdateCustomer(CustomerId.ToLowerInvariant(), changes, out var error));
                Assert.Null(error);
                transport.AssertRequest(HttpMethod.Put, "/" + CustomerId.ToLowerInvariant());
                var body = (JObject)ParseJson(transport.Body);
                Assert.True(JToken.DeepEquals(changes, body));
                Assert.Null(body["name"]);
                Assert.Null(body["accountable_person_id"]);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{\"name\":null,\"accountable_person_id\":1}")]
        [InlineData("{\"name\":42,\"accountable_person_id\":1}")]
        [InlineData("{\"name\":\"Customer\"}")]
        [InlineData("{\"name\":\"Customer\",\"accountable_person_id\":null}")]
        [InlineData("{\"name\":\"Customer\",\"accountable_person_id\":\"1\"}")]
        [InlineData("{\"name\":\"Customer\",\"accountable_person_id\":1.5}")]
        public void CreateRejectsMissingOrMistypedRequiredFieldsBeforeTransport(string json)
        {
            using (var transport = new CustomerTransport("{}"))
            {
                Assert.Null(transport.Manager.CreateCustomer(json == null ? null : (JObject)ParseJson(json), out var error));
                Assert.False(error.Status);
                Assert.Contains("accountable_person_id", Assert.Single(error.Messages["Error"]));
                transport.AssertNotUsed();
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("0123456789ABCDEF0123456789ABCDE")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData("0123456789ABCDEF0123456789AB/..?\u0023")]
        public void UpdateRejectsInvalidPathIdsBeforeTransport(string id)
        {
            using (var transport = new CustomerTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateCustomer(id, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal customer ID", Assert.Single(error.Messages["Error"]));
                transport.AssertNotUsed();
            }
        }

        [Fact]
        public void UpdateRejectsANullBodyBeforeTransport()
        {
            using (var transport = new CustomerTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateCustomer(CustomerId, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("customer", Assert.Single(error.Messages["Error"]));
                transport.AssertNotUsed();
            }
        }

        [Theory]
        [InlineData(true, "{}")]
        [InlineData(true, "null")]
        [InlineData(true, "")]
        [InlineData(true, " \t")]
        [InlineData(false, "{}")]
        [InlineData(false, "null")]
        [InlineData(false, "")]
        [InlineData(false, " \t")]
        public void PreservesEmptyAndNullResponses(bool create, string payload)
        {
            using (var transport = new CustomerTransport(payload))
            {
                var result = Write(transport.Manager, create, ValidCustomer(), out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(result);
                else Assert.Null(result);
                transport.AssertRequest(create ? HttpMethod.Post : HttpMethod.Put, create ? "" : "/" + CustomerId);
            }
        }

        [Theory]
        [InlineData(true, "validation")]
        [InlineData(true, "server")]
        [InlineData(true, "transport")]
        [InlineData(true, "canceled")]
        [InlineData(true, "malformed")]
        [InlineData(true, "array")]
        [InlineData(true, "scalar")]
        [InlineData(false, "validation")]
        [InlineData(false, "server")]
        [InlineData(false, "transport")]
        [InlineData(false, "canceled")]
        [InlineData(false, "malformed")]
        [InlineData(false, "array")]
        [InlineData(false, "scalar")]
        [InlineData(false, "not-found")]
        public void FailuresReturnTheExistingErrorShape(bool create, string failure)
        {
            var payload = failure == "validation"
                ? "{\"status\":false,\"code\":406,\"messages\":{\"name\":[\"Fixture rejected\"]}}"
                : failure == "server" || failure == "not-found"
                    ? "{\"status\":false,\"messages\":[\"Fixture request failed\"]}"
                    : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{";
            using (var transport = new CustomerTransport(payload, failure))
            {
                Assert.Null(Write(transport.Manager, create, ValidCustomer(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "server" || failure == "not-found")
                    Assert.Contains("Fixture request failed", Assert.Single(error.Messages["ErrorMessageContent"]));
                else if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["name"]));
                }
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                transport.AssertRequest(create ? HttpMethod.Post : HttpMethod.Put, create ? "" : "/" + CustomerId);
            }
        }

        [Fact]
        public void ExistingCustomerLookupRemainsAGetWithoutABody()
        {
            using (var transport = new CustomerTransport("{\"customer_id\":\"" + CustomerId + "\",\"name\":\"Existing\"}"))
            {
                var result = transport.Manager.GetCustomerById(CustomerId, out var error);
                Assert.Null(error);
                Assert.Equal(CustomerId, (string)result["customer_id"]);
                transport.AssertRequest(HttpMethod.Get, "/" + CustomerId);
                Assert.Null(transport.Body);
            }
        }

        [Fact]
        public void ExistingCustomerListKeepsItsBodyAndEnvelope()
        {
            using (var transport = new CustomerTransport("{\"items\":[{\"customer_id\":\"" + CustomerId + "\"}]}"))
            {
                var result = transport.Manager.ListCustomers(null, out var error);
                Assert.Null(error);
                Assert.Equal(CustomerId, (string)Assert.Single(result.Items)["customer_id"]);
                transport.AssertRequest(HttpMethod.Post, "/list");
                Assert.Empty((JObject)ParseJson(transport.Body));
            }
        }

        private static JObject ValidCustomer() => new JObject { ["name"] = "Customer", ["accountable_person_id"] = 1 };

        private static JObject Write(Route4MeManagerV5 manager, bool create, JObject customer, out ResultResponse error)
        {
            return create ? manager.CreateCustomer(customer, out error) : manager.UpdateCustomer(CustomerId, customer, out error);
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class CustomerTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            private int acquireCount;
            private int requestCount;
            private string authority;
            private HttpMethod method;
            private Uri uri;
            private string contentType;
            private string charset;
            internal string Body;
            internal Route4MeManagerV5 Manager { get; }

            internal CustomerTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string requestAuthority)
            {
                acquireCount++;
                authority = requestAuthority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(requestAuthority) };
                return new HttpClientHolder(client, "offline-customer-write.invalid");
            }

            internal void AssertNotUsed()
            {
                Assert.Equal(0, acquireCount);
                Assert.Equal(0, requestCount);
            }

            internal void AssertRequest(HttpMethod expectedMethod, string suffix = "")
            {
                Assert.Equal(1, acquireCount);
                Assert.Equal(1, requestCount);
                Assert.Equal("https://wh.route4me.com", authority);
                Assert.Equal(expectedMethod, method);
                Assert.Equal(CustomerPath + suffix, uri.AbsolutePath);
                Assert.Equal(string.Empty, uri.Fragment);
                var query = HttpUtility.ParseQueryString(uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                if (expectedMethod != HttpMethod.Get)
                {
                    Assert.Equal("application/json", contentType);
                    Assert.Equal("utf-8", charset);
                    Assert.NotNull(Body);
                }
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                requestCount++;
                method = request.Method;
                uri = request.RequestUri;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    contentType = request.Content.Headers.ContentType?.MediaType;
                    charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "not-found" ? HttpStatusCode.NotFound :
                    failure == "validation" ? HttpStatusCode.NotAcceptable :
                    failure == "server" ? HttpStatusCode.InternalServerError :
                    method == HttpMethod.Post && uri.AbsolutePath == CustomerPath ? HttpStatusCode.Created : HttpStatusCode.OK;
                response = new HttpResponseMessage(status)
                {
                    Content = failure == "not-found" || failure == "server" ? (HttpContent)new StringContent(payload) :
                        new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
