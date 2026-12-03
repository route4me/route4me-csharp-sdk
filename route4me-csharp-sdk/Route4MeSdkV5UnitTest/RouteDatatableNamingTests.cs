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
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteDatatableNamingTests
    {
        [Theory]
        [InlineData("fallback", false)]
        [InlineData("historical", false)]
        [InlineData("elasticsearch", false)]
        [InlineData("fallback", true)]
        [InlineData("historical", true)]
        [InlineData("elasticsearch", true)]
        public void DatatableMethodsPreserveEndpointPayloadAndResponse(string operation, bool failure)
        {
            using (var transport = new RecordingTransport(failure))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var parameters = new RouteFilterParameters
                {
                    Query = "Fixture route", Page = 2, PerPage = 25,
                    Directions = false, Notes = true, Timezone = "UTC",
                    OrderBy = new List<string[]> { new[] { "route_id", "asc" } }
                };
                parameters.ParametersCollection.Add("fixture_parameter", "preserved");

                var routes = Invoke(manager, operation, parameters, out var error);

                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://wh.route4me.com", transport.Authority);
                Assert.Equal(operation == "elasticsearch"
                    ? "/modules/api/v5.0/routes/datatable"
                    : "/modules/api/v5.0/routes/fallback/datatable", transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal("application/json", transport.ContentType);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("preserved", query["fixture_parameter"]);
                var expected = JObject.Parse("{\"query\":\"Fixture route\",\"page\":2,\"per_page\":25," +
                    "\"directions\":false,\"notes\":true,\"timezone\":\"UTC\",\"order_by\":[[\"route_id\",\"asc\"]]}");
                var body = JObject.Parse(transport.Body);
                foreach (var property in expected.Properties())
                    Assert.True(JToken.DeepEquals(property.Value, body[property.Name]), transport.Body);
                Assert.Null(body["fixture_parameter"]);

                if (failure)
                {
                    Assert.Null(routes);
                    Assert.NotNull(error);
                    Assert.False(error.Status);
                    Assert.Equal(422, error.Code);
                    Assert.Equal("Fixture filter rejection", Assert.Single(error.Messages["filters"]));
                }
                else
                {
                    Assert.Null(error);
                    Assert.Equal("route-fixture", Assert.Single(routes).RouteID);
                }
            }
        }

        private static DataObjectRoute[] Invoke(Route4MeManagerV5 manager, string operation,
            RouteFilterParameters parameters, out ResultResponse error)
        {
            switch (operation)
            {
                case "fallback": return manager.GetRouteDataTableWithoutElasticSearch(parameters, out error);
                case "historical": return manager.GetRouteDataTableWithElasticSearch(parameters, out error);
                case "elasticsearch": return manager.GetRouteDatatableWithElasticSearch(parameters, out error);
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private sealed class RecordingTransport : HttpMessageHandler
        {
            private readonly bool failure;
            private HttpClient client;
            private HttpResponseMessage response;

            public RecordingTransport(bool failure)
            {
                this.failure = failure;
            }

            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public Uri Uri { get; private set; }
            public HttpMethod Method { get; private set; }
            public string ContentType { get; private set; }
            public string Body { get; private set; }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                ContentType = request.Content.Headers.ContentType.MediaType;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                var responseBody = failure
                    ? "{\"status\":false,\"code\":422,\"messages\":{\"filters\":[\"Fixture filter rejection\"]}}"
                    : "[{\"route_id\":\"route-fixture\"}]";
                response = new HttpResponseMessage(failure ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(responseBody)))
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
