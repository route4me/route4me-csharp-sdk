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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DriverReviewPatchTests
    {
        private const string ReviewId = "fixture-review";
        private const string ReviewPath = "/modules/api/v5.0/driver-reviews";
        private const string ResponseJson = "{\"rating_id\":\"fixture-review\",\"tracking_number\":\"fixture-tracking\"," +
            "\"review\":\"Fixture review\",\"rating\":2.5,\"added_at\":\"2100-01-01T10:15:30+02:00\"," +
            "\"future\":{\"id\":9007199254740993,\"amount\":0.1234567890123456789012345678," +
            "\"values\":[false,0,null,{},[]]}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsPublishedJsonAndPreservesCallerOwnershipAndFullResponse(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var changes = (JObject)Parse("{\"tracking_number\":\"fixture-tracking\",\"review\":\"Café 日本語\"," +
                    "\"rating\":2.5,\"future\":{\"flag\":false,\"count\":0,\"missing\":null," +
                    "\"amount\":0.1234567890123456789012345678,\"values\":[false,0,null,{},[]]}}");
                var owner = new JObject { ["changes"] = changes };
                var originalParent = changes.Parent;
                var originalFuture = changes["future"];
                var before = changes.ToString(Formatting.None);
                using (var transport = new PatchTransport(ResponseJson))
                {
                    var result = transport.Manager.PatchDriverReview(ReviewId, changes, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(ResponseJson), result));
                    Assert.Equal(2.5m, (decimal)result["rating"]);
                    Assert.Equal(JTokenType.String, result["added_at"].Type);
                    Assert.Equal(9007199254740993L, (long)result["future"]["id"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                    Assert.Equal(before, transport.Handler.Body);
                    Assert.Same(originalParent, changes.Parent);
                    Assert.Same(changes, owner["changes"]);
                    Assert.Same(originalFuture, changes["future"]);
                    Assert.Equal(before, changes.ToString(Formatting.None));
                    AssertPatchRequest(transport, ReviewId);
                    Assert.False(transport.Handler.RequestStream.CanRead);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Fact]
        public void RejectsNullChangesBeforeTransport()
        {
            using (var transport = new PatchTransport("{}"))
            {
                Assert.Null(transport.Manager.PatchDriverReview(ReviewId, null, out var error));
                Assert.False(error.Status);
                Assert.Contains("changes", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.Handler.RequestCount);
            }
        }

        [Theory]
        [InlineData("42")]
        [InlineData("opaque-review-guid")]
        [InlineData("review /?#+ café 日本語")]
        [InlineData("%2F%3F%23")]
        [InlineData("A\\B:C;D")]
        public void EncodesOpaqueStringIdsAsOneSegment(string ratingId)
        {
            using (var transport = new PatchTransport("{}"))
            {
                Assert.NotNull(transport.Manager.PatchDriverReview(ratingId, new JObject(), out var error));
                Assert.Null(error);
                AssertPatchRequest(transport, ratingId);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotIdsBeforeTransport(string ratingId)
        {
            using (var transport = new PatchTransport("{}"))
            {
                Assert.Null(transport.Manager.PatchDriverReview(ratingId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Contains("review ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.Handler.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"review\":\"Only this field\"}")]
        [InlineData("{\"review\":null}")]
        [InlineData("{\"tracking_number\":\"\",\"rating\":0}")]
        public void PreservesOmittedNullAndEmptyFieldsWithoutInventingRequiredValues(string json)
        {
            using (var transport = new PatchTransport("{}"))
            {
                Assert.NotNull(transport.Manager.PatchDriverReview(ReviewId, (JObject)Parse(json), out var error));
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(json), Parse(transport.Handler.Body)));
                Assert.Null(Parse(transport.Handler.Body)["rating_id"]);
                Assert.Null(Parse(transport.Handler.Body)["added_at"]);
                AssertPatchRequest(transport, ReviewId);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesEmptyAndNullResponseConventions(string json)
        {
            using (var transport = new PatchTransport(json))
            {
                var result = transport.Manager.PatchDriverReview(ReviewId, new JObject(), out var error);
                Assert.Null(error);
                if (json == "null" || string.IsNullOrWhiteSpace(json)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertPatchRequest(transport, ReviewId);
            }
        }

        [Theory]
        [InlineData(403)]
        [InlineData(404)]
        [InlineData(406)]
        [InlineData(500)]
        public void MinimalHttpErrorsKeepTheExistingRawResponseFallback(int status)
        {
            var payload = "{\"status\":false,\"code\":" + status.ToString(CultureInfo.InvariantCulture) + "}";
            using (var transport = new PatchTransport(payload, status))
            {
                Assert.Null(transport.Manager.PatchDriverReview(ReviewId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                AssertPatchRequest(transport, ReviewId);
            }
        }

        [Fact]
        public void StructuredValidationMessagesRemainAvailable()
        {
            using (var transport = new PatchTransport(
                "{\"status\":false,\"code\":406,\"messages\":{\"review\":[\"Fixture rejected\"]}}", 406))
            {
                Assert.Null(transport.Manager.PatchDriverReview(ReviewId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["review"]));
                AssertPatchRequest(transport, ReviewId);
            }
        }

        [Fact]
        public void StringContentErrorsKeepTheirExistingFallback()
        {
            using (var transport = new PatchTransport("Fixture rejected", 500, stringContent: true))
            {
                Assert.Null(transport.Manager.PatchDriverReview(ReviewId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["ErrorMessageContent"]));
                AssertPatchRequest(transport, ReviewId);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportErrorsDisposeTheRequestContent(string failure)
        {
            using (var transport = new PatchTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.PatchDriverReview(ReviewId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertPatchRequest(transport, ReviewId);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData("{\"review\":]")]
        [InlineData("[]")]
        [InlineData("false")]
        public void InvalidResponseJsonKeepsTheExistingErrorShape(string json)
        {
            using (var transport = new PatchTransport(json))
            {
                Assert.Null(transport.Manager.PatchDriverReview(ReviewId, new JObject(), out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertPatchRequest(transport, ReviewId);
                Assert.False(transport.Handler.RequestStream.CanRead);
            }
        }

        [Theory]
        [InlineData(HttpMethodType.Patch, "PATCH", "application/json-patch+json")]
        [InlineData(HttpMethodType.Put, "PUT", "application/json")]
        public void ExistingTypedUpdatesKeepTheirMediaAndBody(HttpMethodType method, string verb, string mediaType)
        {
            using (var transport = new PatchTransport(ResponseJson))
            {
                var result = transport.Manager.UpdateDriverReview(new DriverReview
                {
                    RatingId = ReviewId, Review = "Legacy update", Rating = 2.5
                }, method, out var error);
                Assert.Null(error);
                Assert.Equal(ReviewId, result.RatingId);
                Assert.Equal(2.5, result.Rating);
                AssertCommonRequest(transport);
                Assert.Equal(verb, transport.Handler.Method.Method);
                Assert.Equal(ReviewPath + "/" + ReviewId, transport.Handler.RequestUri.AbsolutePath);
                Assert.Equal(mediaType, transport.Handler.MediaType);
                Assert.Null(transport.Handler.Charset);
                var body = (JObject)Parse(transport.Handler.Body);
                Assert.Equal(5, body.Count);
                Assert.Equal(ReviewId, (string)body["rating_id"]);
                Assert.Equal("Legacy update", (string)body["review"]);
                Assert.Equal(JTokenType.Null, body["tracking_number"].Type);
                Assert.Equal(JTokenType.Null, body["added_at"].Type);
            }
        }

        [Fact]
        public void ExistingTypedCreationKeepsItsJsonPostAndResponse()
        {
            using (var transport = new PatchTransport(ResponseJson))
            {
                var result = transport.Manager.CreateDriverReview(new DriverReview
                {
                    TrackingNumber = "fixture-tracking", Review = "Legacy creation", Rating = 2.5
                }, out var error);
                Assert.Null(error);
                Assert.Equal(ReviewId, result.RatingId);
                Assert.Equal(2.5, result.Rating);
                AssertCommonRequest(transport);
                Assert.Equal(HttpMethod.Post, transport.Handler.Method);
                Assert.Equal(ReviewPath, transport.Handler.RequestUri.AbsolutePath);
                Assert.Equal("application/json", transport.Handler.MediaType);
                Assert.Null(transport.Handler.Charset);
                var body = (JObject)Parse(transport.Handler.Body);
                Assert.Equal(5, body.Count);
                Assert.Equal("fixture-tracking", (string)body["tracking_number"]);
                Assert.Equal(JTokenType.Null, body["rating_id"].Type);
                Assert.Equal(JTokenType.Null, body["added_at"].Type);
            }
        }

        [Fact]
        public void ExistingTypedReadKeepsItsBodylessGet()
        {
            using (var transport = new PatchTransport(ResponseJson))
            {
                var result = transport.Manager.GetDriverReviewById(new DriverReviewParameters { RatingId = ReviewId },
                    out var error);
                Assert.Null(error);
                Assert.Equal(ReviewId, result.RatingId);
                Assert.Equal("fixture-tracking", result.TrackingNumber);
                AssertCommonRequest(transport);
                Assert.Equal(HttpMethod.Get, transport.Handler.Method);
                Assert.Equal(ReviewPath + "/" + ReviewId, transport.Handler.RequestUri.AbsolutePath);
                Assert.Null(transport.Handler.Body);
            }
        }

        private static void AssertPatchRequest(PatchTransport transport, string ratingId)
        {
            AssertCommonRequest(transport);
            Assert.Equal("PATCH", transport.Handler.Method.Method);
            Assert.Equal(ReviewPath + "/" + Uri.EscapeDataString(ratingId), transport.Handler.RequestUri.AbsolutePath);
            Assert.Equal("application/json", transport.Handler.MediaType);
            Assert.Null(transport.Handler.Charset);
        }

        private static void AssertCommonRequest(PatchTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.Handler.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Handler.RequestUri.Fragment);
            Assert.Equal("application/json", transport.Handler.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class PatchTransport : IDisposable
        {
            private readonly HttpClient client;
            internal RecordingHandler Handler { get; }
            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount { get; private set; }
            internal string Authority { get; private set; }
            internal TimeSpan Timeout => client.Timeout;
            internal PatchTransport(string payload, int status = 200, bool stringContent = false, string failure = null)
            {
                Handler = new RecordingHandler(payload, status, stringContent, failure);
                client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", Handler);
                Manager = new Route4MeManagerV5("fixture-key", authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-driver-review-patch.invalid");
                });
            }
            public void Dispose() { Handler.Response?.Dispose(); client.Dispose(); }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool stringContent;
            private readonly string failure;
            internal int RequestCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }
            internal string Charset { get; private set; }
            internal string Accept { get; private set; }
            internal Stream RequestStream { get; private set; }
            internal HttpResponseMessage Response { get; private set; }
            internal RecordingHandler(string payload, int status, bool stringContent, string failure)
            {
                this.payload = payload; this.status = status; this.stringContent = stringContent; this.failure = failure;
            }
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Charset = request.Content.Headers.ContentType?.CharSet;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                Response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = stringContent ? (HttpContent)new StringContent(payload, Encoding.UTF8, "application/json") :
                        new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return Response;
            }
        }
    }
}
