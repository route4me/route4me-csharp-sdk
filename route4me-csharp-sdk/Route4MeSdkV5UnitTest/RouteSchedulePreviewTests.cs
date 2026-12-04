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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteSchedulePreviewTests
    {
        private const string RouteId = "11111111111111111111111111111111";
        private const string Start = "2030-01-01";
        private const string End = "2030-01-31";
        private const string RouteSchedulePath = "/modules/api/v5.0/recurring-routes/route-schedules/";
        private const string Payload = "{\"version\":\"1.0\",\"dates\":[" +
            "{\"date\":\"2030-01-01\",\"scheduled\":true,\"created\":false,\"excluded\":false}," +
            "{\"date\":\"2030-01-02\",\"scheduled\":false,\"created\":true,\"excluded\":true}," +
            "{\"date\":null,\"scheduled\":null,\"created\":false,\"excluded\":false," +
            "\"extra\":[null,false,0,[],{}]}]," +
            "\"future\":{\"name\":\"Café 日本語\",\"at\":\"2030-01-01T10:15:30+02:00\"," +
            "\"member_id\":9007199254740993,\"ratio\":0.1234567890123456789012345678}}";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesTheCompletePreviewAndDateFlags(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new PreviewTransport(Payload))
                {
                    var result = transport.Manager.GetRouteSchedulePreview(RouteId, Start, End, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(ParseJson(Payload), result));
                    Assert.Equal("1.0", (string)result["version"]);
                    var dates = (JArray)result["dates"];
                    Assert.Equal(3, dates.Count);
                    Assert.Equal(JTokenType.String, dates[0]["date"].Type);
                    Assert.Equal(Start, (string)dates[0]["date"]);
                    Assert.True((bool)dates[0]["scheduled"]);
                    Assert.False((bool)dates[0]["created"]);
                    Assert.False((bool)dates[0]["excluded"]);
                    Assert.False((bool)dates[1]["scheduled"]);
                    Assert.True((bool)dates[1]["created"]);
                    Assert.True((bool)dates[1]["excluded"]);
                    Assert.Equal(JTokenType.Null, dates[2]["date"].Type);
                    Assert.Equal(JTokenType.Null, dates[2]["scheduled"].Type);
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(9007199254740993L, (long)result["future"]["member_id"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["ratio"]);
                    Assert.Null(result["data"]);
                    AssertRequest(transport, RouteId, Start, End);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData(Start, null)]
        [InlineData(null, End)]
        [InlineData("", "")]
        [InlineData("2030-01-01 +/?&= café", "2030-01-31 #日本語")]
        public void PassesDateArgumentsWithoutReinterpretation(string start, string end)
        {
            using (var transport = new PreviewTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetRouteSchedulePreview(RouteId, start, end, out var error));
                Assert.Null(error);
                AssertRequest(transport, RouteId, start, end);
            }
        }

        [Theory]
        [InlineData("opaque-route-id")]
        [InlineData("route /?#+ café 日本語")]
        public void EncodesTheRouteIdAsOnePathSegment(string routeId)
        {
            using (var transport = new PreviewTransport("{\"dates\":[]}"))
            {
                Assert.NotNull(transport.Manager.GetRouteSchedulePreview(routeId, Start, End, out var error));
                Assert.Null(error);
                AssertRequest(transport, routeId, Start, End);
                Assert.Equal(2, transport.Uri.AbsolutePath.Substring(RouteSchedulePath.Length).Split('/').Length);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentRouteIdsBeforeTransport(string routeId)
        {
            using (var transport = new PreviewTransport("{}"))
            {
                Assert.Null(transport.Manager.GetRouteSchedulePreview(routeId, Start, End, out var error));
                Assert.False(error.Status);
                Assert.Contains("route ID", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{\"dates\":[]}")]
        [InlineData("{\"dates\":null}")]
        [InlineData("{\"dates\":[null]}")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void KeepsEmptyAndNullResponseMeanings(string payload)
        {
            using (var transport = new PreviewTransport(payload))
            {
                var result = transport.Manager.GetRouteSchedulePreview(RouteId, Start, End, out var error);
                Assert.Null(error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                AssertRequest(transport, RouteId, Start, End);
            }
        }

        [Theory]
        [InlineData("404")]
        [InlineData("406")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void FailuresUseExistingGetAndParsingErrors(string failure)
        {
            var payload = failure == "array" ? "[]" : failure == "scalar" ? "42" :
                failure == "malformed" ? "{" : "{\"status\":false,\"messages\":{\"route_id\":[\"Fixture rejected\"]}}";
            using (var transport = new PreviewTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetRouteSchedulePreview(RouteId, Start, End, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "404" || failure == "406") Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failure", message);
                AssertRequest(transport, RouteId, Start, End);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingScheduleLookupsKeepTheirPathsAndDataEnvelopes(bool byScheduleUid)
        {
            const string payload = "{\"data\":[{\"schedule_uid\":\"fixture-schedule\",\"extra\":false}]}";
            using (var transport = new PreviewTransport(payload))
            {
                ResultResponse error;
                var result = byScheduleUid
                    ? transport.Manager.GetSchedule(RouteId, out error)
                    : transport.Manager.GetRouteSchedule(RouteId, out error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(ParseJson(payload), result));
                Assert.Equal(1, transport.AcquireCount);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(byScheduleUid
                    ? "/modules/api/v5.0/recurring-routes/schedules/" + RouteId
                    : RouteSchedulePath + RouteId, transport.Uri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
            }
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertRequest(PreviewTransport transport, string routeId, string start, string end)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            var path = transport.Uri.AbsolutePath;
            Assert.StartsWith(RouteSchedulePath, path);
            Assert.EndsWith("/preview", path);
            Assert.Equal(routeId, Uri.UnescapeDataString(path.Substring(
                RouteSchedulePath.Length, path.Length - RouteSchedulePath.Length - "/preview".Length)));
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1 + (start != null ? 1 : 0) + (end != null ? 1 : 0), query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(start, query["start"]);
            Assert.Equal(end, query["end"]);
        }

        private sealed class PreviewTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager { get; }
            internal string Authority;
            internal int AcquireCount;
            internal int RequestCount;
            internal HttpMethod Method;
            internal Uri Uri;
            internal bool HasBody;
            internal TrackingStream ResponseStream;

            internal PreviewTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            internal HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-route-schedule-preview.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failure");
                if (failure == "canceled") return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(failure == "404" ? HttpStatusCode.NotFound :
                    failure == "406" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK)
                {
                    Content = new StreamContent(ResponseStream)
                };
                return Task.FromResult(response);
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

        private sealed class TrackingStream : MemoryStream
        {
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            internal bool IsDisposed;
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
