using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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
    public class OrderGroupTests
    {
        private const string GroupId = "group /?&=+# 例";
        private const string ProfileId = "profile%2F + café";
        private const string ListingPath = "/modules/api/v5.0/orders/aggregation/combined";
        private const string AssignmentPath = "/modules/api/v5.0/orders/aggregation/assign-optimization-profile";

        [Theory]
        [InlineData(200, "application/json", " {\r\n  \"data\": {\"id\": 9007199254740993, \"date\": \"2026-12-06T10:15:30+02:00\"}\r\n}\t")]
        [InlineData(200, "application/json", "[false, 0, null]")]
        [InlineData(200, "application/json", "null")]
        [InlineData(200, "text/plain", "  Accepted: café 日本語\r\n")]
        [InlineData(200, "text/plain", "{text that resembles JSON")]
        [InlineData(200, "text/plain", " \t\r\n")]
        [InlineData(204, "text/plain", "")]
        public void PreservesCompleteJsonAndPlainSuccessText(int status, string mediaType, string body)
        {
            using (var transport = new OrderGroupTransport(status, body, mediaType))
            {
                var response = transport.Manager.AssignOptimizationProfileToOrderGroup(GroupId, ProfileId, out var error);

                Assert.Null(error);
                Assert.Equal(body, response);
                AssertAssignmentRequest(transport);
            }
        }

        [Theory]
        [InlineData(null, ProfileId)]
        [InlineData("", ProfileId)]
        [InlineData(" \t", ProfileId)]
        [InlineData(GroupId, null)]
        [InlineData(GroupId, "")]
        [InlineData(GroupId, " \t")]
        public void RejectsMissingIdsBeforeAcquiringTransport(string groupId, string profileId)
        {
            using (var transport = new OrderGroupTransport())
            {
                Assert.Null(transport.Manager.AssignOptimizationProfileToOrderGroup(groupId, profileId, out var error));
                Assert.False(error.Status);
                Assert.Contains("group ID", Assert.Single(error.Messages["Error"]));
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("")]
        [InlineData(null)]
        public void EncodesConfiguredKeysOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new OrderGroupTransport(apiKey: apiKey))
            {
                Assert.Equal("{}", transport.Manager.AssignOptimizationProfileToOrderGroup(GroupId, ProfileId,
                    out var error));
                Assert.Null(error);
                AssertAssignmentRequest(transport, apiKey);
            }
        }

        [Fact]
        public void PreservesStructuredHttpErrors()
        {
            using (var transport = new OrderGroupTransport(406,
                "{\"status\":false,\"code\":406,\"messages\":{\"group_id\":[\"Fixture rejected\"]}}"))
            {
                Assert.Null(transport.Manager.AssignOptimizationProfileToOrderGroup(GroupId, ProfileId, out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["group_id"]));
                AssertAssignmentRequest(transport);
            }
        }

        [Theory]
        [InlineData("unavailable")]
        [InlineData("canceled")]
        public void PreservesTransportErrorsAndDisposesTheRequest(string failure)
        {
            using (var transport = new OrderGroupTransport(failure: failure))
            {
                Assert.Null(transport.Manager.AssignOptimizationProfileToOrderGroup(GroupId, ProfileId, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertAssignmentRequest(transport);
            }
        }

        [Fact]
        public void ListsGroupsAndPreservesTheCompleteEnvelope()
        {
            const string json = "{\"data\":{\"items\":[{\"id\":9007199254740993,\"name\":\"Café\"," +
                "\"scheduled_for\":\"2040-04-02T06:00:00+02:00\",\"weight\":0.1234567890123456789}]," +
                "\"page\":2,\"total\":18,\"next_cursor\":\"page+/=\"},\"future\":[false,null]}";
            var request = ListingRequest();
            var originalRequest = request.DeepClone();
            using (var transport = new OrderGroupTransport(body: json))
            {
                var response = transport.Manager.GetOrderGroups(request, out var error);

                Assert.Null(error);
                AssertGroupRequest(transport, ListingPath);
                Assert.True(JToken.DeepEquals(originalRequest, JObject.Parse(transport.RequestBody)));
                Assert.True(JToken.DeepEquals(originalRequest, request));
                var data = Assert.IsType<JObject>(response["data"]);
                var group = Assert.IsType<JObject>(Assert.Single(Assert.IsType<JArray>(data["items"])));
                Assert.Equal(9007199254740993L, (long)group["id"]);
                Assert.Equal("Café", (string)group["name"]);
                Assert.Equal(JTokenType.String, group["scheduled_for"].Type);
                Assert.Equal("2040-04-02T06:00:00+02:00", (string)group["scheduled_for"]);
                Assert.Equal(0.1234567890123456789m, (decimal)group["weight"]);
                Assert.Equal(2, (int)data["page"]);
                Assert.Equal(18, (int)data["total"]);
                Assert.Equal("page+/=", (string)data["next_cursor"]);
                Assert.True(JToken.DeepEquals(new JArray(false, null), response["future"]));
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("")]
        [InlineData(null)]
        public void GroupListingEncodesOnlyTheConfiguredQueryKey(string apiKey)
        {
            using (var transport = new OrderGroupTransport(body: "{\"data\":{\"items\":[]}}", apiKey: apiKey))
            {
                var response = transport.Manager.GetOrderGroups(ListingRequest(), out var error);

                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(response["data"]["items"]));
                AssertGroupRequest(transport, ListingPath, apiKey);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("{}")]
        [InlineData("{\"filters\":[]}")]
        [InlineData("{\"filters\":{\"statuses\":[1]}}")]
        [InlineData("{\"filters\":{\"scheduled_for_range\":[\"2040-04-01\",\"2040-04-30\"],\"statuses\":1}}")]
        public void GroupListingRequiresItsPublishedFilterArrays(string body)
        {
            using (var transport = new OrderGroupTransport())
            {
                var request = body == null ? null : JObject.Parse(body);
                Assert.Null(transport.Manager.GetOrderGroups(request, out var error));
                Assert.False(error.Status);
                Assert.Contains("scheduled_for_range and statuses", Assert.Single(error.Messages["Error"]));
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData(200, "")]
        [InlineData(200, "null")]
        [InlineData(204, "")]
        public void GroupListingReturnsNullWithoutAnErrorForEmptySuccess(int status, string body)
        {
            using (var transport = new OrderGroupTransport(status, body))
            {
                Assert.Null(transport.Manager.GetOrderGroups(ListingRequest(), out var error));
                Assert.Null(error);
                AssertGroupRequest(transport, ListingPath);
            }
        }

        [Fact]
        public void GroupListingPreservesStructuredHttpErrors()
        {
            using (var transport = new OrderGroupTransport(406,
                "{\"status\":false,\"code\":406,\"messages\":{\"filters.statuses\":[\"Fixture rejected\"]}}"))
            {
                Assert.Null(transport.Manager.GetOrderGroups(ListingRequest(), out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["filters.statuses"]));
                AssertGroupRequest(transport, ListingPath);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"data\":")]
        public void GroupListingReportsMalformedOrNonObjectResponses(string body)
        {
            using (var transport = new OrderGroupTransport(body: body))
            {
                Assert.Null(transport.Manager.GetOrderGroups(ListingRequest(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertGroupRequest(transport, ListingPath);
            }
        }

        [Theory]
        [InlineData("unavailable")]
        [InlineData("canceled")]
        public void GroupListingReportsTransportErrorsAndDisposesTheRequest(string failure)
        {
            using (var transport = new OrderGroupTransport(failure: failure))
            {
                Assert.Null(transport.Manager.GetOrderGroups(ListingRequest(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertGroupRequest(transport, ListingPath);
            }
        }

        private static JObject ListingRequest()
        {
            return new JObject
            {
                ["filters"] = new JObject
                {
                    ["scheduled_for_range"] = new JArray("2040-04-01", "2040-04-30"),
                    ["statuses"] = new JArray(7, 0, 7)
                }
            };
        }

        private static void AssertAssignmentRequest(OrderGroupTransport transport, string apiKey = "fixture-key")
        {
            AssertGroupRequest(transport, AssignmentPath, apiKey);
            var body = JObject.Parse(transport.RequestBody);
            Assert.Equal(2, body.Count);
            Assert.Equal(GroupId, (string)body["group_id"]);
            Assert.Equal(ProfileId, (string)body["optimization_profile_id"]);
        }

        private static void AssertGroupRequest(OrderGroupTransport transport, string path, string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.MediaType);
            Assert.False(transport.RequestStream.CanRead);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey))
                Assert.Empty(query.AllKeys);
            else
            {
                Assert.Single(query.AllKeys);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class OrderGroupTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly int status;
            private readonly string body;
            private readonly string responseMediaType;
            private readonly string failure;
            private HttpResponseMessage response;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string RequestBody { get; private set; }
            internal string MediaType { get; private set; }
            internal Stream RequestStream { get; private set; }

            internal OrderGroupTransport(int status = 200, string body = "{}", string responseMediaType = "application/json",
                string apiKey = "fixture-key", string failure = null)
            {
                this.status = status;
                this.body = body;
                this.responseMediaType = responseMediaType;
                this.failure = failure;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5(apiKey, authority =>
                {
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-order-groups.invalid");
                });
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                MediaType = request.Content.Headers.ContentType?.MediaType;
                RequestBody = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                if (failure == "unavailable") throw new HttpRequestException("Fixture transport failure.");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);

                var content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)));
                content.Headers.ContentType = new MediaTypeHeaderValue(responseMediaType);
                response = new HttpResponseMessage((HttpStatusCode)status) { Content = content };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
