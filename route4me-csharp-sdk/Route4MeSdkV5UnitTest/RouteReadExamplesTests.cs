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
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteReadExamplesTests
    {
        [Theory]
        [InlineData("page", "/routes/paginate", false)]
        [InlineData("fallback", "/routes/fallback", false)]
        [InlineData("fallback-page", "/routes/fallback/paginate", false)]
        [InlineData("page", "/routes/paginate", true)]
        [InlineData("fallback", "/routes/fallback", true)]
        [InlineData("fallback-page", "/routes/fallback/paginate", true)]
        public void ListsOneRequestedPageOrWindow(string mode, string path, bool fails)
        {
            using (var transport = new RouteTransport(fails))
            {
                var manager = new Route4MeManagerV5("fixture-key", transport.Acquire);
                var pagination = new RouteParametersQuery { Page = 1, PerPage = 10 };
                ResultResponse error;
                DataObjectRoute[] routes;
                switch (mode)
                {
                    case "page":
                        routes = manager.GetAllRoutesWithPagination(pagination, out error);
                        break;
                    case "fallback":
                        routes = manager.GetRouteListWithoutElasticSearch(
                            new RouteParametersQuery { Offset = 0, Limit = 10 }, out error);
                        break;
                    default:
                        routes = manager.GetPaginatedRouteListWithoutElasticSearch(pagination, out error);
                        break;
                }

                Assert.Equal(1, transport.Calls);
                Assert.Equal(HttpMethod.Get, transport.Method);
                Assert.Equal("/modules/api/v5.0" + path, transport.RequestUri.AbsolutePath);
                Assert.False(transport.HasBody);
                var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal(3, query.Count);
                if (mode == "fallback")
                {
                    Assert.Equal("0", query["offset"]);
                    Assert.Equal("10", query["limit"]);
                }
                else
                {
                    Assert.Equal("1", query["page"]);
                    Assert.Equal("10", query["per_page"]);
                }

                if (fails)
                {
                    Assert.Null(routes);
                    Assert.NotNull(error);
                    Assert.False(error.Status);
                }
                else
                {
                    Assert.Null(error);
                    Assert.Equal("fixture-route", Assert.Single(routes).RouteID);
                }
            }
        }

        private sealed class RouteTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly bool fails;

            internal RouteTransport(bool fails)
            {
                this.fails = fails;
                client = new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri("https://wh.route4me.com") };
            }

            internal int Calls { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri RequestUri { get; private set; }
            internal bool HasBody { get; private set; }

            internal HttpClientHolder Acquire(string authority)
            {
                Assert.Equal("https://wh.route4me.com", authority);
                return new HttpClientHolder(client, "offline-route-reads.invalid");
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Calls++;
                Method = request.Method;
                RequestUri = request.RequestUri;
                HasBody = request.Content != null;
                var body = fails ? "{\"status\":false,\"code\":400}" : "[{\"route_id\":\"fixture-route\"}]";
                return Task.FromResult(new HttpResponseMessage(fails ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
                });
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
