using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class TemporaryGroupCleanupTests
    {
        [Theory]
        [InlineData("{\"results\":[]}", false)]
        [InlineData("{\"results\":null}", false)]
        [InlineData("{}", false)]
        [InlineData("{\"results\":[[\"not-an-id\"]]}", false)]
        [InlineData("{\"results\":[[101],[202]]}", true)]
        public void RemovesOwnedGroupAfterEmptyOrSuccessfulSearch(string searchBody, bool hasIds)
        {
            var handler = new GroupHandler(searchBody);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetAddressBookContactsByCustomField("region", new[] { "west" }, out var error);
                if (hasIds) Assert.Equal(new long[] { 101, 202 }, result);
                else Assert.Null(result);
                Assert.Equal(string.Empty, error);
                AssertOwnedGroupLifecycle(handler);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SearchErrorsSurviveCleanup(bool cleanupFails)
        {
            var handler = new GroupHandler("{}") { SearchFails = true, CleanupFails = cleanupFails };
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetAddressBookContactsByCustomField("region", new[] { "west" }, out var error);
                Assert.Null(result);
                Assert.Equal("fixture search failure", error);
                AssertOwnedGroupLifecycle(handler);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CleanupErrorsAreReportedWhenSearchSucceeded(bool empty)
        {
            var handler = new GroupHandler(empty ? "{\"results\":[]}" : "{\"results\":[[101],[202]]}")
            {
                CleanupFails = true
            };
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetAddressBookContactsByCustomField("region", new[] { "west" }, out var error);
                if (empty) Assert.Null(result);
                else Assert.Equal(new long[] { 101, 202 }, result);
                Assert.Equal("fixture cleanup failure", error);
                AssertOwnedGroupLifecycle(handler);
            }
        }

        [Fact]
        public void RemovesOwnedGroupWhenResultProcessingThrows()
        {
            var handler = new GroupHandler("{\"results\":[[]]}");
            using (var client = CreateClient(handler))
            {
                var manager = CreateManager(client);
                Assert.Throws<IndexOutOfRangeException>(() =>
                    manager.GetAddressBookContactsByCustomField("region", new[] { "west" }, out _));
                AssertOwnedGroupLifecycle(handler);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("null")]
        [InlineData("missing-id")]
        [InlineData("empty-id")]
        public void DoesNotSearchOrDeleteWithoutACreatedGroupId(string creationOutcome)
        {
            var handler = new GroupHandler("{}") { CreationOutcome = creationOutcome };
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetAddressBookContactsByCustomField("region", new[] { "west" }, out var error);
                Assert.Null(result);
                if (creationOutcome != "null") Assert.False(string.IsNullOrWhiteSpace(error));
                var request = Assert.Single(handler.Requests);
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal(GroupHandler.GroupPath, request.Path);
                Assert.Empty(handler.DeletedIds);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void InvalidFiltersDoNotCreateOrRemoveGroups(bool missingName)
        {
            var handler = new GroupHandler("{}");
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetAddressBookContactsByCustomField(missingName ? "" : "region",
                    missingName ? new[] { "west" } : new string[0], out var error);
                Assert.Null(result);
                Assert.Equal("Empty custom field value(s)", error);
                Assert.Empty(handler.Requests);
            }
        }

        [Fact]
        public void EachInvocationRemovesOnlyItsNewGroup()
        {
            var handler = new GroupHandler("{\"results\":[]}");
            using (var client = CreateClient(handler))
            {
                var manager = CreateManager(client);
                manager.GetAddressBookContactsByCustomField("region", new[] { "west" }, out _);
                manager.GetAddressBookContactsByCustomField("region", new[] { "east" }, out _);
                Assert.Equal(new[] { "owned-group-1", "owned-group-2" }, handler.CreatedIds);
                Assert.Equal(handler.CreatedIds, handler.DeletedIds);
                Assert.Equal(6, handler.Requests.Count);
            }
        }

        private static void AssertOwnedGroupLifecycle(GroupHandler handler)
        {
            Assert.Equal(3, handler.Requests.Count);
            Assert.Equal(new[] { HttpMethod.Post, HttpMethod.Post, HttpMethod.Delete },
                handler.Requests.Select(r => r.Method));
            Assert.Equal(new[] { GroupHandler.GroupPath, GroupHandler.SearchPath, GroupHandler.GroupPath },
                handler.Requests.Select(r => r.Path));
            var createdId = Assert.Single(handler.CreatedIds);
            Assert.Equal(createdId, (string)handler.Requests[1].Body["group_id"]);
            Assert.Equal(createdId, Assert.Single(handler.DeletedIds));
        }

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };
        }

        private static Route4MeManager CreateManager(HttpClient client)
        {
            return new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
        }

        private sealed class RecordedRequest
        {
            internal HttpMethod Method;
            internal string Path;
            internal JObject Body;
        }

        private sealed class GroupHandler : HttpMessageHandler
        {
            internal const string GroupPath = "/api.v4/address_book_group.php";
            internal const string SearchPath = "/api/address_book/get_search_group_addresses.php";
            private readonly string searchBody;
            internal readonly List<RecordedRequest> Requests = new List<RecordedRequest>();
            internal readonly List<string> CreatedIds = new List<string>();
            internal readonly List<string> DeletedIds = new List<string>();
            internal string CreationOutcome = "success";
            internal bool SearchFails;
            internal bool CleanupFails;

            internal GroupHandler(string searchBody) { this.searchBody = searchBody; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var body = request.Content == null ? null :
                    JObject.Parse(await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                Requests.Add(new RecordedRequest { Method = request.Method, Path = request.RequestUri.AbsolutePath, Body = body });
                if (request.RequestUri.AbsolutePath == GroupPath && request.Method == HttpMethod.Post)
                {
                    if (CreationOutcome == "http") return Response("{\"errors\":[\"fixture creation failure\"]}", false);
                    if (CreationOutcome == "null") return Response("null");
                    if (CreationOutcome == "missing-id") return Response("{}");
                    if (CreationOutcome == "empty-id") return Response("{\"group_id\":\" \"}");
                    var id = "owned-group-" + (CreatedIds.Count + 1);
                    CreatedIds.Add(id);
                    return Response("{\"group_id\":\"" + id + "\"}");
                }
                if (request.RequestUri.AbsolutePath == SearchPath && request.Method == HttpMethod.Post)
                    return SearchFails ? Response("{\"errors\":[\"fixture search failure\"]}", false) : Response(searchBody);
                if (request.RequestUri.AbsolutePath == GroupPath && request.Method == HttpMethod.Delete)
                {
                    DeletedIds.Add((string)body["group_id"]);
                    return CleanupFails ? Response("{\"errors\":[\"fixture cleanup failure\"]}", false)
                        : Response("{\"status\":true}");
                }
                throw new InvalidOperationException("Unexpected offline request.");
            }

            private static HttpResponseMessage Response(string body, bool success = true)
            {
                return new HttpResponseMessage(success ? HttpStatusCode.OK : HttpStatusCode.BadRequest)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
                };
            }
        }
    }
}
