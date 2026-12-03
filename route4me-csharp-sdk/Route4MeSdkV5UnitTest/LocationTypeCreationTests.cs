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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LocationTypeCreationTests
    {
        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void CreatesLocationTypeWithBothRequiredBooleanFields(bool parent, bool child)
        {
            const string name = "Dep\u00f4t \"east\" \\ hub";
            const string description = "\u65e5\u672c\u8a9e & dispatch\nSecond line";
            var parameters = new LocationTypeCreateRequest
            {
                Name = name, Description = description, IsParentType = parent, IsChildType = child
            };
            var payload = new JObject
            {
                ["location_type_id"] = "fixture-type", ["name"] = name, ["description"] = description,
                ["is_parent_type"] = parent, ["is_child_type"] = child, ["root_member_id"] = 0
            }.ToString();
            using (var transport = new CreationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.CreateLocationType(parameters, out var error);

                Assert.Null(error);
                Assert.Equal("fixture-type", result.LocationTypeId);
                Assert.Equal(name, result.Name);
                Assert.Equal(description, result.Description);
                Assert.Equal(parent, result.IsParentType);
                Assert.Equal(child, result.IsChildType);
                Assert.Equal(0, result.RootMemberId);
                var request = AssertRequest(transport);
                Assert.Equal(4, request.Count);
                Assert.Equal(name, request["name"].Value<string>());
                Assert.Equal(description, request["description"].Value<string>());
                Assert.Equal(JTokenType.Boolean, request["is_parent_type"].Type);
                Assert.Equal(JTokenType.Boolean, request["is_child_type"].Type);
                Assert.Equal(parent, request["is_parent_type"].Value<bool>());
                Assert.Equal(child, request["is_child_type"].Value<bool>());
                Assert.Equal(name, parameters.Name);
                Assert.Equal(description, parameters.Description);
                Assert.Equal(parent, parameters.IsParentType);
                Assert.Equal(child, parameters.IsChildType);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void NullDescriptionIsOmittedAndEmptyDescriptionIsPreserved(string description)
        {
            var parameters = new LocationTypeCreateRequest { Name = "Fixture", Description = description };
            using (var transport = new CreationTransport("{\"location_type_id\":\"fixture-type\"}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.CreateLocationType(parameters, out var error));
                Assert.Null(error);
                var request = AssertRequest(transport);
                if (description == null)
                {
                    Assert.Null(request.Property("description"));
                    Assert.Equal(3, request.Count);
                }
                else
                {
                    Assert.Equal(string.Empty, request["description"].Value<string>());
                    Assert.Equal(4, request.Count);
                }
                Assert.False(request["is_parent_type"].Value<bool>());
                Assert.False(request["is_child_type"].Value<bool>());
                Assert.Equal(description, parameters.Description);
            }
        }

        [Fact]
        public void DocumentedMaximumLengthValuesAreSentWithoutTruncation()
        {
            var parameters = new LocationTypeCreateRequest { Name = new string('n', 128), Description = new string('d', 255) };
            using (var transport = new CreationTransport("{\"location_type_id\":\"fixture-type\"}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.CreateLocationType(parameters, out var error));
                Assert.Null(error);
                var request = AssertRequest(transport);
                Assert.Equal(parameters.Name, request["name"].Value<string>());
                Assert.Equal(parameters.Description, request["description"].Value<string>());
                Assert.Equal(128, parameters.Name.Length);
                Assert.Equal(255, parameters.Description.Length);
            }
        }

        [Fact]
        public void NullRequestReturnsAnErrorBeforeSending()
        {
            using (var transport = new CreationTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.CreateLocationType(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("request", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.RequestCount);
                Assert.Null(transport.Authority);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        public void PreservesMissingAndNullResponseValues(string payload)
        {
            using (var transport = new CreationTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.CreateLocationType(new LocationTypeCreateRequest { Name = "Fixture" }, out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(result);
                else
                {
                    Assert.Null(result.LocationTypeId);
                    Assert.Null(result.Name);
                    Assert.Null(result.Description);
                    Assert.Null(result.IsParentType);
                    Assert.Null(result.IsChildType);
                    Assert.Null(result.RootMemberId);
                }
                AssertRequest(transport);
            }
        }

        [Theory]
        [InlineData("validation")]
        [InlineData("server")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("wrong-shape")]
        [InlineData("invalid-json")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "validation"
                ? "{\"status\":false,\"code\":406,\"messages\":{\"name\":[\"Fixture name rejected\"]}}"
                : failure == "server"
                    ? "{\"status\":false,\"code\":500,\"messages\":[\"Fixture server failure\"]}"
                    : failure == "wrong-shape" ? "[]" : "{";
            using (var transport = new CreationTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.CreateLocationType(new LocationTypeCreateRequest { Name = "Fixture" }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture name rejected", Assert.Single(error.Messages["name"]));
                }
                else if (failure == "server")
                {
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                }
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                AssertRequest(transport);
            }
        }

        private static JObject AssertRequest(CreationTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-book/locations/types", transport.Uri.AbsolutePath);
            Assert.Equal("?api_key=fixture-key", transport.Uri.Query);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Uri.Query)["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            return JObject.Parse(transport.Body);
        }

        private sealed class CreationTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public string Body { get; private set; }
            public string ContentType { get; private set; }
            public string Charset { get; private set; }

            public CreationTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                ContentType = request.Content.Headers.ContentType.MediaType;
                Charset = request.Content.Headers.ContentType.CharSet;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "validation" ? HttpStatusCode.NotAcceptable
                    : failure == "server" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                HttpContent content = failure == "server"
                    ? (HttpContent)new StringContent(payload, Encoding.UTF8, "application/json")
                    : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)));
                response = new HttpResponseMessage(status) { Content = content };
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
