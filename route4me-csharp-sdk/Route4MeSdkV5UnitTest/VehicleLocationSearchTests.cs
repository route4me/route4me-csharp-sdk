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
    public class VehicleLocationSearchTests
    {
        private const string VehicleId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void PreservesNestedRowsAndCallerParametersAcrossCultures(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                const string payload = @"[{
                    'vehicle':{'vehicle_id':'0123456789ABCDEF0123456789ABCDEF','vehicle_alias':'Café 東',
                        'member_id':9007199254740993,'root_member_id':9007199254740994,'is_deleted':false,
                        'timestamp_added':4102444800,'vehicle_model_year':null,'purchased_new':false,
                        'license_start_date':'2026-12-04T00:00:00.000Z','license_end_date':null,
                        'vehicle_tags':[{'tag':'Delivery'}],'status':'future-status',
                        'metadata':[{'key':'extra','value':'2026-12-04T10:15:30+02:00'}],
                        'metadata_numeric':[{'key':'ratio','value':0.1234567890123456789012345678}]},
                    'vehicleLocation':{'lat':37.7749,'lng':-122.4194},'distance':12.5,
                    'future':{'values':[false,0,null,[],{}]}
                }]";
                var ids = new[] { VehicleId, VehicleId.ToLowerInvariant(), VehicleId };
                var parameters = new VehicleSearchParameters { VehicleIDs = ids, Latitude = 40.777213, Longitude = -73.9669 };
                parameters.ParametersCollection.Add("unused", "preserved");
                using (var transport = new SearchTransport(payload))
                {
                    var rows = transport.Manager.SearchVehiclesByLocation(parameters, out var error);
                    Assert.Null(error);
                    transport.AssertRequest();
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.Equal(3, body.Count);
                    Assert.Equal(ids, body["vehicle_ids"].ToObject<string[]>());
                    Assert.Equal(40.777213, (double)body["lat"]);
                    Assert.Equal(-73.9669, (double)body["lng"]);
                    Assert.Same(ids, parameters.VehicleIDs);
                    Assert.Equal(new[] { VehicleId, VehicleId.ToLowerInvariant(), VehicleId }, ids);
                    Assert.Equal(40.777213, parameters.Latitude);
                    Assert.Equal(-73.9669, parameters.Longitude);
                    Assert.Equal("preserved", parameters.ParametersCollection["unused"]);
                    var row = Assert.Single(rows);
                    Assert.True(JToken.DeepEquals(ParseJson(payload)[0], row));
                    Assert.Equal(9007199254740993L, (long)row["vehicle"]["member_id"]);
                    Assert.Equal(4102444800L, (long)row["vehicle"]["timestamp_added"]);
                    Assert.Equal(JTokenType.Null, row["vehicle"]["vehicle_model_year"].Type);
                    Assert.Equal(JTokenType.String, row["vehicle"]["license_start_date"].Type);
                    Assert.False((bool)row["vehicle"]["is_deleted"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)row["vehicle"]["metadata_numeric"][0]["value"]);
                    Assert.Equal(-122.4194m, (decimal)row["vehicleLocation"]["lng"]);
                    Assert.Equal(12.5m, (decimal)row["distance"]);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(0d, 0d)]
        [InlineData(90d, -180d)]
        [InlineData(-90d, 180d)]
        public void SendsNumericCoordinatesIncludingZero(double latitude, double longitude)
        {
            using (var transport = new SearchTransport("[]"))
            {
                var parameters = ValidParameters();
                parameters.Latitude = latitude;
                parameters.Longitude = longitude;
                Assert.Empty(transport.Manager.SearchVehiclesByLocation(parameters, out var error));
                Assert.Null(error);
                transport.AssertRequest();
                var body = (JObject)ParseJson(transport.Body);
                Assert.Equal(3, body.Count);
                Assert.True(body["lat"].Type == JTokenType.Float || body["lat"].Type == JTokenType.Integer);
                Assert.True(body["lng"].Type == JTokenType.Float || body["lng"].Type == JTokenType.Integer);
                Assert.Equal(latitude, (double)body["lat"]);
                Assert.Equal(longitude, (double)body["lng"]);
            }
        }

        [Fact]
        public void EmptyIdsRemainAnExplicitArrayForApiValidation()
        {
            using (var transport = new SearchTransport("[]"))
            {
                var parameters = ValidParameters();
                parameters.VehicleIDs = Array.Empty<string>();
                Assert.Empty(transport.Manager.SearchVehiclesByLocation(parameters, out var error));
                Assert.Null(error);
                Assert.Empty(Assert.IsType<JArray>(ParseJson(transport.Body)["vehicle_ids"]));
                transport.AssertRequest();
            }
        }

        [Theory]
        [InlineData("parameters")]
        [InlineData("ids")]
        [InlineData("latitude")]
        [InlineData("longitude")]
        public void MissingRequiredValuesFailBeforeTransport(string missing)
        {
            var parameters = ValidParameters();
            if (missing == "parameters") parameters = null;
            if (missing == "ids") parameters.VehicleIDs = null;
            if (missing == "latitude") parameters.Latitude = null;
            if (missing == "longitude") parameters.Longitude = null;
            using (var transport = new SearchTransport("[]"))
            {
                Assert.Null(transport.Manager.SearchVehiclesByLocation(parameters, out var error));
                Assert.False(error.Status);
                Assert.Contains("required", Assert.Single(error.Messages["Error"]));
                transport.AssertNotUsed();
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("0123456789ABCDEF0123456789ABCDE")]
        [InlineData("0123456789ABCDEF0123456789ABCDEG")]
        [InlineData("01234567-89ab-cdef-0123-456789abcdef")]
        [InlineData("0123456789ABCDEF0123456789AB/..?#")]
        public void InvalidVehicleIdsFailBeforeTransport(string id)
        {
            var parameters = ValidParameters();
            parameters.VehicleIDs = new[] { VehicleId, id };
            using (var transport = new SearchTransport("[]"))
            {
                Assert.Null(transport.Manager.SearchVehiclesByLocation(parameters, out var error));
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal", Assert.Single(error.Messages["Error"]));
                transport.AssertNotUsed();
            }
        }

        [Theory]
        [InlineData(double.NaN, 0d)]
        [InlineData(double.PositiveInfinity, 0d)]
        [InlineData(double.NegativeInfinity, 0d)]
        [InlineData(0d, double.NaN)]
        [InlineData(0d, double.PositiveInfinity)]
        [InlineData(0d, double.NegativeInfinity)]
        public void NonFiniteCoordinatesFailBeforeTransport(double latitude, double longitude)
        {
            var parameters = ValidParameters();
            parameters.Latitude = latitude;
            parameters.Longitude = longitude;
            using (var transport = new SearchTransport("[]"))
            {
                Assert.Null(transport.Manager.SearchVehiclesByLocation(parameters, out var error));
                Assert.False(error.Status);
                Assert.Contains("finite numbers", Assert.Single(error.Messages["Error"]));
                transport.AssertNotUsed();
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData("[null,{}]")]
        public void EmptyAndNullResponsesRetainTheirMeaning(string payload)
        {
            using (var transport = new SearchTransport(payload))
            {
                var rows = transport.Manager.SearchVehiclesByLocation(ValidParameters(), out var error);
                Assert.Null(error);
                if (payload == "[]") Assert.Empty(rows);
                else if (payload == "[null,{}]")
                {
                    Assert.Equal(2, rows.Length);
                    Assert.Null(rows[0]);
                    Assert.Empty(rows[1]);
                }
                else Assert.Null(rows);
                transport.AssertRequest();
            }
        }

        [Theory]
        [InlineData("validation")]
        [InlineData("raw-validation")]
        [InlineData("server")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("object")]
        [InlineData("scalar-row")]
        public void FailuresKeepTheExistingErrorConventions(string failure)
        {
            var payload = failure == "validation" || failure == "raw-validation"
                ? "{\"status\":false,\"code\":406,\"messages\":{\"vehicle_ids\":[\"Fixture rejected\"]}}"
                : failure == "server" ? "Fixture server failed"
                    : failure == "object" ? "{}" : failure == "scalar-row" ? "[42]" : "[";
            using (var transport = new SearchTransport(payload, failure))
            {
                Assert.Null(transport.Manager.SearchVehiclesByLocation(ValidParameters(), out var error));
                Assert.False(error.Status);
                if (failure == "validation")
                {
                    Assert.Equal(406, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["vehicle_ids"]));
                }
                else if (failure == "raw-validation" || failure == "server")
                    Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    var message = Assert.Single(error.Messages["Error"]);
                    Assert.False(string.IsNullOrEmpty(message));
                    if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                }
                transport.AssertRequest();
            }
        }

        [Fact]
        public void ExistingObsoleteSearchKeepsItsFlatVehicleContract()
        {
            using (var transport = new SearchTransport("[{\"vehicle_id\":\"" + VehicleId + "\",\"vehicle_alias\":\"Legacy\"}]"))
            {
#pragma warning disable CS0618
                var vehicles = transport.Manager.SearchVehicles(ValidParameters(), out var error);
#pragma warning restore CS0618
                Assert.Null(error);
                Assert.Equal(VehicleId, Assert.Single(vehicles).VehicleId);
                Assert.Equal("Legacy", vehicles[0].VehicleAlias);
                transport.AssertRequest(charset: null);
                var body = (JObject)ParseJson(transport.Body);
                Assert.Equal(new[] { VehicleId }, body["vehicle_ids"].ToObject<string[]>());
                Assert.Equal(40.777213, (double)body["lat"]);
                Assert.Equal(-73.9669, (double)body["lng"]);
            }
        }

        private static VehicleSearchParameters ValidParameters() => new VehicleSearchParameters
        {
            VehicleIDs = new[] { VehicleId }, Latitude = 40.777213, Longitude = -73.9669
        };

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal
            }) return JToken.ReadFrom(reader);
        }

        private sealed class SearchTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            private string authority;
            private Uri uri;
            private HttpMethod method;
            private string mediaType;
            private string charset;
            private int acquireCount;
            private int requestCount;
            internal string Body;
            internal Route4MeManagerV5 Manager { get; }

            internal SearchTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5("fixture-key", Acquire);
            }

            private HttpClientHolder Acquire(string requestAuthority)
            {
                acquireCount++;
                authority = requestAuthority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(requestAuthority) };
                return new HttpClientHolder(client, "offline-vehicle-location-search.invalid");
            }

            internal void AssertNotUsed()
            {
                Assert.Equal(0, acquireCount);
                Assert.Equal(0, requestCount);
            }

            internal void AssertRequest(string charset = "utf-8")
            {
                Assert.Equal(1, acquireCount);
                Assert.Equal(1, requestCount);
                Assert.Equal("https://wh.route4me.com", authority);
                Assert.Equal(HttpMethod.Post, method);
                Assert.Equal("/modules/api/v5.0/vehicles/search", uri.AbsolutePath);
                Assert.Equal(string.Empty, uri.Fragment);
                var query = HttpUtility.ParseQueryString(uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("application/json", mediaType);
                Assert.Equal(charset, this.charset);
                Assert.NotNull(Body);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                requestCount++;
                method = request.Method;
                uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                mediaType = request.Content.Headers.ContentType?.MediaType;
                charset = request.Content.Headers.ContentType?.CharSet;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(failure == "validation" || failure == "raw-validation"
                    ? HttpStatusCode.NotAcceptable : failure == "server" ? HttpStatusCode.InternalServerError : HttpStatusCode.OK)
                {
                    Content = failure == "raw-validation" || failure == "server" ? (HttpContent)new StringContent(payload) :
                        new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { response?.Dispose(); client?.Dispose(); }
                base.Dispose(disposing);
            }
        }
    }
}
