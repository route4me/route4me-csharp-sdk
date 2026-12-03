using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Reflection;
using System.Runtime.Serialization;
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
    public class AddressBarcodeLongitudeTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("de-DE")]
        public void SavesLongitudeAsLngWithoutChangingOtherValuesOrCallerState(string cultureName)
        {
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var barcode = new BarcodeDataRequest
                {
                    Barcode = "package + café & \"lan\":1", ScanType = "QR-code",
                    Latitude = 40.7128, Longitude = -74.006,
                    TimestampDate = 1767225600, TimestampUtc = 9007199254740993,
                    ScannedAt = "2026-01-01T00:00:00Z"
                };
                var parameters = new SaveAddressBarcodesParameters
                {
                    RouteId = "route-fixture", RouteDestinationId = 42, Barcodes = new[] { barcode }
                };
                parameters.ParametersCollection.Add("custom", "value & other=1/+é");
                var originalSerialization = R4MeUtils.SerializeObjectToJson(parameters);
                using (var transport = new BarcodeTransport("{\"status\":true}"))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    Assert.True(manager.SaveAddressBarcodes(parameters, out var error).status);
                    Assert.Null(error);
                    AssertPostRequest(transport, "value & other=1/+é");
                    var body = (JObject)ParseJson(transport.Body);
                    Assert.Equal(3, body.Count);
                    Assert.Equal("route-fixture", body["route_id"].Value<string>());
                    Assert.Equal(42, body["route_destination_id"].Value<int>());
                    var row = (JObject)Assert.Single((JArray)body["barcodes"]);
                    Assert.Equal(7, row.Count);
                    Assert.Null(row["lan"]);
                    Assert.Equal(-74.006, row["lng"].Value<double>());
                    Assert.Equal(40.7128, row["lat"].Value<double>());
                    Assert.Equal(barcode.Barcode, row["barcode"].Value<string>());
                    Assert.Equal("QR-code", row["scan_type"].Value<string>());
                    Assert.Equal(1767225600L, row["timestamp_date"].Value<long>());
                    Assert.Equal(9007199254740993L, row["timestamp_utc"].Value<long>());
                    Assert.Equal(JTokenType.String, row["scanned_at"].Type);
                    Assert.Equal("2026-01-01T00:00:00Z", row["scanned_at"].Value<string>());
                    Assert.Same(barcode, parameters.Barcodes[0]);
                    Assert.Equal(-74.006, barcode.Longitude);
                    Assert.Equal(originalSerialization, R4MeUtils.SerializeObjectToJson(parameters));
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void PublicMetadataAndDirectSerializationKeepTheLegacyName()
        {
            var requestMember = typeof(BarcodeDataRequest).GetProperty(nameof(BarcodeDataRequest.Longitude))
                .GetCustomAttribute<DataMemberAttribute>();
            var responseMember = typeof(BarcodeDataResponse).GetProperty(nameof(BarcodeDataResponse.Longitude))
                .GetCustomAttribute<DataMemberAttribute>();
            Assert.Equal("lan", requestMember.Name);
            Assert.Equal("lan", responseMember.Name);
            Assert.False(requestMember.EmitDefaultValue);
            Assert.False(responseMember.EmitDefaultValue);
            var requestJson = JObject.Parse(R4MeUtils.SerializeObjectToJson(new BarcodeDataRequest { Longitude = -74.006 }));
            var responseJson = JObject.Parse(R4MeUtils.SerializeObjectToJson(new BarcodeDataResponse { Longitude = 12.5 }));
            Assert.Equal(-74.006, requestJson["lan"].Value<double>());
            Assert.Null(requestJson["lng"]);
            Assert.Equal(12.5, responseJson["lan"].Value<double>());
            Assert.Null(responseJson["lng"]);
        }

        [Theory]
        [InlineData("null")]
        [InlineData("empty")]
        [InlineData("null-entry")]
        [InlineData("defaults")]
        public void ExistingAbsentAndDefaultValuesAreNotInvented(string shape)
        {
            var parameters = new SaveAddressBarcodesParameters
            {
                Barcodes = shape == "null" ? null : shape == "empty" ? new BarcodeDataRequest[0] :
                    shape == "null-entry" ? new BarcodeDataRequest[] { null } : new[] { new BarcodeDataRequest() }
            };
            var original = ParseJson(R4MeUtils.SerializeObjectToJson(parameters));
            using (var transport = new BarcodeTransport("{\"status\":true}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.True(manager.SaveAddressBarcodes(parameters, out var error).status);
                Assert.Null(error);
                AssertPostRequest(transport);
                Assert.True(JToken.DeepEquals(original, ParseJson(transport.Body)));
                if (shape == "defaults")
                {
                    var row = JObject.Parse(transport.Body)["barcodes"][0];
                    Assert.Null(row["lan"]);
                    Assert.Null(row["lng"]);
                    Assert.Null(row["lat"]);
                }
            }
        }

        [Fact]
        public void ExistingFallbackDefaultsAndNestedValuesRemainUnchanged()
        {
            var extended = new ExtendedBarcode
            {
                Barcode = "fallback", ScannedAt = "2026-01-01T00:00:00Z",
                Extra = new Dictionary<string, string> { ["lan"] = "nested legacy name", ["date"] = "2026-01-01T00:00:00Z" }
            };
            var parameters = new SaveAddressBarcodesParameters { Barcodes = new BarcodeDataRequest[] { extended } };
            var direct = (JObject)ParseJson(R4MeUtils.SerializeObjectToJson(parameters));
            var directRow = direct["barcodes"][0];
            Assert.Equal(0.0, directRow["lan"].Value<double>());
            using (var transport = new BarcodeTransport("{\"status\":true}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.True(manager.SaveAddressBarcodes(parameters, out var error).status);
                Assert.Null(error);
                AssertPostRequest(transport);
                var sent = (JObject)ParseJson(transport.Body);
                var row = (JObject)sent["barcodes"][0];
                Assert.Null(row["lan"]);
                Assert.Equal(0.0, row["lng"].Value<double>());
                Assert.Equal(0.0, row["lat"].Value<double>());
                Assert.Equal("nested legacy name", row["extra"]["lan"].Value<string>());
                Assert.Equal(JTokenType.String, row["extra"]["date"].Type);
                Assert.Equal("2026-01-01T00:00:00Z", row["scanned_at"].Value<string>());
                row.Property("lng").Replace(new JProperty("lan", row["lng"]));
                Assert.True(JToken.DeepEquals(direct, sent));
                Assert.True(JToken.DeepEquals(direct, ParseJson(R4MeUtils.SerializeObjectToJson(parameters))));
            }
        }

        [Theory]
        [InlineData(7.5)]
        [InlineData(null)]
        public void ACanonicalLongitudeFromADerivedRequestTakesPrecedence(double? longitude)
        {
            var barcode = new CanonicalLongitudeBarcode { Longitude = -74.006, CanonicalLongitude = longitude };
            var parameters = new SaveAddressBarcodesParameters { Barcodes = new BarcodeDataRequest[] { barcode } };
            var original = (JObject)ParseJson(R4MeUtils.SerializeObjectToJson(parameters));
            Assert.Equal(-74.006, original["barcodes"][0]["lan"].Value<double>());
            Assert.NotNull(original["barcodes"][0]["lng"]);
            using (var transport = new BarcodeTransport("{\"status\":true}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.True(manager.SaveAddressBarcodes(parameters, out var error).status);
                Assert.Null(error);
                AssertPostRequest(transport);
                var sent = (JObject)ParseJson(transport.Body);
                var row = sent["barcodes"][0];
                Assert.Null(row["lan"]);
                Assert.True(JToken.DeepEquals(original["barcodes"][0]["lng"], row["lng"]));
                if (longitude.HasValue) Assert.Equal(longitude.Value, row["lng"].Value<double>());
                else Assert.Equal(JTokenType.Null, row["lng"].Type);
                var expected = (JObject)original.DeepClone();
                ((JObject)expected["barcodes"][0]).Property("lan").Remove();
                Assert.True(JToken.DeepEquals(expected, sent));
                Assert.Equal(-74.006, barcode.Longitude);
                Assert.Equal(longitude, barcode.CanonicalLongitude);
                Assert.True(JToken.DeepEquals(original, ParseJson(R4MeUtils.SerializeObjectToJson(parameters))));
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(5000)]
        public void FallbackNumericValuesKeepTheirExactSerializedText(int paddingLength)
        {
            var barcode = new ExtendedBarcode
            {
                Longitude = -74.006,
                Extra = new Dictionary<string, object>
                {
                    ["padding"] = new string('x', paddingLength),
                    ["exact_decimal"] = 0.1234567890123456789012345678m,
                    ["large_double"] = 1e300,
                    ["small_double"] = 1e-300,
                    ["large_integer"] = 9007199254740993L,
                    ["false_value"] = false,
                    ["null_value"] = null
                }
            };
            var parameters = new SaveAddressBarcodesParameters { Barcodes = new BarcodeDataRequest[] { barcode } };
            var original = R4MeUtils.SerializeObjectToJson(parameters);
            Assert.Contains("\"exact_decimal\":0.1234567890123456789012345678", original);
            Assert.Contains("\"lan\":", original);
            using (var transport = new BarcodeTransport("{\"status\":true}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.True(manager.SaveAddressBarcodes(parameters, out var error).status);
                Assert.Null(error);
                AssertPostRequest(transport);
                // Compare the original text: parsing both sides as doubles would hide decimal rounding.
                Assert.Equal(original.Replace("\"lan\":", "\"lng\":"), transport.Body);
                Assert.Equal(original, R4MeUtils.SerializeObjectToJson(parameters));
            }
        }

        [Theory]
        [InlineData(381)]
        [InlineData(5000)]
        public void FallbackLargeIntegersKeepTheirExactSerializedText(int digits)
        {
            var integerText = new string('9', digits);
            var barcode = new ExtendedBarcode
            {
                Longitude = -74.006,
                Extra = BigInteger.Parse(integerText, CultureInfo.InvariantCulture)
            };
            var parameters = new SaveAddressBarcodesParameters { Barcodes = new BarcodeDataRequest[] { barcode } };
            var original = R4MeUtils.SerializeObjectToJson(parameters);
            Assert.Contains("\"extra\":" + integerText, original);
            using (var transport = new BarcodeTransport("{\"status\":true}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.True(manager.SaveAddressBarcodes(parameters, out var error).status);
                Assert.Null(error);
                AssertPostRequest(transport);
                Assert.Equal(original.Replace("\"lan\":", "\"lng\":"), transport.Body);
                Assert.Equal(original, R4MeUtils.SerializeObjectToJson(parameters));
            }
        }

        [Theory]
        [InlineData(65)]
        [InlineData(130)]
        public void FallbackNestedValuesKeepTheExistingSerializationDepth(int depth)
        {
            object extra = new Dictionary<string, object> { ["lan"] = "nested value" };
            for (var index = 0; index < depth; index++)
                extra = new Dictionary<string, object> { ["child"] = extra };
            var barcode = new ExtendedBarcode { Longitude = -74.006, Extra = extra };
            var parameters = new SaveAddressBarcodesParameters { Barcodes = new BarcodeDataRequest[] { barcode } };
            var original = R4MeUtils.SerializeObjectToJson(parameters);
            using (var transport = new BarcodeTransport("{\"status\":true}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.True(manager.SaveAddressBarcodes(parameters, out var error).status);
                Assert.Null(error);
                AssertPostRequest(transport);
                Assert.Equal(original.Replace("\"lan\":-74.006", "\"lng\":-74.006"), transport.Body);
                Assert.Equal(original, R4MeUtils.SerializeObjectToJson(parameters));
            }
        }

        [Theory]
        [InlineData("{\"lan\":1,\"lng\":2}", "{\"lng\":2}")]
        [InlineData("{\"lng\":2,\"lan\":1}", "{\"lng\":2}")]
        [InlineData("{\"lng\":null,\"lan\":1,\"extra\":false}", "{\"lng\":null,\"extra\":false}")]
        [InlineData("{\"lan\":1}", "{\"lng\":1}")]
        [InlineData("{\"\\u006can\":1,\"extra\":{\"lan\":2}}", "{\"lng\":1,\"extra\":{\"lan\":2}}")]
        [InlineData("{\r\n\"extra\":{\"lan\":2},\n\"lan\" \r:1,\"lng\":null}", "{\r\n\"extra\":{\"lan\":2},\"lng\":null}")]
        public void CustomSerializedRowsKeepTheirTextOutsideTheLongitudeProperty(string row, string expectedRow)
        {
            var barcode = new RawBarcode { Json = row };
            var parameters = new SaveAddressBarcodesParameters { Barcodes = new BarcodeDataRequest[] { barcode } };
            var original = R4MeUtils.SerializeObjectToJson(parameters);
            Assert.Contains(row, original);
            using (var transport = new BarcodeTransport("{\"status\":true}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.True(manager.SaveAddressBarcodes(parameters, out var error).status);
                Assert.Null(error);
                AssertPostRequest(transport);
                Assert.Equal(original.Replace(row, expectedRow), transport.Body);
                Assert.Equal(row, barcode.Json);
                Assert.Equal(original, R4MeUtils.SerializeObjectToJson(parameters));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void StatusResponsesKeepTheirExistingMeaning(bool status)
        {
            using (var transport = new BarcodeTransport(status ? "{\"status\":true}" : "{\"status\":false}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var result = manager.SaveAddressBarcodes(new SaveAddressBarcodesParameters(), out var error);
                Assert.Null(error);
                Assert.Equal(status, result.status);
                AssertPostRequest(transport);
            }
        }

        [Fact]
        public void MultipleRowsApplyIndependentEditsWithoutChangingNestedLongitudeNames()
        {
            const string first = "{\"lan\":1,\"barcode\":\"first\"}";
            const string second = "{\"lng\":2,\"lan\":3}";
            const string third = "{\"extra\":{\"lan\":4}}";
            var parameters = new SaveAddressBarcodesParameters
            {
                Barcodes = new BarcodeDataRequest[]
                {
                    new RawBarcode { Json = first }, null,
                    new RawBarcode { Json = second }, new RawBarcode { Json = third }
                }
            };
            var original = R4MeUtils.SerializeObjectToJson(parameters);
            using (var transport = new BarcodeTransport("{\"status\":true}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.True(manager.SaveAddressBarcodes(parameters, out var error).status);
                Assert.Null(error);
                AssertPostRequest(transport);
                Assert.Equal(original.Replace(first, "{\"lng\":1,\"barcode\":\"first\"}")
                    .Replace(second, "{\"lng\":2}"), transport.Body);
                Assert.Equal(original, R4MeUtils.SerializeObjectToJson(parameters));
            }
        }

        [Theory]
        [InlineData(400)]
        [InlineData(500)]
        public void HttpFailuresKeepTheExistingErrorHandling(int status)
        {
            var payload = "{\"status\":false,\"code\":" + status + ",\"messages\":{\"barcodes\":[\"Fixture rejected\"]}}";
            using (var transport = new BarcodeTransport(payload, status: (HttpStatusCode)status, stringContent: status == 500))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.SaveAddressBarcodes(new SaveAddressBarcodesParameters(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                if (status == 500) Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else
                {
                    Assert.Equal(400, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["barcodes"]));
                }
                AssertPostRequest(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresRemainErrorResponses(string failure)
        {
            using (var transport = new BarcodeTransport("{}", failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.SaveAddressBarcodes(new SaveAddressBarcodesParameters(), out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                AssertPostRequest(transport);
            }
        }

        [Fact]
        public void SerializationFailuresRemainErrorResponsesBeforeHttp()
        {
            var barcode = new ExtendedBarcode();
            barcode.Extra = barcode;
            using (var transport = new BarcodeTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.SaveAddressBarcodes(new SaveAddressBarcodesParameters
                {
                    Barcodes = new BarcodeDataRequest[] { barcode }
                }, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.False(string.IsNullOrEmpty(Assert.Single(error.Messages["Error"])));
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [DataContract]
        public sealed class ExtendedBarcode : BarcodeDataRequest
        {
            [DataMember(Name = "extra", EmitDefaultValue = false)]
            public object Extra { get; set; }
        }

        [DataContract]
        public sealed class CanonicalLongitudeBarcode : BarcodeDataRequest
        {
            [DataMember(Name = "lng", EmitDefaultValue = false)]
            public double? CanonicalLongitude { get; set; }
        }

        [DataContract]
        [JsonConverter(typeof(RawBarcodeConverter))]
        public sealed class RawBarcode : BarcodeDataRequest
        {
            public string Json { get; set; }
        }

        public sealed class RawBarcodeConverter : JsonConverter
        {
            public override bool CanConvert(Type objectType) => objectType == typeof(RawBarcode);

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
                => writer.WriteRawValue(((RawBarcode)value).Json);

            public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
                => throw new NotSupportedException();
        }

        private static JToken ParseJson(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                return JToken.ReadFrom(reader);
        }

        private static void AssertPostRequest(BarcodeTransport transport, string custom = null)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal("/modules/api/v5.0/address-barcodes", transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Post, transport.Method);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(custom == null ? 1 : 2, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(custom, query["custom"]);
            Assert.Equal("application/json", transport.ContentType);
            Assert.Null(transport.Charset);
            Assert.NotNull(transport.Body);
        }

        private sealed class BarcodeTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private readonly HttpStatusCode status;
            private readonly bool stringContent;
            private HttpClient client;
            private HttpResponseMessage response;
            internal int RequestCount;
            internal string Authority;
            internal HttpMethod Method;
            internal Uri Uri;
            internal string Body;
            internal string ContentType;
            internal string Charset;

            internal BarcodeTransport(string payload, string failure = null, HttpStatusCode status = HttpStatusCode.OK,
                bool stringContent = false)
            {
                this.payload = payload;
                this.failure = failure;
                this.status = status;
                this.stringContent = stringContent;
            }

            internal HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-barcode-longitude.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                ContentType = request.Content.Headers.ContentType.MediaType;
                Charset = request.Content.Headers.ContentType.CharSet;
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled") return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                response = new HttpResponseMessage(status)
                {
                    Content = stringContent ? (HttpContent)new StringContent(payload)
                        : new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
