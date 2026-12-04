using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteDestinationsDeleteTests
    {
        private const string DeletePath = "/actions/route/delete_route_destination.php";
        private const string CompleteResponse = @"{
            'future':{'at':'2030-01-01T10:15:30+02:00','count':9007199254740993,
                'amount':0.1234567890123456789012345678,'enabled':false,'missing':null},
            'values':[null,false,0,[],{}]
        }";

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void SendsOneCommaSeparatedTextFieldAndPreservesTheRawResponse(string cultureName)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                var ids = new[] { 42L, 9007199254740993L, long.MaxValue, long.MinValue, 0L, -1L, 42L };
                var before = (long[])ids.Clone();
                using (var transport = new DeleteTransport(CompleteResponse))
                {
                    var result = transport.Manager.DeleteRouteDestinations(ids, out var error);
                    Assert.Equal(string.Empty, error);
                    Assert.True(JToken.DeepEquals(Parse(CompleteResponse), result));
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(9007199254740993L, (long)result["future"]["count"]);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                    Assert.Equal(JTokenType.Null, result["future"]["missing"].Type);
                    Assert.False((bool)result["future"]["enabled"]);
                    Assert.Null(result["status"]);
                    Assert.Null(result["deleted"]);
                    Assert.Equal(before, ids);
                    AssertDeleteRequest(transport,
                        "42,9007199254740993,9223372036854775807,-9223372036854775808,0,-1,42");
                    AssertDisposed(transport);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RejectsNullAndEmptyIdArraysBeforeTransport(bool empty)
        {
            using (var transport = new DeleteTransport("{}"))
            {
                Assert.Null(transport.Manager.DeleteRouteDestinations(empty ? Array.Empty<long>() : null, out var error));
                Assert.Equal("At least one route destination ID is required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"status\":false,\"extra\":null}")]
        [InlineData("[null,false,0,{},[]]")]
        [InlineData("true")]
        [InlineData("false")]
        [InlineData("9007199254740993")]
        [InlineData("\"2030-01-01T10:15:30+02:00\"")]
        [InlineData("null")]
        public void RetainsEveryJsonRootWithoutInferringSuccess(string payload)
        {
            using (var transport = new DeleteTransport(payload))
            {
                var result = transport.Manager.DeleteRouteDestinations(new[] { 42L }, out var error);
                Assert.Equal(string.Empty, error);
                Assert.NotNull(result);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                if (payload == "null") Assert.Equal(JTokenType.Null, result.Type);
                if (payload.StartsWith("\"", StringComparison.Ordinal)) Assert.Equal(JTokenType.String, result.Type);
                AssertDeleteRequest(transport, "42");
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void EmptyResponsesDoNotInventAResult(string payload)
        {
            using (var transport = new DeleteTransport(payload))
            {
                Assert.Null(transport.Manager.DeleteRouteDestinations(new[] { 42L }, out var error));
                Assert.Equal(string.Empty, error);
                AssertDeleteRequest(transport, "42");
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData(400)]
        [InlineData(403)]
        [InlineData(406)]
        [InlineData(500)]
        public void HttpFailuresUseFixedErrorsAndDisposeAllContent(int status)
        {
            using (var transport = new DeleteTransport("{\"errors\":[\"fixture-key destination IDs\"]}", status))
            {
                Assert.Null(transport.Manager.DeleteRouteDestinations(new[] { 42L }, out var error));
                Assert.Equal("Route destination deletion request failed.", error);
                AssertDeleteRequest(transport, "42");
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("{\"future\":]}")]
        [InlineData("unexpected")]
        public void MalformedJsonUsesAFixedErrorAndDisposesAllContent(string payload)
        {
            using (var transport = new DeleteTransport(payload))
            {
                Assert.Null(transport.Manager.DeleteRouteDestinations(new[] { 42L }, out var error));
                Assert.Equal("Route destination deletion response was not valid JSON.", error);
                AssertDeleteRequest(transport, "42");
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresDisposeTheRequestField(string failure)
        {
            using (var transport = new DeleteTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.DeleteRouteDestinations(new[] { 42L }, out var error));
                Assert.Equal("Route destination deletion request failed.", error);
                AssertDeleteRequest(transport, "42");
                Assert.False(transport.FieldStream.CanRead);
                Assert.Null(transport.ResponseStream);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%2F%3F%26")]
        public void EncodesTheApiKeyOnceAndOnlyInTheQuery(string apiKey)
        {
            using (var transport = new DeleteTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.DeleteRouteDestinations(new[] { 42L }, out var error));
                Assert.Equal(string.Empty, error);
                AssertDeleteRequest(transport, "42", apiKey);
                AssertDisposed(transport);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ExistingSingleDestinationDeletionKeepsItsLegacyContract(bool deleted)
        {
            var payload = new JObject { ["deleted"] = deleted, ["route_destination_id"] = 42 };
            using (var transport = new DeleteTransport(payload.ToString(Formatting.None)))
            {
                Assert.Equal(deleted, transport.Manager.RemoveRouteDestination("fixture-route", 42, out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(HttpMethod.Delete, transport.Method);
                Assert.Equal("/api.v4/address.php", transport.Uri.AbsolutePath);
                Assert.Null(transport.Multipart);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("fixture-route", query["route_id"]);
                Assert.Equal("42", query["route_destination_id"]);
                Assert.Null(query["format"]);
            }
        }

        [Fact]
        public void ExistingOptimizationDestinationDeletionKeepsItsDistinctQuery()
        {
            using (var transport = new DeleteTransport("{\"deleted\":true,\"route_destination_id\":42}"))
            {
                Assert.True(transport.Manager.RemoveDestinationFromOptimization("fixture-optimization", 42, out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(HttpMethod.Delete, transport.Method);
                Assert.Equal("/api.v4/address.php", transport.Uri.AbsolutePath);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("fixture-optimization", query["optimization_problem_id"]);
                Assert.Equal("42", query["route_destination_id"]);
                Assert.Null(query["format"]);
                Assert.Null(query["route_id"]);
            }
        }

        [Fact]
        public void CompletesWithoutPumpingTheCallersSynchronizationContext()
        {
            using (var transport = new DeleteTransport("{}"))
            {
                var pending = Task.Run(() =>
                {
                    SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                    try
                    {
                        var result = transport.Manager.DeleteRouteDestinations(new[] { 42L }, out var error);
                        return Tuple.Create(result, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(null); }
                });
                Assert.True(pending.Wait(TimeSpan.FromSeconds(5)), "The request must not require the caller's context.");
                Assert.NotNull(pending.Result.Item1);
                Assert.Equal(string.Empty, pending.Result.Item2);
                AssertDisposed(transport);
            }
        }

        [Fact]
        public void HandlesResponsesWithoutAnAttachedRequestMessage()
        {
            using (var transport = new DeleteTransport("{}", attachRequest: false))
            {
                Assert.NotNull(transport.Manager.DeleteRouteDestinations(new[] { 42L }, out var error));
                Assert.Equal(string.Empty, error);
                AssertDisposed(transport);
            }
        }

        private static JToken Parse(string json)
        {
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal
            })
                return JToken.ReadFrom(reader);
        }

        private static void AssertDeleteRequest(DeleteTransport transport, string ids, string apiKey = "fixture-key")
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal(DeletePath, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(2, query.Count);
            Assert.Equal(apiKey, query["api_key"]);
            Assert.Equal("json", query["format"]);
            Assert.Equal("multipart/form-data", transport.MultipartType);
            Assert.False(string.IsNullOrWhiteSpace(transport.Boundary));
            Assert.Equal("route_destination_ids", transport.FieldName);
            Assert.Equal(ids, transport.FieldValue);
            Assert.Equal("text/plain", transport.FieldType);
            Assert.Equal("utf-8", transport.FieldCharset);
            Assert.Null(transport.FileName);
            Assert.Null(transport.FileNameStar);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertDisposed(DeleteTransport transport)
        {
            Assert.False(transport.FieldStream.CanRead);
            Assert.True(transport.ResponseStream.IsDisposed);
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class DeleteTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly string failure;
            private readonly bool attachRequest;
            private HttpResponseMessage response;
            internal Route4MeManager Manager;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Accept;
            internal bool CanBeCanceled;
            internal MultipartFormDataContent Multipart;
            internal string MultipartType;
            internal string Boundary;
            internal string FieldName;
            internal string FieldValue;
            internal string FieldType;
            internal string FieldCharset;
            internal string FileName;
            internal string FileNameStar;
            internal Stream FieldStream;
            internal TrackingStream ResponseStream;

            internal DeleteTransport(string payload, int status = 200, string failure = null,
                string apiKey = "fixture-key", bool attachRequest = true)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                this.attachRequest = attachRequest;
                Manager = new Route4MeManager(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-route-destinations-delete.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                await Task.Yield();
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                CanBeCanceled = token.CanBeCanceled;
                if (request.Method == HttpMethod.Post)
                {
                    Multipart = Assert.IsType<MultipartFormDataContent>(request.Content);
                    MultipartType = Multipart.Headers.ContentType.MediaType;
                    Boundary = Multipart.Headers.ContentType.Parameters.Single(p => p.Name == "boundary").Value;
                    var field = Assert.Single(Multipart);
                    FieldName = field.Headers.ContentDisposition.Name.Trim('"');
                    FieldValue = await field.ReadAsStringAsync().ConfigureAwait(false);
                    FieldStream = await field.ReadAsStreamAsync().ConfigureAwait(false);
                    FieldType = field.Headers.ContentType.MediaType;
                    FieldCharset = field.Headers.ContentType.CharSet;
                    FileName = field.Headers.ContentDisposition.FileName;
                    FileNameStar = field.Headers.ContentDisposition.FileNameStar;
                }
                if (failure == "transport")
                    throw new HttpRequestException("Fixture failure containing fixture-key and destination IDs");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StreamContent(ResponseStream),
                    RequestMessage = attachRequest ? request : null
                };
                return response;
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly DeleteTransport owner;
                internal FakeHandler(DeleteTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal bool IsDisposed;
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
