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
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class VehicleActivationTests
    {
        private const string FirstId = "B97C3EEE6997A58B70C06E60EA0E5CF9";
        private const string SecondId = "abcd1234abcd1234abcd1234abcd1234";
        private const string ActivationPath = "/modules/api/v5.0/vehicles/bulk/activate";

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("accepted")]
        public void AcceptsOnlyTheAcknowledgementAndSendsTheExactVehicleArray(string payload)
        {
            var ids = new[] { FirstId, SecondId, FirstId };
            using (var transport = new ActivationTransport(202, payload))
            {
                var accepted = transport.Manager.ActivateVehicles(ids, out var error);

                Assert.Null(error);
                Assert.True(accepted.Status);
                Assert.Equal(202, accepted.Code);
                Assert.Equal(new[] { FirstId, SecondId, FirstId }, ids);
                AssertActivationRequest(transport, ids);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        public static IEnumerable<object[]> InvalidBatches()
        {
            yield return new object[] { null };
            yield return new object[] { Array.Empty<string>() };
            yield return new object[] { new string[] { null } };
            yield return new object[] { new[] { "" } };
            yield return new object[] { new[] { "too-short" } };
            yield return new object[] { new[] { FirstId, new string('x', 32) } };
        }

        [Theory]
        [MemberData(nameof(InvalidBatches))]
        public void RejectsInvalidVehicleBatchesBeforeAcquiringTransport(string[] ids)
        {
            using (var transport = new ActivationTransport())
            {
                Assert.Null(transport.Manager.ActivateVehicles(ids, out var error));
                Assert.False(error.Status);
                Assert.Contains("32 hexadecimal", Assert.Single(error.Messages["Error"]));
                Assert.Null(transport.Authority);
                Assert.Equal(0, transport.Count);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("")]
        [InlineData(null)]
        public void EncodesConfiguredKeyOnceAndOmitsMissingKeys(string apiKey)
        {
            using (var transport = new ActivationTransport(apiKey: apiKey))
            {
                var ids = new[] { FirstId };
                Assert.Equal(202, transport.Manager.ActivateVehicles(ids, out var error).Code);
                Assert.Null(error);
                AssertActivationRequest(transport, ids, apiKey);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RetainsStructured406ErrorsWithAndWithoutResponseStreaming(bool stringContent)
        {
            using (var transport = new ActivationTransport(406,
                "{\"status\":false,\"code\":406,\"messages\":{\"vehicle_ids\":[\"Fixture rejected\"]}}", stringContent))
            {
                var ids = new[] { FirstId };
                Assert.Null(transport.Manager.ActivateVehicles(ids, out var error));
                Assert.False(error.Status);
                Assert.Equal(406, error.Code);
                Assert.Equal("Fixture rejected", Assert.Single(error.Messages["vehicle_ids"]));
                AssertActivationRequest(transport, ids);
                if (transport.ResponseStream != null) Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData(200)]
        [InlineData(201)]
        [InlineData(204)]
        public void UnexpectedSuccessStatusesAreNotAcknowledgements(int status)
        {
            using (var transport = new ActivationTransport(status))
            {
                var ids = new[] { FirstId };
                Assert.Null(transport.Manager.ActivateVehicles(ids, out var error));
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Contains("HTTP 202", Assert.Single(error.Messages["Error"]));
                AssertActivationRequest(transport, ids);
            }
        }

        [Theory]
        [InlineData(406, "{\"validation_errors\":{\"vehicle_ids\":[\"Fixture invalid\"]}}")]
        [InlineData(500, "Fixture service error")]
        public void PreservesOtherHttpErrorsAndDoesNotRetry(int status, string payload)
        {
            using (var transport = new ActivationTransport(status, payload))
            {
                var ids = new[] { FirstId };
                Assert.Null(transport.Manager.ActivateVehicles(ids, out var error));
                Assert.False(error.Status);
                Assert.Equal(status, error.Code);
                Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                AssertActivationRequest(transport, ids);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("unavailable")]
        [InlineData("canceled")]
        public void DisposesRequestContentOnTransportFailures(string failure)
        {
            using (var transport = new ActivationTransport(failure: failure))
            {
                var ids = new[] { FirstId };
                Assert.Null(transport.Manager.ActivateVehicles(ids, out var error));
                Assert.False(error.Status);
                Assert.NotEmpty(error.Messages["Error"]);
                AssertActivationRequest(transport, ids);
            }
        }

        private static void AssertActivationRequest(ActivationTransport transport, string[] ids,
            string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.Count);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(ActivationPath, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.MediaType);
            Assert.Equal("utf-8", transport.Charset);
            var body = JObject.Parse(transport.RequestBody);
            Assert.Single(body.Properties());
            Assert.Equal(ids, Assert.IsType<JArray>(body["vehicle_ids"]).ToObject<string[]>());
            Assert.True(transport.WasCancellable);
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

        private sealed class ActivationTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly int status;
            private readonly string payload;
            private readonly bool stringContent;
            private readonly string failure;
            private HttpResponseMessage response;

            internal Route4MeManagerV5 Manager { get; }
            internal int Count { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string RequestBody { get; private set; }
            internal string MediaType { get; private set; }
            internal string Charset { get; private set; }
            internal bool WasCancellable { get; private set; }
            internal Stream RequestStream { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal ActivationTransport(int status = 202, string payload = null, bool stringContent = false,
                string apiKey = "fixture-key", string failure = null)
            {
                this.status = status;
                this.payload = payload;
                this.stringContent = stringContent;
                this.failure = failure;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://wh.route4me.com") };
                Manager = new Route4MeManagerV5(apiKey, authority =>
                {
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-vehicle-activation.invalid");
                });
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Count++;
                Uri = request.RequestUri;
                Method = request.Method;
                WasCancellable = cancellationToken.CanBeCanceled;
                MediaType = request.Content.Headers.ContentType?.MediaType;
                Charset = request.Content.Headers.ContentType?.CharSet;
                RequestBody = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                if (failure == "unavailable") throw new HttpRequestException("Fixture transport failure.");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);

                response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload != null)
                {
                    if (stringContent) response.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                    else
                    {
                        ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                        response.Content = new StreamContent(ResponseStream);
                    }
                }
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
