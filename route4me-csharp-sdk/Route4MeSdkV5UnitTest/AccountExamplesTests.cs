using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AccountExamplesTests
    {
        private const string ProfilePath = "/modules/api/v5.0/profile-api";
        private const string OwnerPath = "/api.v4/user.php";
        private const string Profile = "{\"member_id\":12,\"root_member_id\":34,\"preferred_units\":\"mi\"}";

        [Fact]
        public void MemberCapabilitiesUsesTheConfiguredMemberKey()
        {
            var handler = new AccountHandler((HttpStatusCode.OK,
                "{\"commercial\":true,\"LicensedModules\":[\"module-example\"]}"));
            using (var client = CreateClient(handler))
            {
                var manager = new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                var result = manager.GetMemberCapabilities("fixture", out var error);

                Assert.Equal(string.Empty, error);
                Assert.True(result.Commercial);
                Assert.Equal("module-example", Assert.Single(result.LicensedModules));
                var uri = Assert.Single(handler.Requests);
                Assert.Equal("/api/member/capabilities.php", uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(uri.Query);
                Assert.Equal("fixture", query["api_key"]);
                Assert.Equal("fixture", query["ApiKey"]);
            }
        }

        [Fact]
        public void AccountProfileReturnsTheOwnerId()
        {
            var handler = new AccountHandler((HttpStatusCode.OK, Profile));
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).GetAccountProfile(out var error);

                Assert.Null(error);
                Assert.Equal(34, result.RootMemberId);
                var uri = Assert.Single(handler.Requests);
                Assert.Equal(ProfilePath, uri.AbsolutePath);
                Assert.Equal("fixture", HttpUtility.ParseQueryString(uri.Query)["api_key"]);
            }
        }

        [Fact]
        public void PreferredUnitReadsTheOwnerRatherThanTheCurrentMember()
        {
            var handler = new AccountHandler((HttpStatusCode.OK, Profile),
                (HttpStatusCode.OK, "{\"member_id\":34,\"preferred_units\":\"km\"}"));
            using (var client = CreateClient(handler))
            {
                Assert.Equal("km", CreateManager(client).GetAccountPreferedUnit(out var error));
                Assert.Null(error);
                Assert.Equal(2, handler.Requests.Count);
                Assert.Equal(ProfilePath, handler.Requests[0].AbsolutePath);
                Assert.Equal(OwnerPath, handler.Requests[1].AbsolutePath);
                Assert.Equal("34", HttpUtility.ParseQueryString(handler.Requests[1].Query)["member_id"]);
            }
        }

        [Fact]
        public void PreferredUnitStopsIfTheProfileRequestFails()
        {
            var handler = new AccountHandler((HttpStatusCode.BadRequest, "{\"message\":\"Profile unavailable\"}"));
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).GetAccountPreferedUnit(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(ProfilePath, Assert.Single(handler.Requests).AbsolutePath);
            }
        }

        [Fact]
        public void PreferredUnitReportsAnOwnerLookupFailure()
        {
            var handler = new AccountHandler((HttpStatusCode.OK, Profile),
                (HttpStatusCode.NotFound, "{\"message\":\"Owner not found\"}"));
            using (var client = CreateClient(handler))
            {
                Assert.Null(CreateManager(client).GetAccountPreferedUnit(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Equal(2, handler.Requests.Count);
                Assert.Equal(OwnerPath, handler.Requests[1].AbsolutePath);
            }
        }

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };
        }

        private static Route4MeManagerV5 CreateManager(HttpClient client)
        {
            return new Route4MeManagerV5("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
        }

        private sealed class AccountHandler : HttpMessageHandler
        {
            private readonly Queue<(HttpStatusCode Status, string Body)> responses;

            internal AccountHandler(params (HttpStatusCode Status, string Body)[] responses)
            {
                this.responses = new Queue<(HttpStatusCode, string)>(responses);
            }

            internal List<Uri> Requests { get; } = new List<Uri>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Null(request.Content);
                Requests.Add(request.RequestUri);
                var response = responses.Dequeue();
                return Task.FromResult(new HttpResponseMessage(response.Status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(response.Body)))
                });
            }
        }
    }
}
