using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteConfigurationExamplesTests
    {
        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void ReadsTypedConfigurationAndExplicitFlags(bool fallback, bool enabled)
        {
            var flag = enabled ? "true" : "false";
            var payload = "{\"api_capabilities\":{\"sortable_fields\":[\"route_id\",\"route_name\"]," +
                "\"sortable_fields_combinations\":[[\"route_id\"],[\"route_name\",\"route_id\"]]," +
                "\"multi_sorting_enabled\":" + flag + ",\"filterable_fields\":[\"route_name\"]," +
                "\"search\":" + flag + "},\"api_preferences\":{\"force_server_side_search\":" + flag +
                ",\"partial_load\":" + flag + ",\"simple_pagination\":" + flag + "}}";
            using (var transport = new ExampleTransport(payload))
            {
                var response = ReadConfiguration(transport.Manager, fallback, out var error);

                Assert.Null(error);
                Assert.Equal(new[] { "route_id", "route_name" }, response.ApiCapabilities.SortableFields);
                Assert.Equal(new[] { "route_name" }, response.ApiCapabilities.FilterableFields);
                Assert.Equal(2, response.ApiCapabilities.SortableFieldsCombinations.Count);
                Assert.Equal(new[] { "route_id" }, response.ApiCapabilities.SortableFieldsCombinations[0]);
                Assert.Equal(new[] { "route_name", "route_id" },
                    response.ApiCapabilities.SortableFieldsCombinations[1]);
                Assert.Equal((bool?)enabled, response.ApiCapabilities.MultiSortingEnabled);
                Assert.Equal((bool?)enabled, response.ApiCapabilities.Search);
                Assert.Equal((bool?)enabled, response.ApiPreferences.ForceServerSideSearch);
                Assert.Equal((bool?)enabled, response.ApiPreferences.PartialLoad);
                Assert.Equal((bool?)enabled, response.ApiPreferences.SimplePagination);
                Assert.True(transport.Handler.BodyStream.WasDisposed);
                AssertRequest(transport, fallback);
            }
        }

        [Theory]
        [InlineData(false, "{}")]
        [InlineData(true, "{}")]
        [InlineData(false, "{\"api_capabilities\":null,\"api_preferences\":null}")]
        [InlineData(true, "{\"api_capabilities\":null,\"api_preferences\":null}")]
        public void HandlesMissingConfigurationSections(bool fallback, string payload)
        {
            using (var transport = new ExampleTransport(payload))
            {
                var response = ReadConfiguration(transport.Manager, fallback, out var error);

                Assert.Null(error);
                Assert.NotNull(response);
                Assert.Null(response.ApiCapabilities);
                Assert.Null(response.ApiPreferences);
                AssertRequest(transport, fallback);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HandlesJsonNull(bool fallback)
        {
            using (var transport = new ExampleTransport("null"))
            {
                Assert.Null(ReadConfiguration(transport.Manager, fallback, out var error));
                Assert.Null(error);
                AssertRequest(transport, fallback);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HandlesEmptyFieldListsAndUnspecifiedFlags(bool fallback)
        {
            const string payload = "{\"api_capabilities\":{\"sortable_fields\":[]," +
                "\"sortable_fields_combinations\":[],\"filterable_fields\":[]},\"api_preferences\":{}}";
            using (var transport = new ExampleTransport(payload))
            {
                var response = ReadConfiguration(transport.Manager, fallback, out var error);

                Assert.Null(error);
                Assert.Empty(response.ApiCapabilities.SortableFields);
                Assert.Empty(response.ApiCapabilities.SortableFieldsCombinations);
                Assert.Empty(response.ApiCapabilities.FilterableFields);
                Assert.Null(response.ApiCapabilities.MultiSortingEnabled);
                Assert.Null(response.ApiCapabilities.Search);
                Assert.Null(response.ApiPreferences.ForceServerSideSearch);
                Assert.Null(response.ApiPreferences.PartialLoad);
                Assert.Null(response.ApiPreferences.SimplePagination);
                AssertRequest(transport, fallback);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void ReportsRequestFailures(bool fallback, bool transportFailure)
        {
            using (var transport = new ExampleTransport("{}", HttpStatusCode.NotFound, transportFailure))
            {
                Assert.Null(ReadConfiguration(transport.Manager, fallback, out var error));
                Assert.NotNull(error);
                Assert.Contains(transportFailure ? "Fixture transport failed" : "404",
                    Assert.Single(error.Messages["Error"]));
                AssertRequest(transport, fallback);
            }
        }

        [Theory]
        [InlineData(false, "")]
        [InlineData(true, "")]
        [InlineData(false, "not-json")]
        [InlineData(true, "not-json")]
        public void ReportsMalformedConfiguration(bool fallback, string payload)
        {
            using (var transport = new ExampleTransport(payload))
            {
                Assert.Null(ReadConfiguration(transport.Manager, fallback, out var error));
                Assert.NotNull(error);
                Assert.NotEmpty(Assert.Single(error.Messages["Error"]));
                AssertRequest(transport, fallback);
            }
        }

        private static RouteDataTableConfigResponse ReadConfiguration(Route4MeManagerV5 manager, bool fallback,
            out ResultResponse error)
        {
            return fallback
                ? manager.GetRouteDataTableFallbackConfig(out error)
                : manager.GetRouteDataTableConfig(out error);
        }

        private static void AssertRequest(ExampleTransport transport, bool fallback)
        {
            var handler = transport.Handler;
            Assert.Equal(1, handler.RequestCount);
            Assert.Equal(HttpMethod.Get, handler.Method);
            Assert.Equal("https", handler.RequestUri.Scheme);
            Assert.Equal("wh.route4me.com", handler.RequestUri.Host);
            Assert.Equal(fallback ? "/modules/api/v5.0/routes/fallback/datatable/config" :
                "/modules/api/v5.0/routes/datatable/config", handler.RequestUri.AbsolutePath);
            Assert.False(handler.HasBody);
            Assert.Equal("application/json", handler.Accept);
            var query = HttpUtility.ParseQueryString(handler.RequestUri.Query);
            Assert.Equal(1, query.Count);
            Assert.Equal("fixture-key", query["api_key"]);
        }

        private sealed class ExampleTransport : IDisposable
        {
            private readonly HttpClient client;
            internal RecordingHandler Handler { get; }
            internal Route4MeManagerV5 Manager { get; }

            internal ExampleTransport(string payload, HttpStatusCode status = HttpStatusCode.OK,
                bool transportFailure = false)
            {
                Handler = new RecordingHandler(payload, status, transportFailure);
                client = HttpClientHolderManager.CreateHttpClient("https://wh.route4me.com", Handler);
                Manager = new Route4MeManagerV5("fixture-key",
                    _ => new HttpClientHolder(client, "offline-route-config-examples.invalid"));
            }

            public void Dispose()
            {
                Handler.Response?.Dispose();
                client.Dispose();
            }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly string payload;
            private readonly HttpStatusCode status;
            private readonly bool transportFailure;

            internal RecordingHandler(string payload, HttpStatusCode status, bool transportFailure)
            {
                this.payload = payload;
                this.status = status;
                this.transportFailure = transportFailure;
            }

            internal int RequestCount { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal bool HasBody { get; private set; }
            internal string Accept { get; private set; }
            internal TrackingStream BodyStream { get; private set; }
            internal HttpResponseMessage Response { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                Accept = request.Headers.Accept.ToString();
                if (transportFailure)
                    return Task.FromException<HttpResponseMessage>(
                        new HttpRequestException("Fixture transport failed"));

                BodyStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                Response = new HttpResponseMessage(status) { Content = new StreamContent(BodyStream) };
                return Task.FromResult(Response);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool WasDisposed { get; private set; }

            internal TrackingStream(byte[] bytes) : base(bytes)
            {
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) WasDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
