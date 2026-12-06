using System;
using System.Collections;
using System.Collections.Generic;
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
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class SingleAddressGeocodingTests
    {
        private const string Address = "Fixture address";

        [Theory]
        [InlineData(false, 0, 0, "/street_data/")]
        [InlineData(true, 5, 10, "/street_data/5/10/")]
        [InlineData(true, int.MaxValue, 20, "/street_data/2147483647/20/")]
        public void RapidStreetListingRetainsFullOrderedRecords(bool paged, int offset, int limit, string path)
        {
            const string key = "fixture /?&=+# café";
            const string payload = "[{\"zipcode\":\"00601\",\"street_name\":\"Fixture Street\"," +
                "\"extra\":{\"timestamp\":\"2030-01-02T03:04:05Z\",\"id\":9007199254740993,\"flags\":[false,null]}}," +
                "{\"zipcode\":\"00601\",\"street_name\":\"Fixture Street\"},null]";
            using (var transport = new GeocodingTransport(payload, apiKey: key))
            {
                string error;
                var result = paged
                    ? transport.Manager.GetRapidStreets(offset, limit, out error)
                    : transport.Manager.GetRapidStreets(out error);

                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.Equal(JTokenType.String, result[0]["extra"]["timestamp"].Type);
                Assert.Equal(9007199254740993L, (long) result[0]["extra"]["id"]);
                Assert.Equal(JTokenType.Null, result[2].Type);
                AssertRapidStreetGet(transport, path, key);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData(0, 5)]
        [InlineData(-1, 5)]
        [InlineData(1, 0)]
        [InlineData(1, -1)]
        public void RapidStreetListingRejectsNonpositiveBoundsBeforeTransport(int offset, int limit)
        {
            using (var transport = new GeocodingTransport("[]"))
            {
                Assert.Null(transport.Manager.GetRapidStreets(offset, limit, out var error));
                Assert.Equal("A positive Rapid Street offset and limit are required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(false, "[]", null, "")]
        [InlineData(true, "[]", null, "")]
        [InlineData(false, "null", null, "")]
        [InlineData(true, "", null, "")]
        [InlineData(false, "{\"private-response\":true}", null, "Rapid Street listing response was not a JSON array.")]
        [InlineData(true, "[{\"private-response\":]}", null, "Rapid Street listing response was not a JSON array.")]
        [InlineData(false, "private-response", "404", "Rapid Street listing request failed.")]
        [InlineData(true, "", "transport", "Rapid Street listing request failed.")]
        public void RapidStreetListingDistinguishesAbsenceAndFailures(bool paged, string payload, string failure,
            string expectedError)
        {
            using (var transport = new GeocodingTransport(payload, failure, apiKey: null))
            {
                string error;
                var result = paged
                    ? transport.Manager.GetRapidStreets(5, 10, out error)
                    : transport.Manager.GetRapidStreets(out error);

                Assert.Equal(expectedError, error);
                if (payload == "[]") Assert.Empty(result);
                else Assert.Null(result);
                AssertRapidStreetGet(transport, paged ? "/street_data/5/10/" : "/street_data/", null);
            }
        }

        [Fact]
        public void RapidStreetHouseLookupReturnsAllRowsAndFields()
        {
            const string payload = "[{\"zipcode\":\"00601\",\"street_name\":\"Café Street 東\"," +
                "\"metadata\":{\"date\":\"2030-01-02T03:04:05Z\",\"id\":9007199254740993," +
                "\"amount\":0.1234567890123456789012345678,\"flags\":[false,null]}}," +
                "{\"zipcode\":\"00601\",\"street_name\":\"Another street\"},null]";
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.GetRapidStreetsByZipcodeAndHouseNumber("00601", "17", out var error);

                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.Equal(JTokenType.String, result[0]["metadata"]["date"].Type);
                Assert.Equal(9007199254740993L, (long)result[0]["metadata"]["id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result[0]["metadata"]["amount"]);
                Assert.Equal(JTokenType.Null, result[2].Type);
                AssertRapidStreetGet(transport, "/street_data/service/00601/17/");
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("00601", "0017", "00601/0017", "fixture /?&=+# café")]
        [InlineData("00601/other", "17/B ?#%", "00601%2Fother/17%2FB%20%3F%23%25", "%26%3D%23%2F+")]
        [InlineData("00601-0017", " 17 東+ ", "00601-0017/%2017%20%E6%9D%B1%2B%20", null)]
        [InlineData("%2E", "%2E%2E", "%252E/%252E%252E", "")]
        public void RapidStreetHouseLookupEncodesEachSegmentAndOnlyTheKey(string zipCode, string houseNumber,
            string expectedSegments, string apiKey)
        {
            using (var transport = new GeocodingTransport("[]", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.GetRapidStreetsByZipcodeAndHouseNumber(zipCode, houseNumber, out var error));
                Assert.Empty(error);
                AssertRapidStreetGet(transport, "/street_data/service/" + expectedSegments + "/", apiKey);
            }
        }

        [Theory]
        [InlineData("..", "17", "ZIP code")]
        [InlineData("00601", null, "house number")]
        [InlineData("00601", "", "house number")]
        [InlineData("00601", " \t", "house number")]
        [InlineData("00601", ".", "house number")]
        [InlineData("00601", "..", "house number")]
        public void RapidStreetHouseLookupValidatesBothSegmentsBeforeTransport(string zipCode, string houseNumber,
            string field)
        {
            using (var transport = new GeocodingTransport("[]"))
            {
                Assert.Null(transport.Manager.GetRapidStreetsByZipcodeAndHouseNumber(zipCode, houseNumber, out var error));
                Assert.Equal("A Rapid Street " + field + " other than a dot segment is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("[]", null, "")]
        [InlineData("null", null, "")]
        [InlineData("", null, "")]
        [InlineData("{\"message\":\"fixture-private-response\"}", "object",
            "Rapid Street house lookup response was not a JSON array.")]
        [InlineData("[{\"fixture-private-response\":]}", "malformed",
            "Rapid Street house lookup response was not a JSON array.")]
        [InlineData("fixture-private-response", "404", "Rapid Street house lookup request failed.")]
        [InlineData("", "transport", "Rapid Street house lookup request failed.")]
        public void RapidStreetHouseLookupDistinguishesAbsenceAndFailures(string payload, string failure, string expectedError)
        {
            using (var transport = new GeocodingTransport(payload, failure))
            {
                var result = transport.Manager.GetRapidStreetsByZipcodeAndHouseNumber("00601", "17", out var error);

                Assert.Equal(expectedError, error);
                if (payload == "[]") Assert.Empty(result);
                else Assert.Null(result);
                AssertRapidStreetGet(transport, "/street_data/service/00601/17/");
            }
        }

        [Fact]
        public void RapidStreetZipLookupRetainsRowsOrderAndAllFields()
        {
            const string payload = "[{\"zipcode\":\"00601\",\"street_name\":\"Café Street 東\"," +
                "\"metadata\":{\"timestamp\":\"2030-01-02T03:04:05+02:00\",\"id\":9007199254740993," +
                "\"amount\":0.1234567890123456789012345678,\"values\":[false,null]}}," +
                "{\"street_name\":\"Another street\",\"zipcode\":\"00601\"},null]";
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.GetRapidStreetsByZipcode("00601", out var error);

                Assert.Equal(string.Empty, error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                Assert.Equal("00601", (string)result[0]["zipcode"]);
                Assert.Equal("Another street", (string)result[1]["street_name"]);
                Assert.Equal(JTokenType.Null, result[2].Type);
                Assert.Equal(JTokenType.String, result[0]["metadata"]["timestamp"].Type);
                Assert.Equal(9007199254740993L, (long)result[0]["metadata"]["id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result[0]["metadata"]["amount"]);
                AssertRapidStreetGet(transport, "/street_data/zipcode/00601/");
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("00601/test ?#", "00601%2Ftest%20%3F%23", "fixture /?&=+# café")]
        [InlineData(" café ", "%20caf%C3%A9%20", "")]
        [InlineData("%2E%2E", "%252E%252E", "%26%3D%23%2F+")]
        [InlineData("00601-0017", "00601-0017", null)]
        public void RapidStreetZipLookupEncodesThePathSegmentAndApiKey(string zipCode, string expectedSegment, string apiKey)
        {
            using (var transport = new GeocodingTransport("[]", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.GetRapidStreetsByZipcode(zipCode, out var error));
                Assert.Equal(string.Empty, error);
                AssertRapidStreetGet(transport, "/street_data/zipcode/" + expectedSegment + "/", apiKey);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData("\r\n")]
        [InlineData(".")]
        [InlineData("..")]
        public void RapidStreetZipLookupRejectsEmptyInputsAndDotSegments(string zipCode)
        {
            using (var transport = new GeocodingTransport("[]"))
            {
                Assert.Null(transport.Manager.GetRapidStreetsByZipcode(zipCode, out var error));
                Assert.Equal("A Rapid Street ZIP code other than a dot segment is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("[]", true)]
        [InlineData("[{}]", true)]
        [InlineData("null", false)]
        [InlineData("", false)]
        [InlineData(" \t\r\n", false)]
        public void RapidStreetZipLookupRetainsEmptyAndNullResponseMeanings(string payload, bool hasArray)
        {
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.GetRapidStreetsByZipcode("00601", out var error);

                Assert.Equal(string.Empty, error);
                if (hasArray) Assert.True(JToken.DeepEquals(Parse(payload), result));
                else Assert.Null(result);
                AssertRapidStreetGet(transport, "/street_data/zipcode/00601/");
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("404", "{\"message\":\"fixture-private-response\"}", false)]
        [InlineData("500", "fixture-private-response", false)]
        [InlineData("transport", "", false)]
        [InlineData("canceled", "", false)]
        [InlineData("malformed", "[{\"fixture-private-response\":]}", true)]
        [InlineData("object", "{\"message\":\"fixture-private-response\"}", true)]
        [InlineData("scalar", "\"fixture-private-response\"", true)]
        public void RapidStreetZipLookupReportsErrorsWithoutRequestOrResponseValues(string failure, string payload, bool parseError)
        {
            using (var transport = new GeocodingTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetRapidStreetsByZipcode("00601", out var error));
                Assert.Equal(parseError ? "Rapid Street ZIP response was not a JSON array." :
                    "Rapid Street ZIP request failed.", error);
                AssertRapidStreetGet(transport, "/street_data/zipcode/00601/");
                if (parseError) Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData(1L, "1", "en-US")]
        [InlineData(9007199254740993L, "9007199254740993", "fr-FR")]
        [InlineData(long.MaxValue, "9223372036854775807", "ar-SA")]
        public void RapidStreetLookupUsesTheFullRecordIdAndKeepsResponseFields(long id, string wireId, string cultureName)
        {
            const string payload = "{\"zipcode\":\"00601\",\"street_name\":\"Café Street 東\"," +
                "\"metadata\":{\"timestamp\":\"2030-01-02T03:04:05+02:00\",\"id\":9007199254740993," +
                "\"amount\":0.1234567890123456789012345678,\"values\":[false,null]}}";
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new GeocodingTransport(payload))
                {
                    var result = transport.Manager.GetRapidStreetAddress(id, out var error);

                    Assert.Equal(string.Empty, error);
                    Assert.True(JToken.DeepEquals(Parse(payload), result));
                    Assert.Equal("00601", (string)result["zipcode"]);
                    Assert.Equal(JTokenType.String, result["metadata"]["timestamp"].Type);
                    Assert.Equal(9007199254740993L, (long)result["metadata"]["id"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["metadata"]["amount"]);
                    AssertRapidStreetRequest(transport, wireId);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previousCulture; }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("")]
        [InlineData(null)]
        public void RapidStreetLookupEncodesOnlyTheConfiguredApiKey(string apiKey)
        {
            using (var transport = new GeocodingTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.GetRapidStreetAddress(5, out var error));
                Assert.Equal(string.Empty, error);
                AssertRapidStreetRequest(transport, "5", apiKey);
            }
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(-1L)]
        [InlineData(long.MinValue)]
        public void RapidStreetLookupRejectsNonpositiveIdsBeforeTransport(long id)
        {
            using (var transport = new GeocodingTransport("{}"))
            {
                Assert.Null(transport.Manager.GetRapidStreetAddress(id, out var error));
                Assert.Equal("A positive Rapid Street record ID is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \r\n\t")]
        [InlineData("{}")]
        public void RapidStreetLookupHandlesEmptyOrNullObjects(string payload)
        {
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.GetRapidStreetAddress(5, out var error);

                Assert.Equal(string.Empty, error);
                if (payload == "{}") Assert.Empty(result.Properties());
                else Assert.Null(result);
                AssertRapidStreetRequest(transport, "5");
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("404", "{\"message\":\"fixture-private-response\"}", false)]
        [InlineData("500", "fixture-private-response", false)]
        [InlineData("transport", "", false)]
        [InlineData("canceled", "", false)]
        [InlineData("malformed", "{\"fixture-private-response\":]", true)]
        [InlineData("array", "[\"fixture-private-response\"]", true)]
        [InlineData("scalar", "\"fixture-private-response\"", true)]
        public void RapidStreetLookupReportsErrorsWithoutQueryOrResponseValues(string failure, string payload, bool parseError)
        {
            using (var transport = new GeocodingTransport(payload, failure))
            {
                Assert.Null(transport.Manager.GetRapidStreetAddress(5, out var error));
                Assert.Equal(parseError ? "Rapid Street record response was not a JSON object." :
                    "Rapid Street record request failed.", error);
                AssertRapidStreetRequest(transport, "5");
                if (parseError) Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("single", "/street_data/5/")]
        [InlineData("all", "/street_data")]
        [InlineData("page", "/street_data/5/10/")]
        [InlineData("zipcode", "/street_data/zipcode/00601/")]
        [InlineData("service", "/street_data/service/00601/17/")]
        public void ExistingRapidStreetOperationsKeepTheirArrayListContracts(string operation, string path)
        {
            const string street = "{\"zipcode\":\"00601\",\"street_name\":\"Fixture street\",\"additional\":true}";
            var payload = operation == "single" ? street : "[" + street + "]";
            using (var transport = new GeocodingTransport(payload))
            {
                var parameters = new GeocodingParameters
                {
                    Pk = operation == "single" ? 5 : 0,
                    Offset = operation == "page" ? 5 : 0,
                    Limit = operation == "page" ? 10 : 0,
                    Zipcode = "00601",
                    Housenumber = "17"
                };
                ArrayList result;
                string error;
                switch (operation)
                {
                    case "zipcode":
                        result = transport.Manager.RapidStreetZipcode(parameters, out error);
                        break;
                    case "service":
                        result = transport.Manager.RapidStreetService(parameters, out error);
                        break;
                    default:
                        result = transport.Manager.RapidStreetData(parameters, out error);
                        break;
                }

                Assert.Equal(string.Empty, error);
                Assert.Equal(1, result.Count);
                var row = Assert.IsType<Dictionary<string, string>>(result[0]);
                Assert.Equal(2, row.Count);
                Assert.Equal("00601", row["zipcode"]);
                Assert.Equal("Fixture street", row["street_name"]);
                AssertCommon(transport, "https://rapid.route4me.com");
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal(path, transport.Uri.AbsolutePath);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void RetainsDetailedRowsCoordinatesAndAdditionalValues(string cultureName)
        {
            const string payload = "[{\"key\":\"fixture-key-field\",\"name\":\"Fixture café 日本語\"," +
                "\"bbox\":[0,-180,90,180],\"lat\":0,\"lng\":-0.1234567890123456789012345678," +
                "\"confidence\":\"fixture-confidence\",\"type\":\"fixture-type\",\"postalCode\":\"00123\"," +
                "\"countryRegion\":\"fixture-country\",\"coordinates\":{\"lat\":0,\"lng\":0}," +
                "\"curbside_coordinates\":{\"lat\":0.125,\"lng\":-0.25},\"rooftop_coordinates\":null," +
                "\"future\":{\"timestamp\":\"2100-01-01T10:15:30+02:00\",\"id\":9007199254740993," +
                "\"values\":[false,0,null,{},[]]}},{\"name\":\"Second fixture\",\"lat\":null,\"lng\":null}]";
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new GeocodingTransport(payload))
                {
                    var result = transport.Manager.GeocodeAddressDetailed(Address, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.Equal(2, result.Count);
                    Assert.True(JToken.DeepEquals(Parse(payload), result));
                    Assert.Equal(-0.1234567890123456789012345678m, (decimal)result[0]["lng"]);
                    Assert.Equal(0, (int)result[0]["lat"]);
                    Assert.Equal("00123", (string)result[0]["postalCode"]);
                    Assert.Equal(9007199254740993L, (long)result[0]["future"]["id"]);
                    Assert.Equal(JTokenType.String, result[0]["future"]["timestamp"].Type);
                    Assert.Equal(JTokenType.Null, result[0]["rooftop_coordinates"].Type);
                    Assert.Equal(JTokenType.Null, result[1]["lat"].Type);
                    AssertRequest(transport, Address);
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("Fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("  Fixture address  ")]
        public void EncodesAddressTextOnceWithoutTrimming(string address)
        {
            using (var transport = new GeocodingTransport("[]"))
            {
                Assert.Empty(transport.Manager.GeocodeAddressDetailed(address, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, address);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("\t")]
        [InlineData("\r\n")]
        public void MissingAddressFailsBeforeTransport(string address)
        {
            using (var transport = new GeocodingTransport("[]"))
            {
                Assert.Null(transport.Manager.GeocodeAddressDetailed(address, out var error));
                Assert.Equal("An address is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheApiKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new GeocodingTransport("[]", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.GeocodeAddressDetailed(Address, out var error));
                Assert.Equal(string.Empty, error);
                AssertRequest(transport, Address, apiKey);
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("[null,{}]")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void KeepsEmptyNullAndRawArrayResponseMeanings(string payload)
        {
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.GeocodeAddressDetailed(Address, out var error);
                Assert.Equal(string.Empty, error);
                if (payload == "null" || string.IsNullOrWhiteSpace(payload)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertRequest(transport, Address);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("400")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("object")]
        [InlineData("scalar")]
        public void FailuresReturnFixedErrorsWithoutQueryOrResponseValues(string failure)
        {
            var payload = failure == "object" ? "{\"name\":\"fixture-private-response\"}" :
                failure == "scalar" ? "\"fixture-private-response\"" : "[{\"fixture-private-response\":]}";
            using (var transport = new GeocodingTransport(payload, failure: failure))
            {
                Assert.Null(transport.Manager.GeocodeAddressDetailed(Address, out var error));
                var parseFailure = failure == "malformed" || failure == "object" || failure == "scalar";
                Assert.Equal(parseFailure ? "Single-address geocoding response was not a JSON array." :
                    "Single-address geocoding request failed.", error);
                Assert.DoesNotContain(Address, error);
                Assert.DoesNotContain("fixture-key", error);
                Assert.DoesNotContain("fixture-private-response", error);
                AssertRequest(transport, Address);
                if (parseFailure) Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("xml", "<results />")]
        [InlineData("json", "{\"results\":[]}")]
        public void ExistingGeocodingKeepsItsPluralQueryAndTextResponse(string format, string payload)
        {
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.Geocoding(new GeocodingParameters
                {
                    Addresses = Address,
                    ExportFormat = format
                }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(payload, result);
                AssertCommon(transport);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/api/geocoder.php", transport.Uri.AbsolutePath);
                Assert.False(transport.HasContent);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal(Address, query["addresses"]);
                Assert.Equal(format, query["format"]);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Null(query["detailed"]);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingBatchGeocodingKeepsItsPostAndFormBody()
        {
            const string payload = "{\"results\":[]}";
            using (var transport = new GeocodingTransport(payload))
            {
                var result = transport.Manager.BatchGeocoding(new GeocodingParameters
                {
                    Addresses = Address,
                    ExportFormat = "json"
                }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.Equal(payload, result);
                AssertCommon(transport);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal("/api/geocoder.php", transport.Uri.AbsolutePath);
                Assert.Equal("application/x-www-form-urlencoded", transport.MediaType);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(1, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                var body = HttpUtility.ParseQueryString(transport.Body);
                Assert.Equal(2, body.Count);
                Assert.Equal(Address, body["addresses"]);
                Assert.Equal("json", body["strExportFormat"]);
            }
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

        private static void AssertRequest(GeocodingTransport transport, string address, string apiKey = "fixture-key")
        {
            AssertCommon(transport);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/api/address.php", transport.Uri.AbsolutePath);
            Assert.False(transport.HasContent);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 3 : 4, query.Count);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? null : apiKey, query["api_key"]);
            if (!string.IsNullOrEmpty(apiKey)) Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            Assert.Equal(new[] { address }, query.GetValues("address"));
            Assert.Equal(new[] { "json" }, query.GetValues("format"));
            Assert.Equal(new[] { "true" }, query.GetValues("detailed"));
            Assert.Null(query["addresses"]);
            Assert.Null(query["strExportFormat"]);
        }

        private static void AssertRapidStreetRequest(GeocodingTransport transport, string wireId, string apiKey = "fixture-key")
        {
            AssertRapidStreetGet(transport, "/street_data/" + wireId + "/", apiKey);
        }

        private static void AssertRapidStreetGet(GeocodingTransport transport, string expectedPath, string apiKey = "fixture-key")
        {
            AssertCommon(transport, "https://rapid.route4me.com");
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(expectedPath, transport.Uri.AbsolutePath);
            Assert.False(transport.HasContent);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
            else
            {
                Assert.Single(query.AllKeys);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private static void AssertCommon(GeocodingTransport transport, string authority = "https://api.route4me.com")
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(authority, transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
        }

        private sealed class GeocodingTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManager Manager;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Accept;
            internal bool HasContent;
            internal string MediaType;
            internal string Body;
            internal TrackingStream ResponseStream;

            internal GeocodingTransport(string payload, string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManager(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-single-address-geocoding.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                HasContent = request.Content != null;
                if (HasContent)
                {
                    MediaType = request.Content.Headers.ContentType?.MediaType;
                    Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
                if (failure == "transport")
                    throw new HttpRequestException("fixture-key Fixture address fixture-private-response");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                var status = int.TryParse(failure, out var code) ? (HttpStatusCode)code : HttpStatusCode.OK;
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly GeocodingTransport owner;
                internal FakeHandler(GeocodingTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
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
