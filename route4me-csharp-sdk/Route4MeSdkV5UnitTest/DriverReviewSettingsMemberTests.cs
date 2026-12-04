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
    public class DriverReviewSettingsMemberTests
    {
        private const string SettingsPath = "/modules/api/v5.0/driver-reviews/settings/get-by-member";

        [Fact]
        public void GetsThePublishedBareSettingsForTheAuthenticatedMember()
        {
            const string payload = "{\"logo_path\":\"default.jpg\",\"question\":\"Do you like my company?\"}";
            using (var transport = new SettingsTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var settings = manager.GetDriverReviewSettingsByMember(out var error);
                Assert.Null(error);
                Assert.Equal("default.jpg", (string)settings["logo_path"]);
                Assert.Equal("Do you like my company?", (string)settings["question"]);
                Assert.Equal(2, settings.Count);
                Assert.Null(settings["data"]);
                AssertRequest(transport, SettingsPath);
            }
        }

        [Fact]
        public void PreservesAdditionalFieldsDatesNullsAndNumericPrecision()
        {
            const string payload = "{\"logo_path\":\"folder/Logo é.png\",\"question\":null," +
                "\"updated_at\":\"2026-12-03T10:15:30+02:00\",\"future\":{" +
                "\"member_id\":9007199254740993,\"weight\":0.1234567890123456789012345678," +
                "\"values\":[false,0,null,[],{},\"unchanged\"]}}";
            using (var transport = new SettingsTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var settings = manager.GetDriverReviewSettingsByMember(out var error);
                Assert.Null(error);
                Assert.Equal(4, settings.Count);
                Assert.Equal("folder/Logo é.png", (string)settings["logo_path"]);
                Assert.Equal(JTokenType.Null, settings["question"].Type);
                Assert.Equal(JTokenType.String, settings["updated_at"].Type);
                Assert.Equal("2026-12-03T10:15:30+02:00", (string)settings["updated_at"]);
                Assert.Equal(9007199254740993L, settings["future"]["member_id"].Value<long>());
                Assert.Equal(0.1234567890123456789012345678m, settings["future"]["weight"].Value<decimal>());
                var values = Assert.IsType<JArray>(settings["future"]["values"]);
                Assert.Equal(6, values.Count);
                Assert.False(values[0].Value<bool>());
                Assert.Equal(0, values[1].Value<int>());
                Assert.Equal(JTokenType.Null, values[2].Type);
                Assert.Empty(Assert.IsType<JArray>(values[3]));
                Assert.Empty(Assert.IsType<JObject>(values[4]));
                Assert.Equal("unchanged", (string)values[5]);
                AssertRequest(transport, SettingsPath);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        public void PreservesEmptyObjectAndNullResponseSemantics(string payload)
        {
            using (var transport = new SettingsTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var settings = manager.GetDriverReviewSettingsByMember(out var error);
                Assert.Null(error);
                if (payload == "{}") Assert.Empty(Assert.IsType<JObject>(settings));
                else Assert.Null(settings);
                AssertRequest(transport, SettingsPath);
            }
        }

        [Theory]
        [InlineData("forbidden", 403)]
        [InlineData("not-found", 404)]
        [InlineData("server-error", 500)]
        [InlineData("transport", 200)]
        [InlineData("canceled", 200)]
        [InlineData("malformed", 200)]
        [InlineData("array", 200)]
        [InlineData("scalar", 200)]
        public void RequestAndParsingFailuresReturnTheExistingErrorShape(string failure, int status)
        {
            var payload = failure == "malformed" ? "{" : failure == "array" ? "[]" : failure == "scalar" ? "42" : "{}";
            using (var transport = new SettingsTransport(payload, failure, (HttpStatusCode)status))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetDriverReviewSettingsByMember(out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (status != 200) Assert.Contains(status.ToString(), message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, SettingsPath);
            }
        }

        [Fact]
        public void ExistingReviewLookupKeepsItsEndpointAndTypedResponse()
        {
            const string ratingId = "0123456789ABCDEF0123456789ABCDEF";
            const string payload = "{\"rating_id\":\"" + ratingId + "\",\"tracking_number\":\"FIXTURE\"," +
                "\"review\":\"Delivered carefully\",\"rating\":4,\"added_at\":\"2026-12-03 10:15:30\"}";
            using (var transport = new SettingsTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var review = manager.GetDriverReviewById(new DriverReviewParameters { RatingId = ratingId }, out var error);
                Assert.Null(error);
                Assert.Equal(ratingId, review.RatingId);
                Assert.Equal("FIXTURE", review.TrackingNumber);
                Assert.Equal("Delivered carefully", review.Review);
                Assert.Equal(4d, review.Rating);
                Assert.Equal("2026-12-03 10:15:30", review.AddedAt);
                AssertRequest(transport, "/modules/api/v5.0/driver-reviews/" + ratingId);
            }
        }

        private static void AssertRequest(SettingsTransport transport, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Null(query["member_id"]);
            Assert.Null(query["tracking_number"]);
            Assert.Null(transport.Body);
        }

        private sealed class SettingsTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly HttpStatusCode status;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;

            internal SettingsTransport(string payload, string failure = null, HttpStatusCode status = HttpStatusCode.OK)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-driver-review-settings.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
