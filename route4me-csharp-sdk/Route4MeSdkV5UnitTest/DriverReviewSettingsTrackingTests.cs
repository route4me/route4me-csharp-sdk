using System;
using System.Globalization;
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
    public class DriverReviewSettingsTrackingTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void ReturnsTheCompleteSettingsObjectWithOriginalValueTypes(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = "{\"data\":{\"question\":\"Fixture feedback\",\"enabled\":false," +
                    "\"extension\":{\"time\":\"2026-12-04T10:15:30+02:00\",\"score\":0.1234567890123456789012345678}}," +
                    "\"metadata\":{\"count\":0,\"next\":null}}";
                using (var transport = new SettingsTransport(payload))
                {
                    var settings = transport.Manager.GetDriverReviewSettingsByTrackingNumber("fixture-track", out var error);

                    Assert.Null(error);
                    Assert.Equal("Fixture feedback", (string)settings["data"]["question"]);
                    Assert.False((bool)settings["data"]["enabled"]);
                    Assert.Equal(JTokenType.String, settings["data"]["extension"]["time"].Type);
                    Assert.Equal("2026-12-04T10:15:30+02:00", (string)settings["data"]["extension"]["time"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)settings["data"]["extension"]["score"]);
                    Assert.Equal(0, (int)settings["metadata"]["count"]);
                    Assert.Equal(JTokenType.Null, settings["metadata"]["next"].Type);
                    AssertTrackingRequest(transport, "fixture-track");
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData("0000180")]
        [InlineData("trace/%?+ &")]
        [InlineData("追跡")]
        [InlineData("0123456789012345678901234567890")]
        public void EncodesTrackingNumbersAsOpaqueQueryValues(string trackingNumber)
        {
            using (var transport = new SettingsTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetDriverReviewSettingsByTrackingNumber(trackingNumber, out var error));
                Assert.Null(error);
                AssertTrackingRequest(transport, trackingNumber);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t ")]
        public void RejectsMissingTrackingNumbersBeforeMakingARequest(string trackingNumber)
        {
            using (var transport = new SettingsTransport("{}"))
            {
                Assert.Null(transport.Manager.GetDriverReviewSettingsByTrackingNumber(trackingNumber, out var error));
                Assert.Contains("tracking number", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        [InlineData("{\"data\":null}")]
        public void DistinguishesEmptyResponsesAndAnExplicitNullDataField(string payload)
        {
            using (var transport = new SettingsTransport(payload))
            {
                var settings = transport.Manager.GetDriverReviewSettingsByTrackingNumber("fixture-track", out var error);

                Assert.Null(error);
                if (payload.StartsWith("{")) Assert.Equal(JTokenType.Null, settings["data"].Type);
                else Assert.Null(settings);
                AssertTrackingRequest(transport, "fixture-track");
            }
        }

        [Theory]
        [InlineData(404, "{}")]
        [InlineData(406, "{}")]
        [InlineData(200, "{\"data\": ]}")]
        [InlineData(200, "[]")]
        [InlineData(0, "{}")]
        public void ReportsHttpTransportAndJsonFailures(int statusCode, string payload)
        {
            using (var transport = new SettingsTransport(payload, statusCode))
            {
                Assert.Null(transport.Manager.GetDriverReviewSettingsByTrackingNumber("fixture-track", out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                AssertTrackingRequest(transport, "fixture-track");
            }
        }

        [Fact]
        public void MemberSettingsKeepTheExistingEndpointAndBareObject()
        {
            using (var transport = new SettingsTransport("{\"question\":\"Member fixture question\",\"version\":2}"))
            {
                var settings = transport.Manager.GetDriverReviewSettingsByMember(out var error);

                Assert.Null(error);
                Assert.Equal("Member fixture question", (string)settings["question"]);
                Assert.Equal(2, (int)settings["version"]);
                Assert.Equal(1, transport.Count);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0/driver-reviews/settings/get-by-member", transport.Uri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static void AssertTrackingRequest(SettingsTransport transport, string trackingNumber)
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("wh.route4me.com", transport.Uri.Host);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("/modules/api/v5.0/driver-reviews/settings/get", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(2, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(trackingNumber, query["tracking_number"]);
        }

        private sealed class SettingsTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int statusCode;
            private readonly HttpClient client;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal bool HasBody { get; private set; }

            internal SettingsTransport(string payload, int statusCode = 200)
            {
                this.payload = payload;
                this.statusCode = statusCode;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline-driver-review-tracking.invalid"));
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                HasBody = request.Content != null;
                if (statusCode == 0) throw new HttpRequestException("Fixture connection failure.");

                var response = new HttpResponseMessage((HttpStatusCode)statusCode)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
