using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class ResponseStreamLifetimeTests
    {
        private const string Endpoint = "https://offline.invalid/fixture";

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(false, true, false)]
        [InlineData(true, false, false)]
        [InlineData(true, true, false)]
        [InlineData(true, false, true)]
        [InlineData(true, true, true)]
        public void SynchronousGetDisposesStreamAfterSuccessOrParseFailure(bool v5, bool invalidJson, bool newtonsoft)
        {
            var stream = CreateStream(invalidJson);
            using (var client = CreateClient(stream))
            {
                Payload result;
                if (v5)
                {
                    var manager = new Route4MeManagerV5("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                    if (newtonsoft)
                        typeof(Route4MeManagerV5).GetField("_parseWithNewtonJson", BindingFlags.Instance | BindingFlags.NonPublic)
                            .SetValue(manager, true);
                    result = manager.GetJsonObjectFromAPI<Payload>(new GenericParameters(), Endpoint,
                        HttpMethodType.Get, out var error);
                    if (invalidJson) Assert.False(error.Status);
                    else Assert.Null(error);
                }
                else
                {
                    var manager = new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                    result = manager.GetJsonObjectFromAPI<Payload>(new GenericParameters(), Endpoint,
                        HttpMethodType.Get, out var error);
                    if (invalidJson) Assert.False(string.IsNullOrWhiteSpace(error));
                    else Assert.Equal(string.Empty, error);
                }

                AssertResultAndDisposal(result, stream, invalidJson);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public async Task AsynchronousGetDisposesStreamAfterSuccessOrParseFailure(bool v5, bool invalidJson)
        {
            var stream = CreateStream(invalidJson);
            using (var client = CreateClient(stream))
            {
                object manager = v5
                    ? (object)new Route4MeManagerV5("fixture", _ => new HttpClientHolder(client, "offline.invalid"))
                    : new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));

                // Both asynchronous cores are private; V5 currently has no public async GET wrapper.
                var method = manager.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
                    .Single(m => m.Name == "GetJsonObjectFromAPIAsync" && m.GetParameters().Length == 5)
                    .MakeGenericMethod(typeof(Payload));
                var operation = method.Invoke(manager,
                    new object[] { new GenericParameters(), Endpoint, HttpMethodType.Get, null, false });

                Payload result;
                if (v5)
                {
                    var response = await ((Task<Tuple<Payload, ResultResponse>>)operation).ConfigureAwait(false);
                    result = response.Item1;
                    if (invalidJson) Assert.False(response.Item2.Status);
                    else Assert.Null(response.Item2);
                }
                else
                {
                    var response = await ((Task<Tuple<Payload, string>>)operation).ConfigureAwait(false);
                    result = response.Item1;
                    if (invalidJson) Assert.False(string.IsNullOrWhiteSpace(response.Item2));
                    else Assert.Equal(string.Empty, response.Item2);
                }

                AssertResultAndDisposal(result, stream, invalidJson);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void StringGetReturnsTextAndDisposesStream(bool v5)
        {
            const string body = "response text";
            var stream = new TrackingStream(body);
            using (var client = CreateClient(stream))
            {
                string result;
                if (v5)
                {
                    var manager = new Route4MeManagerV5("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                    result = manager.GetStringResponseFromAPI(new GenericParameters(), Endpoint,
                        HttpMethodType.Get, out var error);
                    Assert.Null(error);
                }
                else
                {
                    var manager = new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                    result = manager.GetStringResponseFromAPI(new GenericParameters(), Endpoint,
                        HttpMethodType.Get, out var error);
                    Assert.Equal(string.Empty, error);
                }

                Assert.Equal(body, result);
                Assert.True(stream.WasDisposed);
            }
        }

        private static TrackingStream CreateStream(bool invalidJson)
        {
            return new TrackingStream(invalidJson ? "{invalid json" : "{\"value\":42}");
        }

        private static HttpClient CreateClient(TrackingStream stream)
        {
            return new HttpClient(new StreamHandler(stream)) { BaseAddress = new Uri(Endpoint) };
        }

        private static void AssertResultAndDisposal(Payload result, TrackingStream stream, bool invalidJson)
        {
            if (invalidJson) Assert.Null(result);
            else Assert.Equal(42, Assert.IsType<Payload>(result).Value);
            Assert.True(stream.WasDisposed);
            Assert.False(stream.CanRead);
        }

        [DataContract]
        public sealed class Payload
        {
            [DataMember(Name = "value")]
            public int Value { get; set; }
        }

        private sealed class TrackingStream : MemoryStream
        {
            public TrackingStream(string body) : base(Encoding.UTF8.GetBytes(body)) { }

            public bool WasDisposed { get; private set; }

            protected override void Dispose(bool disposing)
            {
                WasDisposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class StreamHandler : HttpMessageHandler
        {
            private readonly Stream stream;

            public StreamHandler(Stream stream) { this.stream = stream; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) });
            }
        }
    }
}
