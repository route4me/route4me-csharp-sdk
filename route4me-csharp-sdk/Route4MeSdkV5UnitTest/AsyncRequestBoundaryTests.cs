using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AsyncRequestBoundaryTests
    {
        private const string Endpoint = "https://offline.invalid/request";

        [Theory]
        [InlineData("1234567890abcdef1234567890abcdef")]
        [InlineData("1234567890")]
        [InlineData("temporary/quoted-\"id\"\\segment\r\n\u00e9")]
        public void SaveGeocodedAddressesSerializesTheIdentifierAsAJsonString(string identifier)
        {
            var handler = new SaveRequestHandler();
            using (var client = CreateClient(handler))
            {
                var result = CreateManager(client).SaveGeocodedAddressesToDatabase(identifier, out var error);
                Assert.True(result);
                Assert.Equal(string.Empty, error);
                Assert.Equal(HttpMethod.Post, handler.Method);
                Assert.Equal("/api/address_book/save_geocoded.php", handler.Uri.AbsolutePath);
                Assert.Equal("application/json", handler.ContentType);
                var payload = JObject.Parse(handler.Body);
                Assert.Single(payload.Properties());
                Assert.Equal(JTokenType.String, payload["optimization_problem_id"].Type);
                Assert.Equal(identifier, payload.Value<string>("optimization_problem_id"));
            }
        }

        [Theory]
        [InlineData("optimization")]
        [InlineData("locations")]
        [InlineData("geocoding")]
        [InlineData("upload")]
        [InlineData("save")]
        public void LegacyWrappersCompleteOnANonPumpingContext(string operation)
        {
            var body = operation == "locations" ? "[]" : "{\"status\":true}";
            using (var client = CreateClient(new DelayedHandler(body, "success", true)))
            {
                var manager = CreateManager(client);
                OnNonPumpingContext(() =>
                {
                    var result = InvokeLegacyWrapper(manager, operation, out var error);
                    Assert.NotNull(result);
                    Assert.True(string.IsNullOrEmpty(error), error);
                    if (operation == "save") Assert.True((bool)result);
                    return true;
                });
            }
        }

        [Theory]
        [InlineData("optimization", "transport")]
        [InlineData("optimization", "http")]
        [InlineData("optimization", "cancel")]
        [InlineData("locations", "transport")]
        [InlineData("locations", "http")]
        [InlineData("locations", "cancel")]
        [InlineData("geocoding", "transport")]
        [InlineData("geocoding", "http")]
        [InlineData("geocoding", "cancel")]
        [InlineData("upload", "transport")]
        [InlineData("upload", "http")]
        [InlineData("upload", "cancel")]
        [InlineData("save", "transport")]
        [InlineData("save", "http")]
        [InlineData("save", "cancel")]
        public void LegacyWrappersPreserveRequestErrors(string operation, string failure)
        {
            using (var client = CreateClient(new DelayedHandler("{\"errors\":[\"fixture rejection\"]}", failure, false)))
            {
                if (failure == "cancel") client.Timeout = TimeSpan.FromMilliseconds(100);
                var manager = CreateManager(client);
                OnNonPumpingContext(() =>
                {
                    var result = InvokeLegacyWrapper(manager, operation, out var error);
                    if (operation == "save") Assert.False((bool)result);
                    else Assert.Null(result);
                    Assert.False(string.IsNullOrWhiteSpace(error));
                    if (failure == "transport") Assert.Contains("fixture transport failure", error);
                    if (failure == "http" && operation != "locations") Assert.Contains("fixture rejection", error);
                    return true;
                });
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LegacyWrappersHandleTasksFaultedBeforeTheTransportStarts(bool locations)
        {
            using (var client = CreateClient(new DelayedHandler("{}", "success", false)))
            {
                var manager = CreateManager(client);
                OnNonPumpingContext(() =>
                {
                    string error;
                    object result = locations
                        ? (object)manager.GetUserLocationsAsync(null, out error)
                        : manager.RunAsyncOptimization(null, out error);
                    Assert.Null(result);
                    Assert.False(string.IsNullOrWhiteSpace(error));
                    return true;
                });
            }
        }

        [Theory]
        [InlineData(false, HttpMethodType.Get)]
        [InlineData(false, HttpMethodType.Post)]
        [InlineData(false, HttpMethodType.Put)]
        [InlineData(false, HttpMethodType.Delete)]
        [InlineData(true, HttpMethodType.Get)]
        [InlineData(true, HttpMethodType.Post)]
        [InlineData(true, HttpMethodType.Put)]
        [InlineData(true, HttpMethodType.Patch)]
        [InlineData(true, HttpMethodType.Delete)]
        public void SynchronousManagersDoNotCaptureTheCallersContext(bool v5, HttpMethodType method)
        {
            using (var client = CreateClient(new DelayedHandler("fixture response", "success", true)))
            {
                OnNonPumpingContext(() =>
                {
                    string result;
                    if (v5)
                    {
                        var manager = new Route4MeManagerV5("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                        result = manager.GetStringResponseFromAPI(new GenericParameters(), Endpoint, method, out var error);
                        Assert.Null(error);
                    }
                    else
                    {
                        result = CreateManager(client).GetStringResponseFromAPI(new GenericParameters(), Endpoint,
                            method, out var error);
                        Assert.Equal(string.Empty, error);
                    }
                    Assert.Equal("fixture response", result);
                    return true;
                });
            }
        }

        [Fact]
        public void GeocodingDoesNotCaptureTheCallersContext()
        {
            using (var client = CreateClient(new DelayedHandler("fixture response", "success", true)))
            {
                OnNonPumpingContext(() =>
                {
                    var result = CreateManager(client).Geocoding(new GeocodingParameters
                    {
                        Addresses = "15 Main St", ExportFormat = "json"
                    }, out var error);
                    Assert.Equal("fixture response", result);
                    Assert.Equal(string.Empty, error);
                    return true;
                });
            }
        }

        [Theory]
        [InlineData(false, HttpMethodType.Get)]
        [InlineData(false, HttpMethodType.Post)]
        [InlineData(false, HttpMethodType.Put)]
        [InlineData(false, HttpMethodType.Delete)]
        [InlineData(true, HttpMethodType.Get)]
        [InlineData(true, HttpMethodType.Post)]
        [InlineData(true, HttpMethodType.Put)]
        [InlineData(true, HttpMethodType.Patch)]
        [InlineData(true, HttpMethodType.Delete)]
        public void AsynchronousCoresDoNotResumeOnTheCallersContext(bool v5, HttpMethodType method)
        {
            using (var client = CreateClient(new DelayedHandler("fixture response", "success", false)))
            {
                object manager = v5
                    ? (object)new Route4MeManagerV5("fixture", _ => new HttpClientHolder(client, "offline.invalid"))
                    : CreateManager(client);
                var core = manager.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
                    .Single(m => m.Name == "GetJsonObjectFromAPIAsync" && m.GetParameters().Length == 5)
                    .MakeGenericMethod(typeof(string));

                OnNonPumpingContext(() =>
                {
                    var pending = core.Invoke(manager,
                        new object[] { new GenericParameters(), Endpoint, method, null, true });
                    if (v5)
                    {
                        var result = ((Task<Tuple<string, ResultResponse>>)pending).GetAwaiter().GetResult();
                        Assert.Equal("fixture response", result.Item1);
                        Assert.Null(result.Item2);
                    }
                    else
                    {
                        var result = ((Task<Tuple<string, string>>)pending).GetAwaiter().GetResult();
                        Assert.Equal("fixture response", result.Item1);
                        Assert.Equal(string.Empty, result.Item2);
                    }
                    return true;
                });
            }
        }

        private static object InvokeLegacyWrapper(Route4MeManager manager, string operation, out string error)
        {
            switch (operation)
            {
                case "optimization": return manager.RunAsyncOptimization(new OptimizationParameters(), out error);
                case "locations": return manager.GetUserLocationsAsync(new GenericParameters(), out error);
                case "geocoding": return manager.BatchGeocodingAsync(new GeocodingParameters
                    { Addresses = "15 Main St", ExportFormat = "json" }, out error);
                case "upload": return manager.UploadAddressesToTemporaryStorage("[]", out error);
                case "save": return manager.SaveGeocodedAddressesToDatabase("fixture", out error);
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static Route4MeManager CreateManager(HttpClient client)
        {
            return new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
        }

        private static HttpClient CreateClient(HttpMessageHandler handler)
        {
            return new HttpClient(handler) { BaseAddress = new Uri(Endpoint) };
        }

        private static T OnNonPumpingContext<T>(Func<T> operation)
        {
            var context = new NonPumpingContext();
            T result = default;
            Exception exception = null;
            var thread = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(context);
                try { result = operation(); }
                catch (Exception error) { exception = error; }
                finally { SynchronizationContext.SetSynchronizationContext(null); }
            }) { IsBackground = true };
            thread.Start();
            try
            {
                Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "Request blocked waiting for the caller's context.");
                if (exception != null) ExceptionDispatchInfo.Capture(exception).Throw();
                Assert.Equal(0, context.PostCount);
                return result;
            }
            finally
            {
                // Release captured continuations after a regression so the failing
                // test cannot leave blocked request threads behind.
                context.Release();
                thread.Join(TimeSpan.FromSeconds(5));
            }
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            private readonly Queue<Action> pending = new Queue<Action>();
            private bool released;
            internal int PostCount { get; private set; }

            public override void Post(SendOrPostCallback callback, object state)
            {
                lock (pending)
                {
                    PostCount++;
                    if (released) ThreadPool.QueueUserWorkItem(_ => callback(state));
                    else pending.Enqueue(() => callback(state));
                }
            }

            public override SynchronizationContext CreateCopy() => this;

            internal void Release()
            {
                lock (pending)
                {
                    released = true;
                    while (pending.Count > 0)
                    {
                        var callback = pending.Dequeue();
                        ThreadPool.QueueUserWorkItem(_ => callback());
                    }
                }
            }
        }

        private sealed class SaveRequestHandler : HttpMessageHandler
        {
            internal HttpMethod Method;
            internal Uri Uri;
            internal string ContentType;
            internal string Body;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Method = request.Method;
                Uri = request.RequestUri;
                ContentType = request.Content.Headers.ContentType.MediaType;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"status\":true}")
                };
            }
        }

        private sealed class DelayedHandler : HttpMessageHandler
        {
            private readonly string body;
            private readonly string outcome;
            private readonly bool captureContext;

            internal DelayedHandler(string body, string outcome, bool captureContext)
            {
                this.body = body;
                this.outcome = outcome;
                this.captureContext = captureContext;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                if (outcome == "cancel")
                    await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                await Task.Delay(20, cancellationToken).ConfigureAwait(captureContext);
                if (outcome == "transport") throw new HttpRequestException("fixture transport failure");
                return new HttpResponseMessage(outcome == "http" ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body))),
                    RequestMessage = request
                };
            }
        }
    }
}
