using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteCustomDataWriteTests
    {
        private const string RouteId = "B97C3EEE6997A58B70C06E60EA0E5CF9";
        private const string RoutesPath = "/modules/api/v5.0/routes/";

        [Theory]
        [InlineData(RouteId)]
        [InlineData("b97c3eee6997a58b70c06e60ea0e5cf9")]
        public void SendsFlatStringMapToTheExactRoutePathAndKeepsTheCompleteSavedObject(string routeId)
        {
            const string key = "Étiquette /?+";
            const string value = "café \"道\"\\line";
            const string payload = "{\"service_level\":\"standard\",\"purchase_order\":\"PO-42\"," +
                "\"fixture_date\":\"2026-12-06T10:15:30+02:00\",\"additional\":{\"id\":9007199254740993," +
                "\"amount\":0.1234567890123456789012345678,\"values\":[null,false,0]}}";
            var data = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [key] = value,
                ["empty"] = "",
                ["fixture_time"] = "2026-12-06T10:15:30+02:00"
            };
            using (var transport = new CustomDataTransport(payload))
            {
                var saved = transport.Manager.ReplaceRouteCustomData(routeId, data, out var error);

                Assert.Null(error);
                Assert.Equal("standard", (string)saved["service_level"]);
                Assert.Equal("PO-42", (string)saved["purchase_order"]);
                Assert.Equal(JTokenType.String, saved["fixture_date"].Type);
                Assert.Equal(9007199254740993L, (long)saved["additional"]["id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)saved["additional"]["amount"]);
                Assert.Equal(JTokenType.Null, saved["additional"]["values"][0].Type);
                Assert.False((bool)saved["additional"]["values"][1]);
                Assert.Equal(0, (int)saved["additional"]["values"][2]);
                AssertWrite(transport, routeId);
                var body = JObject.Parse(transport.Body);
                Assert.Equal(3, body.Count);
                Assert.Equal(value, (string)body[key]);
                Assert.Equal("", (string)body["empty"]);
                Assert.Contains("\"fixture_time\":\"2026-12-06T10:15:30+02:00\"", transport.Body);
                Assert.Equal(value, data[key]);
            }
        }

        [Fact]
        public void SendsAnExplicitEmptyObjectForClearingTheMap()
        {
            using (var transport = new CustomDataTransport("{}"))
            {
                var saved = transport.Manager.ReplaceRouteCustomData(RouteId,
                    new Dictionary<string, string>(), out var error);

                Assert.Null(error);
                Assert.Empty(saved);
                AssertWrite(transport, RouteId);
                Assert.Equal("{}", transport.Body);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("too-short")]
        [InlineData("B97C3EEE6997A58B70C06E60EA0E5CFX")]
        [InlineData("B97C3EEE-6997-A58B-70C0-6E60EA0E5CF9")]
        public void RejectsInvalidRouteIdsBeforeAcquiringTransport(string routeId)
        {
            using (var transport = new CustomDataTransport("{}"))
            {
                Assert.Null(transport.Manager.ReplaceRouteCustomData(routeId,
                    new Dictionary<string, string>(), out var error));
                Assert.False(error.Status);
                Assert.Contains("32-character hexadecimal route ID", Assert.Single(error.Messages["Error"]));
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RejectsNullMapsAndValuesBeforeAcquiringTransport(bool nullMap)
        {
            using (var transport = new CustomDataTransport("{}"))
            {
                var data = nullMap ? null : new Dictionary<string, string> { ["priority"] = null };
                Assert.Null(transport.Manager.ReplaceRouteCustomData(RouteId, data, out var error));
                Assert.False(error.Status);
                Assert.Contains("customData", Assert.Single(error.Messages["Error"]));
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("")]
        [InlineData(null)]
        public void EncodesTheConfiguredApiKeyOnceAndOmitsMissingKeys(string apiKey)
        {
            using (var transport = new CustomDataTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.ReplaceRouteCustomData(RouteId,
                    new Dictionary<string, string>(), out var error));
                Assert.Null(error);
                AssertWrite(transport, RouteId, apiKey);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void ReturnsNullForAnEmptyOrJsonNullSuccess(string payload)
        {
            using (var transport = new CustomDataTransport(payload))
            {
                Assert.Null(transport.Manager.ReplaceRouteCustomData(RouteId,
                    new Dictionary<string, string>(), out var error));
                Assert.Null(error);
                AssertWrite(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("{broken")]
        [InlineData("[]")]
        public void ReportsInvalidSuccessJson(string payload)
        {
            using (var transport = new CustomDataTransport(payload))
            {
                Assert.Null(transport.Manager.ReplaceRouteCustomData(RouteId,
                    new Dictionary<string, string>(), out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertWrite(transport, RouteId);
            }
        }

        [Fact]
        public void PreservesStructuredHttpErrors()
        {
            using (var transport = new CustomDataTransport(
                "{\"status\":false,\"code\":406,\"messages\":{\"custom_data\":[\"Fixture rejected\"]}}", 406))
            {
                Assert.Null(transport.Manager.ReplaceRouteCustomData(RouteId,
                    new Dictionary<string, string>(), out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["custom_data"]));
                AssertWrite(transport, RouteId);
            }
        }

        [Fact]
        public void LegacyUpdateKeepsItsDestinationPathQueryAndEnvelope()
        {
            using (var transport = new CustomDataTransport("{}", authority: "https://api.route4me.com"))
            {
                var parameters = new RouteParametersQuery { RouteId = RouteId, RouteDestinationId = 7 };
                var data = new Dictionary<string, string> { ["legacy"] = "sample" };
                Assert.NotNull(transport.LegacyManager.UpdateRouteCustomData(parameters, data, out var error));

                Assert.Empty(error);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal(HttpMethod.Put, transport.Method);
                Assert.Equal("/api.v4/address.php", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(RouteId, query["route_id"]);
                Assert.Equal("7", query["route_destination_id"]);
                Assert.Equal("sample", (string)JObject.Parse(transport.Body)["custom_fields"]["legacy"]);
            }
        }

        private static void AssertWrite(CustomDataTransport transport, string routeId, string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Put, transport.Method);
            Assert.Equal(RoutesPath + routeId + "/custom-data", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.MediaType);
            Assert.False(transport.RequestStream.CanRead);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            if (string.IsNullOrEmpty(apiKey))
                Assert.Empty(query.AllKeys);
            else
            {
                Assert.Single(query.AllKeys);
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class CustomDataTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string payload;
            private readonly int status;
            private HttpResponseMessage response;

            internal Route4MeManagerV5 Manager { get; }
            internal Route4MeManager LegacyManager { get; }
            internal int Count { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string Body { get; private set; }
            internal string MediaType { get; private set; }
            internal Stream RequestStream { get; private set; }

            internal CustomDataTransport(string payload, int status = 200, string apiKey = "fixture-key",
                string authority = "https://wh.route4me.com")
            {
                this.payload = payload;
                this.status = status;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                Manager = new Route4MeManagerV5(apiKey, AcquireClient);
                LegacyManager = new Route4MeManager(apiKey, AcquireClient);
            }

            private HttpClientHolder AcquireClient(string authority)
            {
                Authority = authority;
                return new HttpClientHolder(client, "offline-route-custom-data-write.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                MediaType = request.Content.Headers.ContentType?.MediaType;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                response = new HttpResponseMessage((HttpStatusCode)status)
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
                    client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
