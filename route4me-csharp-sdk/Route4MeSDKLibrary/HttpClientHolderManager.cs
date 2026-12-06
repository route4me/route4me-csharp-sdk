using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;

namespace Route4MeSDKLibrary
{
    /// <summary>
    ///     Manages <see cref="System.Net.Http.HttpClient" /> in order to enable re-usage of
    ///     <see cref="System.Net.Http.HttpClient" />. Also support GC logic for those instances which are not in use for some
    ///     period of time.
    /// </summary>
    internal class HttpClientHolderManager
    {
        private static readonly Dictionary<string, HttpClientWrapper> HttpClientWrappers =
            new Dictionary<string, HttpClientWrapper>();

        private static readonly object SyncRoot = new object();

        static HttpClientHolderManager()
        {
            // ReSharper disable once ObjectCreationAsStatement
            new SequentialTimer(OnTimerCallback, TimeSpan.FromHours(2));
        }

        public static HttpClientHolder AcquireHttpClientHolder(string baseAddress)
        {
            lock (SyncRoot)
            {
                HttpClientWrapper wrapper;
                if (HttpClientWrappers.TryGetValue(baseAddress, out var prev))
                {
                    prev.RefCount++;
                    prev.LastAccess = DateTime.Now;
                    wrapper = prev;
                }
                else
                {
                    wrapper = new HttpClientWrapper(CreateHttpClient(baseAddress));
                    HttpClientWrappers.Add(baseAddress, wrapper);
                }

                return new HttpClientHolder(wrapper.HttpClient, baseAddress);
            }
        }

        public static void ReleaseHttpClientHolder(string baseAddress)
        {
            lock (SyncRoot)
            {
                if (HttpClientWrappers.TryGetValue(baseAddress, out var wrapper))
                {
                    if (wrapper.RefCount > 0) wrapper.RefCount--;
                    wrapper.LastAccess = DateTime.Now;
                }
            }
        }

        internal static HttpClient CreateHttpClient(string baseAddress, HttpMessageHandler handler = null,
            bool allowAutoRedirect = true, bool useCookies = true)
        {
            var address = new Uri(baseAddress);
            var result = new HttpClient(handler ?? CreateHttpMessageHandler(address,
                allowAutoRedirect: allowAutoRedirect, useCookies: useCookies))
            {
                BaseAddress = address,
                Timeout = TimeSpan.FromMinutes(30)
            };

            result.DefaultRequestHeaders.Accept.Clear();
            result.DefaultRequestHeaders.ConnectionClose = false;
            result.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            return result;
        }

        internal static HttpMessageHandler CreateHttpMessageHandler(Uri baseAddress,
            Func<OSPlatform, bool> isOSPlatform = null, bool allowAutoRedirect = true, bool useCookies = true)
        {
#if NETCOREAPP3_1
            if (isOSPlatform == null) isOSPlatform = RuntimeInformation.IsOSPlatform;
            if (UseSocketsHttpHandler(isOSPlatform))
            {
                return new SocketsHttpHandler
                {
                    PooledConnectionLifetime = TimeSpan.FromMinutes(1),
                    AllowAutoRedirect = allowAutoRedirect,
                    UseCookies = useCookies
                };
            }
#endif
            ServicePointManager.FindServicePoint(baseAddress).ConnectionLeaseTimeout = 60 * 1000;
            var handler = new HttpClientHandler { AllowAutoRedirect = allowAutoRedirect };
            if (!useCookies) handler.UseCookies = false;
            return handler;
        }

#if NETCOREAPP3_1
        private static bool UseSocketsHttpHandler(Func<OSPlatform, bool> isOSPlatform)
        {
            // Mobile, browser and unknown platforms must retain their platform's default handler.
            if (!isOSPlatform(OSPlatform.Windows) && !isOSPlatform(OSPlatform.Linux) && !isOSPlatform(OSPlatform.OSX))
                return false;

            // Later runtimes expose this capability check (for example, browsers do not support sockets).
            // Reading the public property also keeps this assembly usable on .NET Core 3.1, where it is absent.
            var supported = typeof(SocketsHttpHandler).GetProperty("IsSupported");
            if (supported != null && !(bool)supported.GetValue(null)) return false;

            // .NET Core permits opting into its native handler. .NET 5+ no longer supports that switch.
            if (Environment.Version.Major < 5)
            {
                if (AppContext.TryGetSwitch("System.Net.Http.UseSocketsHttpHandler", out var enabled))
                    return enabled;

                var setting = Environment.GetEnvironmentVariable("DOTNET_SYSTEM_NET_HTTP_USESOCKETSHTTPHANDLER");
                if (string.Equals(setting, "false", StringComparison.OrdinalIgnoreCase) || setting == "0")
                    return false;
            }

            return true;
        }
#endif

        private static void OnTimerCallback()
        {
            lock (SyncRoot)
            {
                var now = DateTime.Now;
                var keysToRemove = new List<string>();
                foreach (var kvp in HttpClientWrappers)
                    if (kvp.Value.RefCount == 0 && now - kvp.Value.LastAccess > TimeSpan.FromHours(1))
                        keysToRemove.Add(kvp.Key);

                foreach (var key in keysToRemove)
                {
                    if (HttpClientWrappers.TryGetValue(key, out var removed))
                    {
                        HttpClientWrappers.Remove(key);
                        removed.HttpClient.Dispose();
                    }
                }
            }
        }

        private class HttpClientWrapper
        {
            public HttpClientWrapper(HttpClient httpClient)
            {
                HttpClient = httpClient;
                LastAccess = DateTime.Now;
                RefCount = 1;
            }

            public DateTime LastAccess { get; set; }
            public HttpClient HttpClient { get; }
            public int RefCount { get; set; }
        }
    }
}
