using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class MergeRoutesCultureTests
    {
        [Theory]
        [InlineData("en-US", false)]
        [InlineData("en-US", true)]
        [InlineData("fr-FR", false)]
        [InlineData("fr-FR", true)]
        [InlineData("de-DE", false)]
        [InlineData("de-DE", true)]
        public void SendsInvariantFormValuesRegardlessOfCallerCulture(string cultureName, bool removeOrigin)
        {
            var originalCulture = CultureInfo.CurrentCulture;
            var originalUiCulture = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(cultureName);
                CultureInfo.CurrentUICulture = new CultureInfo(cultureName);

                using (var handler = new RecordingHandler())
                using (var client = new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") })
                {
                    string authority = null;
                    var manager = new Route4MeManager("fixture-key", requestedAuthority =>
                    {
                        authority = requestedAuthority;
                        return new HttpClientHolder(client, "offline.invalid");
                    });
                    var parameters = new MergeRoutesQuery
                    {
                        RouteIds = "route-one,route-two",
                        DepotAddress = "12 Rue de l'École & Dock + 2",
                        RemoveOrigin = removeOrigin,
                        DepotLat = 40.714224,
                        DepotLng = -73.961452
                    };

                    Assert.True(manager.MergeRoutes(parameters, out var error), error);
                    Assert.Equal(string.Empty, error);
                    Assert.Equal("https://api.route4me.com", authority);
                    Assert.Equal(HttpMethod.Post, handler.Method);
                    Assert.Equal("/actions/merge_routes.php", handler.Uri.AbsolutePath);
                    Assert.Equal("fixture-key", HttpUtility.ParseQueryString(handler.Uri.Query)["api_key"]);
                    Assert.Equal("application/x-www-form-urlencoded", handler.ContentType);

                    var form = HttpUtility.ParseQueryString(handler.Body);
                    Assert.Equal(5, form.Count);
                    Assert.Equal(parameters.RouteIds, form["route_ids"]);
                    Assert.Equal(parameters.DepotAddress, form["depot_address"]);
                    Assert.Equal(removeOrigin ? "true" : "false", form["remove_origin"]);
                    Assert.Equal("40.714224", form["depot_lat"]);
                    Assert.Equal("-73.961452", form["depot_lng"]);
                    Assert.Equal(cultureName, CultureInfo.CurrentCulture.Name);
                    Assert.Equal(cultureName, CultureInfo.CurrentUICulture.Name);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
                CultureInfo.CurrentUICulture = originalUiCulture;
            }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private HttpResponseMessage response;

            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public string ContentType { get; private set; }
            public string Body { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Method = request.Method;
                Uri = request.RequestUri;
                ContentType = request.Content.Headers.ContentType.MediaType;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"status\":true}")
                };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) response?.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
