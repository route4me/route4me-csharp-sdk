using System;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class PooledConnectionLifetimeTests
    {
        [Theory]
        [InlineData("WINDOWS", true)]
        [InlineData("LINUX", true)]
        [InlineData("OSX", true)]
        [InlineData("ANDROID", false)]
        [InlineData("IOS", false)]
        [InlineData("TVOS", false)]
        [InlineData("MACCATALYST", false)]
        [InlineData("BROWSER", false)]
        [InlineData("WASI", false)]
        [InlineData("UNKNOWN", false)]
        public void MobileBrowserAndUnknownPlatformsKeepTheirDefaultHandler(string platformName, bool desktop)
        {
            var platform = OSPlatform.Create(platformName);
            using (var handler = HttpClientHolderManager.CreateHttpMessageHandler(new Uri("http://127.0.0.1:12556/"), candidate => candidate == platform))
            {
#if NET48
                Assert.IsType<HttpClientHandler>(handler);
#else
                if (desktop && Environment.GetEnvironmentVariable("SDK_TEST_HTTP_HANDLER") != "native")
                    Assert.Equal(TimeSpan.FromMinutes(1), Assert.IsType<SocketsHttpHandler>(handler).PooledConnectionLifetime);
                else
                    Assert.IsType<HttpClientHandler>(handler);
#endif
            }
        }

        [Fact]
        public void ConsumerUsesTheExpectedLibraryAsset()
        {
            var assembly = typeof(HttpClientHolderManager).Assembly;
#if NET48
            Assert.Equal(".NETStandard,Version=v2.0", assembly.GetCustomAttribute<TargetFrameworkAttribute>().FrameworkName);
#else
            Assert.Equal(".NETCoreApp,Version=v3.1", assembly.GetCustomAttribute<TargetFrameworkAttribute>().FrameworkName);
#endif
            Assert.Equal("Route4MeSDKLibrary", assembly.GetName().Name);
            Assert.Equal(new Version(1, 1, 1, 1), assembly.GetName().Version);
        }

        [Fact]
        public void DefaultHandlerUsesTheAppropriateConnectionLease()
        {
            var address = new Uri("http://127.0.0.1:12550/");
            using (var handler = HttpClientHolderManager.CreateHttpMessageHandler(address))
            {
#if NET48
                Assert.IsType<HttpClientHandler>(handler);
                Assert.Equal(60000, ServicePointManager.FindServicePoint(address).ConnectionLeaseTimeout);
#else
                if (Environment.GetEnvironmentVariable("SDK_TEST_HTTP_HANDLER") == "native")
                {
                    Assert.IsType<HttpClientHandler>(handler);
                    Assert.Equal(60000, ServicePointManager.FindServicePoint(address).ConnectionLeaseTimeout);
                }
                else
                {
                    var sockets = Assert.IsType<SocketsHttpHandler>(handler);
                    Assert.Equal(TimeSpan.FromMinutes(1), sockets.PooledConnectionLifetime);
                    Assert.True(sockets.AllowAutoRedirect);
                    Assert.True(sockets.UseCookies);
                    Assert.True(sockets.UseProxy);
                }
#endif
            }
        }

        [Fact]
        public async Task ClientPreservesTimeoutHeadersAndBaseAddress()
        {
            var handler = new RecordingHandler();
            using (var client = HttpClientHolderManager.CreateHttpClient("http://127.0.0.1:12551/api/", handler))
            {
                Assert.Equal(TimeSpan.FromMinutes(30), client.Timeout);
                Assert.False(client.DefaultRequestHeaders.ConnectionClose.GetValueOrDefault());
                Assert.Equal("application/json", Assert.Single(client.DefaultRequestHeaders.Accept).MediaType);
                using (var response = await client.GetAsync("items").ConfigureAwait(false))
                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal(new Uri("http://127.0.0.1:12551/api/items"), handler.RequestUri);
                Assert.Equal("application/json", handler.Accept);
            }
        }

        [Fact]
        public void ClientDisposalReleasesItsHandler()
        {
            var handler = new RecordingHandler();
            var client = HttpClientHolderManager.CreateHttpClient("http://127.0.0.1:12552/", handler);
            Assert.False(handler.Disposed);
            client.Dispose();
            Assert.True(handler.Disposed);
        }

        [Fact]
        public void HoldersShareTheClientAcrossOverlappingAndLaterAcquisitions()
        {
            const string address = "http://127.0.0.1:12553/";
            HttpClient shared;
            using (var first = HttpClientHolderManager.AcquireHttpClientHolder(address))
            using (var second = HttpClientHolderManager.AcquireHttpClientHolder(address))
            {
                shared = first.HttpClient;
                Assert.Same(shared, second.HttpClient);
                Assert.Equal(TimeSpan.FromMinutes(30), shared.Timeout);
            }
            using (var later = HttpClientHolderManager.AcquireHttpClientHolder(address))
                Assert.Same(shared, later.HttpClient);
        }

        [Fact]
        public void DifferentBaseAddressesKeepSeparateClients()
        {
            using (var first = HttpClientHolderManager.AcquireHttpClientHolder("http://127.0.0.1:12554/"))
            using (var second = HttpClientHolderManager.AcquireHttpClientHolder("http://127.0.0.1:12555/"))
                Assert.NotSame(first.HttpClient, second.HttpClient);
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            internal Uri RequestUri { get; private set; }
            internal string Accept { get; private set; }
            internal bool Disposed { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestUri = request.RequestUri;
                Accept = Assert.Single(request.Headers.Accept).MediaType;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) Disposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
