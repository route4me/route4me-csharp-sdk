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
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OptimizationPredictionTests
    {
        private const string PredictionJson = "{\"time-prediction\":[" +
            "{\"model\":\"matrix\",\"value\":0,\"unit\":\"seconds\"}," +
            "{\"model\":\"optimization\",\"value\":9007199254740993,\"unit\":\"minutes\"}," +
            "{\"model\":\"direction\",\"value\":null,\"unit\":null}]}";

        [Fact]
        public void PostsExistingOptimizationParametersAndReturnsTypedPredictions()
        {
            using (var transport = new PredictionTransport(PredictionJson))
            {
                var request = NewRequest();
                var addresses = request.Addresses;
                var parameters = request.Parameters;
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var result = manager.GetOptimizationPrediction(request, out var error);

                Assert.Equal(string.Empty, error);
                AssertPredictions(result);
                AssertRequest(transport);
                var body = JObject.Parse(transport.Body);
                var route = body["parameters"];
                Assert.Equal("Prediction \"East\" & west", (string)route["route_name"]);
                Assert.Equal(2, (int)route["parts"]);
                Assert.False((bool)route["rt"]);
                Assert.Equal((int)AlgorithmType.CVRP_TW_SD, (int)route["algorithm_type"]);
                var stops = Assert.IsType<JArray>(body["addresses"]);
                Assert.Equal(2, stops.Count);
                Assert.Equal("Fixture depot", (string)stops[0]["address"]);
                Assert.True((bool)stops[0]["is_depot"]);
                Assert.Equal(38.141598, (double)stops[0]["lat"]);
                Assert.Equal(-85.793846, (double)stops[0]["lng"]);
                Assert.Equal("Fixture stop", (string)stops[1]["address"]);
                Assert.Equal(300, (long)stops[1]["time"]);
                Assert.Same(addresses, request.Addresses);
                Assert.Same(parameters, request.Parameters);
                Assert.False(request.Parameters.RT.Value);
            }
        }

        [Theory]
        [InlineData("{\"time-prediction\":[]}")]
        [InlineData("{\"time-prediction\":null}")]
        [InlineData("{}")]
        [InlineData("null")]
        public void PreservesEmptyMissingAndNullPredictions(string payload)
        {
            using (var transport = new PredictionTransport(payload))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var result = manager.GetOptimizationPrediction(NewRequest(), out var error);

                Assert.Equal(string.Empty, error);
                if (payload == "null") Assert.Null(result);
                else if (payload == "{\"time-prediction\":[]}") Assert.Empty(result.TimePrediction);
                else Assert.Null(result.TimePrediction);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void NullParametersReturnAnErrorBeforeTransport()
        {
            using (var transport = new PredictionTransport(PredictionJson))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                Assert.Null(manager.GetOptimizationPrediction(null, out var error));
                Assert.Equal("Optimization parameters are required.", error);
                Assert.Equal(0, transport.RequestCount);
                Assert.Null(transport.Authority);
            }
        }

        [Theory]
        [InlineData("http")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("invalid-json")]
        [InlineData("invalid-value")]
        public void FailuresUseTheExistingErrorConvention(string failure)
        {
            var payload = failure == "http" ? "{\"errors\":[\"Fixture prediction rejected\"]}"
                : failure == "invalid-json" ? "{"
                : "{\"time-prediction\":[{\"value\":\"not-a-number\"}]}";
            using (var transport = new PredictionTransport(payload, failure))
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                Assert.Null(manager.GetOptimizationPrediction(NewRequest(), out var error));
                Assert.False(string.IsNullOrWhiteSpace(error));
                if (failure == "http") Assert.Equal("Fixture prediction rejected", error);
                if (failure == "transport") Assert.Equal("Fixture transport failed", error);
                AssertRequest(transport);
            }
        }

        [Fact]
        public void PredictionModelsRoundTripThroughBothSdkSerializers()
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(PredictionJson)))
            {
                var result = stream.ReadObject<OptimizationTimePrediction>();
                AssertPredictions(result);
                var defaultJson = R4MeUtils.SerializeObjectToJson(result);
                using (var roundTrip = new MemoryStream(Encoding.UTF8.GetBytes(defaultJson)))
                    AssertPredictions(roundTrip.ReadObject<OptimizationTimePrediction>());
                var newtonsoftJson = R4MeUtils.SerializeObjectToJson(result, true);
                AssertPredictions(R4MeUtils.ReadObjectNew<OptimizationTimePrediction>(newtonsoftJson));
            }
        }

        private static void AssertPredictions(OptimizationTimePrediction result)
        {
            Assert.Equal(3, result.TimePrediction.Count);
            Assert.Equal("matrix", result.TimePrediction[0].Model);
            Assert.Equal(0L, result.TimePrediction[0].Value);
            Assert.Equal("seconds", result.TimePrediction[0].Unit);
            Assert.Equal("optimization", result.TimePrediction[1].Model);
            Assert.Equal(9007199254740993L, result.TimePrediction[1].Value);
            Assert.Equal("minutes", result.TimePrediction[1].Unit);
            Assert.Equal("direction", result.TimePrediction[2].Model);
            Assert.Null(result.TimePrediction[2].Value);
            Assert.Null(result.TimePrediction[2].Unit);
        }

        private static OptimizationParameters NewRequest() => new OptimizationParameters
        {
            Parameters = new RouteParameters
            {
                RouteName = "Prediction \"East\" & west", AlgorithmType = AlgorithmType.CVRP_TW_SD,
                Parts = 2, RT = false
            },
            Addresses = new[]
            {
                new Address { AddressString = "Fixture depot", IsDepot = true, Latitude = 38.141598, Longitude = -85.793846 },
                new Address { AddressString = "Fixture stop", Latitude = 38.202496, Longitude = -85.786514, Time = 300 }
            }
        };

        private static void AssertRequest(PredictionTransport transport)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("/api.v4/predict-optimization-time.php", transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal("application/json", transport.ContentType);
        }

        private sealed class PredictionTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public string Body { get; private set; }
            public string ContentType { get; private set; }

            public PredictionTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                ContentType = request.Content.Headers.ContentType.MediaType;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(failure == "http" ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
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
