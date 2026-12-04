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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DriverReviewListTests
    {
        [Theory]
        [InlineData("{\"prev\":1,\"next\":3}")]
        [InlineData("{\"prev\":\"/previous?page=1\",\"next\":\"/next?page=3\"}")]
        [InlineData("{\"prev\":null,\"next\":null}")]
        public void RetainsCompleteRowsPaginationAndTotals(string links)
        {
            var pagination = (JObject)Parse(links);
            pagination["per_page"] = 10;
            pagination["current_page"] = 2;
            pagination["page"] = 2;
            pagination["path"] = "/fixture/reviews";
            pagination["first"] = "/fixture/reviews?page=1";
            var payload = new JObject
            {
                ["data"] = new JArray(new JObject
                {
                    ["rating_id"] = "fixture-rating",
                    ["tracking_number"] = "fixture-tracking",
                    ["review"] = "Café 日本語",
                    ["rating"] = 2.5m,
                    ["added_at"] = "2100-01-01T12:34:56+02:00",
                    ["future"] = new JObject
                    {
                        ["large"] = 9007199254740993L,
                        ["amount"] = 0.1234567890123456789012345678m,
                        ["values"] = new JArray(false, 0, null, new JObject(), new JArray())
                    }
                }, null),
                ["simple_pagination"] = pagination,
                ["total"] = new JArray(new JObject { ["type"] = 4, ["quantity"] = 9007199254740993L }),
                ["future"] = false
            }.ToString(Formatting.None);
            using (var transport = new ListTransport(payload))
            {
                var result = transport.Manager.ListDriverReviews(null, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.True(JToken.DeepEquals(pagination, result["simple_pagination"]));
                Assert.Equal(2.5m, (decimal)result["data"][0]["rating"]);
                Assert.Equal(JTokenType.String, result["data"][0]["added_at"].Type);
                Assert.Equal(9007199254740993L, (long)result["data"][0]["future"]["large"]);
                Assert.Equal(0.1234567890123456789012345678m,
                    (decimal)result["data"][0]["future"]["amount"]);
                Assert.Equal(9007199254740993L, (long)result["total"][0]["quantity"]);
                Assert.Equal(JTokenType.Null, result["data"][1].Type);
                AssertRequest(transport);
                Assert.True(transport.Handler.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsOnlyTheFourSuppliedControlsWithoutChangingOptions(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var options = new DriverReviewListOptions
                {
                    Page = 9007199254740993L, PerPage = 15,
                    Start = "2026-12-01", End = "end /?&=+# café 日本語"
                };
                using (var transport = new ListTransport("{}"))
                {
                    Assert.NotNull(transport.Manager.ListDriverReviews(options, out var error));
                    Assert.Null(error);
                    AssertRequest(transport);
                    var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
                    Assert.Equal(5, query.Count);
                    Assert.Equal("9007199254740993", query["page"]);
                    Assert.Equal("15", query["per_page"]);
                    Assert.Equal(options.Start, query["start"]);
                    Assert.Equal(options.End, query["end"]);
                    Assert.Equal(9007199254740993L, options.Page);
                    Assert.Equal(15L, options.PerPage);
                    Assert.Equal("2026-12-01", options.Start);
                    Assert.Equal("end /?&=+# café 日本語", options.End);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UnsetOptionsDoNotInventQueryDefaults(bool nullOptions)
        {
            using (var transport = new ListTransport("{}"))
            {
                Assert.NotNull(transport.Manager.ListDriverReviews(
                    nullOptions ? null : new DriverReviewListOptions(), out var error));
                Assert.Null(error);
                AssertRequest(transport);
                Assert.Equal(1, HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query).Count);
            }
        }

        [Theory]
        [InlineData(0L, 0L)]
        [InlineData(long.MinValue, long.MaxValue)]
        public void ExplicitNumbersAndEmptyDatesRemainServerValidated(long page, long perPage)
        {
            using (var transport = new ListTransport("{}"))
            {
                Assert.NotNull(transport.Manager.ListDriverReviews(new DriverReviewListOptions
                {
                    Page = page, PerPage = perPage, Start = string.Empty, End = string.Empty
                }, out var error));
                Assert.Null(error);
                AssertRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
                Assert.Equal(5, query.Count);
                Assert.Equal(page.ToString(CultureInfo.InvariantCulture), query["page"]);
                Assert.Equal(perPage.ToString(CultureInfo.InvariantCulture), query["per_page"]);
                Assert.Equal(string.Empty, query["start"]);
                Assert.Equal(string.Empty, query["end"]);
            }
        }

        [Theory]
        [InlineData("{\"data\":[],\"simple_pagination\":{},\"total\":[]}")]
        [InlineData("{\"data\":null,\"simple_pagination\":null,\"total\":null}")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void KeepsEmptyMissingAndNullResponseValues(string payload)
        {
            using (var transport = new ListTransport(payload))
            {
                var result = transport.Manager.ListDriverReviews(null, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertRequest(transport);
                Assert.True(transport.Handler.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void ErrorsKeepTheExistingGetAndParserConventions(string failure)
        {
            var payload = failure == "malformed" ? "{\"data\":]" :
                failure == "array" ? "[]" : failure == "scalar" ? "false" : "{\"error\":\"fixture rejected\"}";
            using (var transport = new ListTransport(payload, failure))
            {
                Assert.Null(transport.Manager.ListDriverReviews(null, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrWhiteSpace(message));
                if (failure == "404" || failure == "406" || failure == "500")
                    Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void ExistingTypedListKeepsItsQueryAndResponseBehavior()
        {
            const string payload = "{\"data\":[{\"rating_id\":\"fixture-rating\",\"review\":\"Fixture\"," +
                "\"rating\":2.5}],\"simple_pagination\":{\"per_page\":2,\"current_page\":1}," +
                "\"total\":[{\"type\":4,\"quantity\":7}]}";
            using (var transport = new ListTransport(payload))
            {
                var result = transport.Manager.GetDriverReviewList(new DriverReviewParameters
                {
                    Rating = 3, MemberId = 4, Page = 1, PerPage = 2
                }, out var error);
                Assert.Null(error);
                Assert.Equal("fixture-rating", Assert.Single(result.Data).RatingId);
                Assert.Equal(2.5, result.Data[0].Rating);
                Assert.Null(result.SimplePagination);
                Assert.Equal(7, Assert.Single(result.Total).Quantity);
                AssertRequest(transport);
                var query = HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query);
                Assert.Equal(5, query.Count);
                Assert.Equal("3", query["rating"]);
                Assert.Equal("4", query["member_id"]);
                Assert.Equal("1", query["page"]);
                Assert.Equal("2", query["per_page"]);
                Assert.Null(query["member_ids"]);
            }
        }

        private static void AssertRequest(ListTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.Handler.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Handler.Method);
            Assert.Equal("/modules/api/v5.0/driver-reviews", transport.Handler.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Handler.RequestUri.Fragment);
            Assert.False(transport.Handler.HasBody);
            Assert.Equal("application/json", transport.Handler.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Timeout);
            Assert.Equal("fixture-key", HttpUtility.ParseQueryString(transport.Handler.RequestUri.Query)["api_key"]);
        }

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private sealed class ListTransport : IDisposable
        {
            private readonly HttpClient client;
            internal RecordingHandler Handler { get; }
            internal Route4MeManagerV5 Manager { get; }
            internal int AcquireCount { get; private set; }
            internal string Authority { get; private set; }
            internal TimeSpan Timeout => client.Timeout;
            internal ListTransport(string payload, string failure = null)
            {
                Handler = new RecordingHandler(payload, failure);
                client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", Handler);
                Manager = new Route4MeManagerV5("fixture-key", authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-driver-review-list.invalid");
                });
            }
            public void Dispose() { Handler.Response?.Dispose(); client.Dispose(); }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            internal int RequestCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal bool HasBody { get; private set; }
            internal string Accept { get; private set; }
            internal HttpResponseMessage Response { get; private set; }
            internal TrackingStream ResponseStream { get; private set; }
            internal RecordingHandler(string payload, string failure) { this.payload = payload; this.failure = failure; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable :
                    failure == "500" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                Response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return Task.FromResult(Response);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed { get; private set; }
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
