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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaStopDetectionTests
    {
        [Theory]
        [InlineData("{\"trace\":[],\"vehicle_median_int\":0,\"max_distance\":null}")]
        [InlineData("{\"trace\":[[11.25,22.5,130,8],[11.75,22.875,131,9]],\"vehicle_median_int\":5,\"max_distance\":10}")]
        [InlineData("{}")]
        public void SendsTheSuppliedTraceAndSettingsWithoutChanges(string json)
        {
            using (var transport = new DetectionTransport("{\"stops\":[]}"))
            {
                var options = JObject.Parse(json);
                var snapshot = options.DeepClone();
                var result = transport.Manager.DetectStops(options, out var error);

                Assert.Empty(error);
                Assert.Empty(Assert.IsType<JArray>(result["stops"]));
                Assert.True(JToken.DeepEquals(snapshot, options));
                AssertRequest(transport, snapshot);
            }
        }

        [Fact]
        public void KeepsCompletePointsTimingsAndAdditionalFields()
        {
            const string json =
                "{\"stops\":[{\"index\":0,\"point\":[11.25,22.5],\"timestamp\":9007199254740993," +
                "\"timestamp_next\":9007199254741000,\"stop_duration\":7,\"extra\":null}]," +
                "\"additional\":{\"value\":1.234567890123456789,\"at\":\"2026-12-06T10:15:30+02:00\",\"active\":false}}";
            using (var transport = new DetectionTransport(json))
            {
                var options = new JObject { ["trace"] = new JArray() };
                var result = transport.Manager.DetectStops(options, out var error);

                Assert.Empty(error);
                var stop = Assert.Single(Assert.IsType<JArray>(result["stops"]));
                Assert.Equal(0, (int)stop["index"]);
                Assert.Equal(11.25m, (decimal)stop["point"][0]);
                Assert.Equal(22.5m, (decimal)stop["point"][1]);
                Assert.Equal(9007199254740993L, (long)stop["timestamp"]);
                Assert.Equal(9007199254741000L, (long)stop["timestamp_next"]);
                Assert.Equal(7, (int)stop["stop_duration"]);
                Assert.Equal(JTokenType.Null, stop["extra"].Type);
                Assert.Equal(1.234567890123456789m, (decimal)result["additional"]["value"]);
                Assert.Equal(JTokenType.String, result["additional"]["at"].Type);
                Assert.Equal("2026-12-06T10:15:30+02:00", (string)result["additional"]["at"]);
                Assert.False((bool)result["additional"]["active"]);
                AssertRequest(transport, options);
            }
        }

        [Theory]
        [InlineData("fixture%2f+?/&=例")]
        [InlineData("fixture&two")]
        [InlineData("")]
        [InlineData(null)]
        public void PreservesConfiguredApiKeyAsOneQueryValue(string apiKey)
        {
            using (var transport = new DetectionTransport("{}", apiKey: apiKey))
            {
                var options = new JObject();

                Assert.NotNull(transport.Manager.DetectStops(options, out var error));
                Assert.Empty(error);
                AssertRequest(transport, options, apiKey);
            }
        }

        [Fact]
        public void RejectsARequiredBodyBeforeSending()
        {
            using (var transport = new DetectionTransport("{}"))
            {
                Assert.Null(transport.Manager.DetectStops(null, out var error));
                Assert.Contains("options", error);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void PreservesEmptyAndNullResponses(string response)
        {
            using (var transport = new DetectionTransport(response))
            {
                var options = new JObject();

                Assert.Null(transport.Manager.DetectStops(options, out var error));
                Assert.Empty(error);
                AssertRequest(transport, options);
            }
        }

        [Theory]
        [InlineData(400, "{\"detail\":\"fixture-private-response\"}")]
        [InlineData(406, "{}")]
        [InlineData(500, "{}")]
        [InlineData(0, "{}")]
        [InlineData(200, "[]")]
        [InlineData(200, "{\"bad\": ]}")]
        public void ReturnsFixedErrorsWithoutRequestOrResponseValues(int status, string response)
        {
            using (var transport = new DetectionTransport(response, status))
            {
                var options = new JObject();
                Assert.Null(transport.Manager.DetectStops(options, out var error));
                Assert.Contains("detection", error);
                Assert.DoesNotContain("fixture", error);
                AssertRequest(transport, options);
            }
        }

        private static void AssertRequest(DetectionTransport transport, JToken expected, string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https", transport.Uri.Scheme);
            Assert.Equal("oa.route4me.com", transport.Uri.Host);
            Assert.Equal("/api/v1/stops/detect", transport.Uri.AbsolutePath);
            Assert.Equal("application/json", transport.MediaType);
            Assert.True(JToken.DeepEquals(expected, JObject.Parse(transport.Body)));
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey))
            {
                Assert.Equal(0, query.Count);
            }
            else
            {
                Assert.Equal(1, query.Count);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class DetectionTransport : HttpMessageHandler
        {
            private readonly string response;
            private readonly int status;
            private readonly HttpClient client;

            internal Route4MeManager Manager { get; }
            internal int Count { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }

            internal DetectionTransport(string response, int status = 200, string apiKey = "fixture-key")
            {
                this.response = response;
                this.status = status;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://oa.route4me.com") };
                Manager = new Route4MeManager(apiKey,
                    _ => new HttpClientHolder(client, "offline-stop-detection.invalid"));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Method = request.Method;
                Uri = request.RequestUri;
                MediaType = request.Content?.Headers.ContentType?.MediaType;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (status == 0) throw new HttpRequestException("Fixture transport failure.");

                return new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(response)))
                };
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
