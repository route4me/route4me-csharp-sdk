using System;
using System.Globalization;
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
    public class RouteDestinationLabelTests
    {
        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void PreservesContextFieldsAndAdditionalJsonValues(string culture)
        {
            const string payload = "{\"destination_id\":9007199254740993," +
                "\"destination_uuid\":\"A97C3EEE6997A58B70C06E60EA0E5CF9\",\"route_name\":\"East route\"," +
                "\"route_id\":\"B97C3EEE6997A58B70C06E60EA0E5CF9\",\"scheduled_for\":4102444800," +
                "\"destination_address\":\"Fixture address 日本語\",\"sequence_no\":0," +
                "\"assigned_user_driver\":\"Driver name\",\"member_id\":4102444800," +
                "\"assigned_vehicle\":null,\"vehicle_id\":null,\"tracking_number\":\"tracking-123\"," +
                "\"label_code\":\"label_5\",\"path\":\"encoded-path\",\"future_context\":{" +
                "\"observed_at\":\"2026-12-24T17:00:00+02:00\",\"ratio\":0.1234567890123456789012345678," +
                "\"values\":[false,0,null,{\"name\":\"extra\"}]}}";
            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new LabelTransport(payload))
                {
                    var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                    var destination = manager.GetDestinationByLabelCode("label_5", out var error);

                    Assert.Null(error);
                    Assert.Equal(9007199254740993L, (long)destination["destination_id"]);
                    Assert.Equal("A97C3EEE6997A58B70C06E60EA0E5CF9", (string)destination["destination_uuid"]);
                    Assert.Equal("East route", (string)destination["route_name"]);
                    Assert.Equal("B97C3EEE6997A58B70C06E60EA0E5CF9", (string)destination["route_id"]);
                    Assert.Equal(4102444800L, (long)destination["scheduled_for"]);
                    Assert.Equal("Fixture address 日本語", (string)destination["destination_address"]);
                    Assert.Equal(0, (int)destination["sequence_no"]);
                    Assert.Equal("Driver name", (string)destination["assigned_user_driver"]);
                    Assert.Equal(4102444800L, (long)destination["member_id"]);
                    Assert.Equal(JTokenType.Null, destination["assigned_vehicle"].Type);
                    Assert.Equal(JTokenType.Null, destination["vehicle_id"].Type);
                    Assert.Equal("tracking-123", (string)destination["tracking_number"]);
                    Assert.Equal("label_5", (string)destination["label_code"]);
                    Assert.Equal("encoded-path", (string)destination["path"]);
                    var future = Assert.IsType<JObject>(destination["future_context"]);
                    Assert.Equal(JTokenType.String, future["observed_at"].Type);
                    Assert.Equal("2026-12-24T17:00:00+02:00", (string)future["observed_at"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)future["ratio"]);
                    var values = Assert.IsType<JArray>(future["values"]);
                    Assert.False((bool)values[0]);
                    Assert.Equal(0, (int)values[1]);
                    Assert.Equal(JTokenType.Null, values[2].Type);
                    Assert.Equal("extra", (string)values[3]["name"]);
                    Assert.Null(destination["data"]);
                    AssertRequest(transport, "label_5");
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void EncodesLabelAsOneQueryValueWithoutTrimmingIt()
        {
            const string label = " BOX +/=?&api_key=other%#\"日本語 ";
            using (var transport = new LabelTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.NotNull(manager.GetDestinationByLabelCode(label, out var error));
                Assert.Null(error);
                AssertRequest(transport, label);
                Assert.Equal(string.Empty, transport.Uri.Fragment);
                Assert.DoesNotContain("api_key=other", transport.Uri.Query);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("{\"destination_id\":null,\"scheduled_for\":null,\"sequence_no\":null,\"member_id\":null," +
            "\"assigned_user_driver\":null,\"assigned_vehicle\":null,\"vehicle_id\":null,\"path\":null}")]
        public void PreservesEmptyMissingAndNullValues(string payload)
        {
            using (var transport = new LabelTransport(payload))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var destination = manager.GetDestinationByLabelCode("label_5", out var error);
                Assert.Null(error);
                if (payload == "null") Assert.Null(destination);
                else if (payload == "{}") Assert.Empty(destination.Properties());
                else
                {
                    Assert.Equal(8, destination.Count);
                    foreach (var property in destination.Properties()) Assert.Equal(JTokenType.Null, property.Value.Type);
                    Assert.Null(destination["route_name"]);
                }
                AssertRequest(transport, "label_5");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RejectsMissingLabelsBeforeTransport(string label)
        {
            using (var transport = new LabelTransport("{}"))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetDestinationByLabelCode(label, out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                Assert.Contains("label code", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("not-found")]
        [InlineData("validation")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("invalid-json")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void FailuresReturnTheExistingErrorShape(string failure)
        {
            var payload = failure == "invalid-json" ? "{" : failure == "array" ? "[]" :
                failure == "scalar" ? "\"unexpected\"" : "{}";
            using (var transport = new LabelTransport(payload, failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                Assert.Null(manager.GetDestinationByLabelCode("label_5", out var error));
                Assert.NotNull(error);
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "not-found") Assert.Contains("404", message);
                if (failure == "validation") Assert.Contains("406", message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                AssertRequest(transport, "label_5");
            }
        }

        private static void AssertRequest(LabelTransport transport, string label)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("/modules/api/v5.0/route-destinations/sorting", transport.Uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(2, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
            Assert.Equal(label, query["label_code"]);
            Assert.Single(query.GetValues("label_code"));
            Assert.False(transport.HasBody);
        }

        private sealed class LabelTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;
            public int AcquireCount { get; private set; }
            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public bool HasBody { get; private set; }

            public LabelTransport(string payload, string failure = null)
            {
                this.payload = payload;
                this.failure = failure;
            }

            public HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                HasBody = request.Content != null;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = failure == "not-found" ? HttpStatusCode.NotFound :
                    failure == "validation" ? HttpStatusCode.NotAcceptable : HttpStatusCode.OK;
                response = new HttpResponseMessage(status)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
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
    }
}
