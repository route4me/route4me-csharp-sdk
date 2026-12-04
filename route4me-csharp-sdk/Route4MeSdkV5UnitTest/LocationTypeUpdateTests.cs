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
    public class LocationTypeUpdateTests
    {
        private const string TypeId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData(TypeId, false, false)]
        [InlineData(TypeId, false, true)]
        [InlineData("0123456789abcdef0123456789abcdef", true, false)]
        [InlineData("0123456789abcdef0123456789abcdef", true, true)]
        public void UpdatesTheExactIdWithBothRequiredBooleanFields(string id, bool parent, bool child)
        {
            const string name = "Dépôt \"east\" \\ hub";
            const string description = "日本語 & dispatch\nSecond line";
            var request = new LocationTypeCreateRequest
            {
                Name = name, Description = description, IsParentType = parent, IsChildType = child
            };
            var payload = new JObject
            {
                ["location_type_id"] = id, ["name"] = name, ["description"] = description,
                ["is_parent_type"] = parent, ["is_child_type"] = child, ["root_member_id"] = 0
            }.ToString();
            using (var transport = new UpdateTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.UpdateLocationType(id, request, out var error);

                Assert.Null(error);
                Assert.Equal(id, result.LocationTypeId);
                Assert.Equal(name, result.Name);
                Assert.Equal(description, result.Description);
                Assert.Equal(parent, result.IsParentType);
                Assert.Equal(child, result.IsChildType);
                Assert.Equal(0, result.RootMemberId);
                var body = AssertUpdateRequest(transport, id);
                Assert.Equal(4, body.Count);
                Assert.Equal(name, body["name"].Value<string>());
                Assert.Equal(description, body["description"].Value<string>());
                Assert.Equal(JTokenType.Boolean, body["is_parent_type"].Type);
                Assert.Equal(JTokenType.Boolean, body["is_child_type"].Type);
                Assert.Equal(parent, body["is_parent_type"].Value<bool>());
                Assert.Equal(child, body["is_child_type"].Value<bool>());
                Assert.Equal(name, request.Name);
                Assert.Equal(description, request.Description);
                Assert.Equal(parent, request.IsParentType);
                Assert.Equal(child, request.IsChildType);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void OptionalDescriptionKeepsTheExistingRequestModelSemantics(string description)
        {
            var request = new LocationTypeCreateRequest { Name = "Fixture", Description = description };
            using (var transport = new UpdateTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.UpdateLocationType(TypeId, request, out var error));
                Assert.Null(error);
                var body = AssertUpdateRequest(transport, TypeId);
                if (description == null)
                {
                    Assert.Null(body.Property("description"));
                    Assert.Equal(3, body.Count);
                }
                else
                {
                    Assert.Equal(string.Empty, body["description"].Value<string>());
                    Assert.Equal(4, body.Count);
                }
                Assert.False(body["is_parent_type"].Value<bool>());
                Assert.False(body["is_child_type"].Value<bool>());
            }
        }

        [Fact]
        public void DocumentedMaximumLengthValuesAreNotTruncated()
        {
            var request = new LocationTypeCreateRequest { Name = new string('n', 128), Description = new string('d', 255) };
            using (var transport = new UpdateTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.UpdateLocationType(TypeId, request, out var error));
                Assert.Null(error);
                var body = AssertUpdateRequest(transport, TypeId);
                Assert.Equal(request.Name, body["name"].Value<string>());
                Assert.Equal(request.Description, body["description"].Value<string>());
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("0123456789ABCDEF0123456789ABCDE")]
        [InlineData("0123456789ABCDEF0123456789ABCDEF0")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData("../0123456789ABCDEF0123456789ABCDEF?api_key=other")]
        public void RejectsInvalidIdsBeforeTransport(string id)
        {
            using (var transport = new UpdateTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateLocationType(id, new LocationTypeCreateRequest { Name = "Fixture" }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void NullRequestReturnsAnErrorBeforeTransport()
        {
            using (var transport = new UpdateTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateLocationType(TypeId, null, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("request", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"description\":null,\"root_member_id\":null,\"is_parent_type\":null,\"is_child_type\":null}")]
        [InlineData("null")]
        [InlineData("")]
        public void PreservesMissingAndNullResponseValues(string payload)
        {
            using (var transport = new UpdateTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.UpdateLocationType(TypeId, new LocationTypeCreateRequest { Name = "Fixture" }, out var error);
                Assert.Null(error);
                if (payload == "null" || payload == "") Assert.Null(result);
                else
                {
                    Assert.Null(result.LocationTypeId);
                    Assert.Null(result.Name);
                    Assert.Null(result.Description);
                    Assert.Null(result.IsParentType);
                    Assert.Null(result.IsChildType);
                    Assert.Null(result.RootMemberId);
                }
                AssertUpdateRequest(transport, TypeId);
            }
        }

        [Theory]
        [InlineData("not-found")]
        [InlineData("validation")]
        [InlineData("server")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("wrong-shape")]
        [InlineData("invalid-json")]
        public void FailuresKeepTheExistingErrorShape(string failure)
        {
            var payload = failure == "validation"
                ? "{\"status\":false,\"code\":406,\"messages\":{\"name\":[\"Fixture name rejected\"]}}"
                : failure == "not-found" || failure == "server"
                    ? "{\"status\":false,\"messages\":[\"Fixture failure\"]}"
                    : failure == "wrong-shape" ? "[]" : "{";
            using (var transport = new UpdateTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.UpdateLocationType(TypeId, new LocationTypeCreateRequest { Name = "Fixture" }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture name rejected", Assert.Single(error.Messages["name"]));
                }
                else if (failure == "not-found" || failure == "server")
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                AssertUpdateRequest(transport, TypeId);
            }
        }

        [Theory]
        [InlineData("create")]
        [InlineData("read")]
        [InlineData("delete")]
        [InlineData("list")]
        public void ExistingLocationTypeOperationsKeepTheirRequests(string operation)
        {
            var payload = operation == "delete" ? "{\"status\":true}" :
                operation == "list" ? "{\"data\":[]}" : "{\"location_type_id\":\"" + TypeId + "\"}";
            using (var transport = new UpdateTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                if (operation == "create")
                {
                    Assert.Equal(TypeId, manager.CreateLocationType(new LocationTypeCreateRequest { Name = "Fixture" }, out var error).LocationTypeId);
                    Assert.Null(error);
                    Assert.Equal(HttpMethod.Post, transport.Method);
                    var body = JObject.Parse(transport.Body);
                    Assert.Equal(3, body.Count);
                    Assert.Equal("Fixture", body["name"].Value<string>());
                    Assert.False(body["is_parent_type"].Value<bool>());
                    Assert.False(body["is_child_type"].Value<bool>());
                }
                else if (operation == "read")
                {
                    Assert.Equal(TypeId, manager.GetLocationTypeById(TypeId, out var error).LocationTypeId);
                    Assert.Null(error);
                    Assert.Equal(HttpMethod.Get, transport.Method);
                    Assert.Null(transport.Body);
                }
                else if (operation == "delete")
                {
                    Assert.True(manager.DeleteLocationType(TypeId, out var error).status);
                    Assert.Null(error);
                    Assert.Equal(HttpMethod.Delete, transport.Method);
                    Assert.Equal(string.Empty, transport.Body);
                    Assert.Null(transport.ContentType);
                }
                else
                {
                    Assert.Empty(manager.GetLocationTypes(out var error).Data);
                    Assert.Null(error);
                    Assert.Equal(HttpMethod.Get, transport.Method);
                    Assert.Null(transport.Body);
                }
                Assert.Equal(1, transport.AcquireCount);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal("/modules/api/v5.0/address-book/locations/types" +
                    (operation == "read" || operation == "delete" ? "/" + TypeId : ""), transport.Uri.AbsolutePath);
                Assert.Equal("?api_key=fixture-key", transport.Uri.Query);
            }
        }

        private static JObject AssertUpdateRequest(UpdateTransport transport, string id)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal("/modules/api/v5.0/address-book/locations/types/" + id, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Equal("utf-8", transport.Charset);
            return JObject.Parse(transport.Body);
        }

        private sealed class UpdateTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal UpdateTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-location-type-update.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Charset = request.Content?.Headers.ContentType?.CharSet;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                var status = failure == "not-found" ? HttpStatusCode.NotFound :
                    failure == "validation" ? HttpStatusCode.NotAcceptable :
                    failure == "server" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                HttpContent content = failure == "not-found" || failure == "server"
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
