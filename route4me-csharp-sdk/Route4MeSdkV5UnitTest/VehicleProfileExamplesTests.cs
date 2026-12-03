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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleProfileExamplesTests
    {
        private const string ProfilePath = "/modules/api/v5.0/vehicle-profiles";
        private const string Profile = "{\"vehicle_profile_id\":42,\"name\":\"Example profile\"}";

        [Fact]
        public void ListRequestsTheFirstPageAndReturnsProfilesWithPagination()
        {
            const string payload = "{\"current_page\":1,\"data\":[{\"vehicle_profile_id\":42,\"name\":\"Example profile\"}," +
                "{\"vehicle_profile_id\":43,\"name\":\"Second profile\"}],\"last_page\":1,\"per_page\":10,\"total\":2}";
            var handler = new ProfileHandler(payload);
            using (var client = CreateClient(handler))
            {
                var profiles = CreateManager(client).GetVehicleProfiles(CreateListParameters(), out var error);

                Assert.Null(error);
                Assert.Equal(1, profiles.CurrentPage);
                Assert.Equal(1, profiles.LastPage);
                Assert.Equal(10, profiles.PerPage);
                Assert.Equal(2, profiles.Total);
                Assert.Equal(2, profiles.Data.Length);
                Assert.Equal(42, profiles.Data[0].VehicleProfileId);
                Assert.Equal("Example profile", profiles.Data[0].Name);
                Assert.Equal(43, profiles.Data[1].VehicleProfileId);
                Assert.Equal("Second profile", profiles.Data[1].Name);
                AssertListRequest(handler);
            }
        }

        [Theory]
        [InlineData("{\"current_page\":1,\"data\":[],\"per_page\":10,\"total\":0}")]
        [InlineData("{\"data\":null}")]
        [InlineData("null")]
        public void ListHandlesEmptyAndNullResponses(string payload)
        {
            var handler = new ProfileHandler(payload);
            using (var client = CreateClient(handler))
            {
                var profiles = CreateManager(client).GetVehicleProfiles(CreateListParameters(), out var error);

                Assert.Null(error);
                if (payload == "null") Assert.Null(profiles);
                else if (payload.Contains("[]"))
                {
                    Assert.Empty(profiles.Data);
                    Assert.Equal(0, profiles.Total);
                }
                else Assert.Null(profiles.Data);
                AssertListRequest(handler);
            }
        }

        [Fact]
        public void ListReportsAnHttpFailure()
        {
            var handler = new ProfileHandler("{\"status\":false}", HttpStatusCode.NotAcceptable);
            using (var client = CreateClient(handler))
            {
                var profiles = CreateManager(client).GetVehicleProfiles(CreateListParameters(), out var error);

                Assert.Null(profiles);
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("406", Assert.Single(error.Messages["Error"]));
                AssertListRequest(handler);
            }
        }

        [Fact]
        public void CreateSendsTheProfileNameAndReturnsTheNewId()
        {
            var handler = new ProfileHandler(Profile);
            using (var client = CreateClient(handler))
            {
                var profile = CreateManager(client).CreateVehicleProfile(new VehicleProfile { Name = "Example profile" },
                    out var error);

                Assert.Null(error);
                Assert.Equal(42, profile.VehicleProfileId);
                Assert.Equal("Example profile", profile.Name);
                AssertRequest(handler, HttpMethod.Post, ProfilePath);
                Assert.Equal("Example profile", (string)JObject.Parse(handler.Body)["name"]);
            }
        }

        [Fact]
        public void GetReturnsAProfileAtItsId()
        {
            var handler = new ProfileHandler(Profile);
            using (var client = CreateClient(handler))
            {
                var profile = CreateManager(client).GetVehicleProfileById(new VehicleProfileParameters
                {
                    VehicleProfileId = 42
                }, out var error);

                Assert.Null(error);
                Assert.Equal("Example profile", profile.Name);
                AssertRequest(handler, HttpMethod.Get, ProfilePath + "/42");
                Assert.Null(handler.Body);
            }
        }

        [Fact]
        public void DeleteReturnsAConfirmationForTheSuppliedId()
        {
            var handler = new ProfileHandler(Profile);
            using (var client = CreateClient(handler))
            {
                var confirmation = CreateManager(client).DeleteVehicleProfile(new VehicleProfileParameters
                {
                    VehicleProfileId = 42
                }, out var error);

                Assert.Null(error);
                Assert.NotNull(confirmation);
                AssertRequest(handler, HttpMethod.Delete, ProfilePath + "/42");
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnInvalidIdReturnsAnErrorWithoutSendingARequest(bool delete)
        {
            var handler = new ProfileHandler(Profile);
            using (var client = CreateClient(handler))
            {
                var manager = CreateManager(client);
                var parameters = new VehicleProfileParameters { VehicleProfileId = 0 };
                ResultResponse error;
                var result = delete ? manager.DeleteVehicleProfile(parameters, out error)
                    : manager.GetVehicleProfileById(parameters, out error);

                Assert.Null(result);
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages);
                Assert.Null(handler.RequestUri);
            }
        }

        [Fact]
        public void DeleteReportsAnHttpFailure()
        {
            var handler = new ProfileHandler("{\"error\":\"Profile not found\"}", HttpStatusCode.NotFound);
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).DeleteVehicleProfile(
                    new VehicleProfileParameters { VehicleProfileId = 42 }, out var error);

                Assert.Null(result);
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertRequest(handler, HttpMethod.Delete, ProfilePath + "/42");
            }
        }

        [Fact]
        public void AJsonNullDoesNotConfirmDeletion()
        {
            var handler = new ProfileHandler("null");
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).DeleteVehicleProfile(
                    new VehicleProfileParameters { VehicleProfileId = 42 }, out var error);

                Assert.Null(result);
                Assert.Null(error);
            }
        }

        private static VehicleProfileParameters CreateListParameters()
        {
            var parameters = new VehicleProfileParameters { WithPagination = true, Page = 1 };
            parameters.ParametersCollection.Add("per_page", "10");
            return parameters;
        }

        private static void AssertListRequest(ProfileHandler handler)
        {
            AssertRequest(handler, HttpMethod.Get, ProfilePath);
            Assert.Null(handler.Body);
            var query = HttpUtility.ParseQueryString(handler.RequestUri.Query);
            Assert.Equal(4, query.Count);
            Assert.Equal("1", query["with_pagination"]);
            Assert.Equal("1", query["page"]);
            Assert.Equal("10", query["per_page"]);
            Assert.Null(query["perPage"]);
            Assert.Null(query["id"]);
        }

        private static void AssertRequest(ProfileHandler handler, HttpMethod method, string path)
        {
            Assert.Equal(method, handler.Method);
            Assert.Equal(path, handler.RequestUri.AbsolutePath);
            Assert.Equal("fixture", HttpUtility.ParseQueryString(handler.RequestUri.Query)["api_key"]);
        }

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") };
        }

        private static Route4MeManagerV5 CreateManager(HttpClient client)
        {
            return new Route4MeManagerV5("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
        }

        private sealed class ProfileHandler : HttpMessageHandler
        {
            private readonly string json;
            private readonly HttpStatusCode status;

            internal ProfileHandler(string json, HttpStatusCode status = HttpStatusCode.OK)
            {
                this.json = json;
                this.status = status;
            }

            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal string Body { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Method = request.Method;
                RequestUri = request.RequestUri;
                if (request.Content != null)
                    Body = await request.Content.ReadAsStringAsync();

                return new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json)))
                };
            }
        }
    }
}
