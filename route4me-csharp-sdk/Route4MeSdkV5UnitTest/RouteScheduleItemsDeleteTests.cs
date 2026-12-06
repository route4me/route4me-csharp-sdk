using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class RouteScheduleItemsDeleteTests
    {
        private const string RouteId = "fixture-route";
        private const string AssignmentPath = "/modules/api/v5.0/recurring-routes/route-schedules/";

        [Theory]
        [InlineData("{\"status\":true}")]
        [InlineData("{\"status\":false,\"future\":null}")]
        [InlineData("{\"data\":[{\"route_id\":\"fixture-route\",\"member_id\":9007199254740993,\"schedule\":{\"enabled\":false,\"timestamp\":4102444800}},null],\"future\":{\"at\":\"2100-01-01T00:00:00Z\",\"amount\":0.1234567890123456789012345678}}")]
        [InlineData("{\"data\":null,\"status\":null}")]
        public void PreservesBothPublishedResponseFormsWithoutInferringSuccess(string json)
        {
            using (var transport = new DeleteTransport(json))
            {
                var result = transport.Manager.DeleteRouteScheduleItems(RouteId, out var error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(json), result));
                if (result["data"] is JArray data)
                {
                    Assert.Equal(9007199254740993L, (long)data[0]["member_id"]);
                    Assert.False((bool)data[0]["schedule"]["enabled"]);
                    Assert.Equal(4102444800L, (long)data[0]["schedule"]["timestamp"]);
                    Assert.Equal(JTokenType.Null, data[1].Type);
                    Assert.Equal(JTokenType.String, result["future"]["at"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["future"]["amount"]);
                    Assert.Null(result["status"]);
                    Assert.Null(result["route_id"]);
                }
                AssertDelete(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("fixture-route")]
        [InlineData("folder/child")]
        [InlineData("space ?#&")]
        [InlineData("%2F")]
        [InlineData("café例")]
        public void EscapesTheRouteIdAndSendsZeroPayloadBytes(string routeId)
        {
            using (var transport = new DeleteTransport("{}"))
            {
                Assert.NotNull(transport.Manager.DeleteRouteScheduleItems(routeId, out var error));
                Assert.Null(error);
                AssertDelete(transport, routeId);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("\t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingAndDotSegmentIdsBeforeTransport(string routeId)
        {
            using (var transport = new DeleteTransport("{}"))
            {
                Assert.Null(transport.Manager.DeleteRouteScheduleItems(routeId, out var error));
                Assert.False(error.Status);
                Assert.Contains("routeId", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesConfiguredKeysOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new DeleteTransport("{}", apiKey: apiKey))
            {
                Assert.NotNull(transport.Manager.DeleteRouteScheduleItems(RouteId, out var error));
                Assert.Null(error);
                AssertDelete(transport, RouteId);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                if (string.IsNullOrEmpty(apiKey)) Assert.Empty(query.AllKeys);
                else Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"data\":[]}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void RetainsEmptyAndNullResponseMeanings(string json)
        {
            using (var transport = new DeleteTransport(json))
            {
                var result = transport.Manager.DeleteRouteScheduleItems(RouteId, out var error);
                Assert.Null(error);
                if (json == "null" || string.IsNullOrWhiteSpace(json)) Assert.Null(result);
                else Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertDelete(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("{\"data\":]}")]
        [InlineData("[]")]
        [InlineData("true")]
        public void InvalidJsonUsesTheExistingErrorShape(string json)
        {
            using (var transport = new DeleteTransport(json))
            {
                Assert.Null(transport.Manager.DeleteRouteScheduleItems(RouteId, out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertDelete(transport, RouteId);
            }
        }

        [Theory]
        [InlineData(404, true)]
        [InlineData(406, true)]
        [InlineData(500, true)]
        [InlineData(500, false)]
        public void HttpFailuresPreserveStructuredAndRawErrors(int status, bool streamContent)
        {
            var payload = status == 404 ? "{\"status\":false,\"code\":404}" :
                "{\"status\":false,\"code\":" + status.ToString(CultureInfo.InvariantCulture) +
                ",\"messages\":{\"route_id\":[\"Fixture rejected\"]}}";
            using (var transport = new DeleteTransport(payload, status, streamContent))
            {
                Assert.Null(transport.Manager.DeleteRouteScheduleItems(RouteId, out var error));
                Assert.False(error.Status);
                if (!streamContent) Assert.Equal(payload, Assert.Single(error.Messages["ErrorMessageContent"]));
                else if (status == 404) Assert.Equal(payload, Assert.Single(error.Messages["Response"]));
                else
                {
                    Assert.Equal(status, error.Code);
                    Assert.Equal("Fixture rejected", Assert.Single(error.Messages["route_id"]));
                }
                AssertDelete(transport, RouteId);
            }
        }

        [Theory]
        [InlineData("transport")]
        [InlineData("canceled")]
        public void TransportFailuresKeepErrorsAndDisposeContent(string failure)
        {
            using (var transport = new DeleteTransport("{}", failure: failure))
            {
                Assert.Null(transport.Manager.DeleteRouteScheduleItems(RouteId, out var error));
                Assert.False(error.Status);
                Assert.False(string.IsNullOrWhiteSpace(Assert.Single(error.Messages["Error"])));
                AssertDelete(transport, RouteId);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExistingAssignmentReadAndDeletionKeepTheirPaths(bool deleteAssignment)
        {
            var payload = deleteAssignment ? "{\"status\":false}" :
                "{\"data\":[{\"route_id\":\"fixture-route\",\"schedule_uid\":\"fixture-schedule\"}]}";
            using (var transport = new DeleteTransport(payload))
            {
                ResultResponse error;
                var result = deleteAssignment
                    ? transport.Manager.DeleteRouteSchedule(RouteId, out error)
                    : transport.Manager.GetRouteSchedule(RouteId, out error);
                Assert.Null(error);
                Assert.True(JToken.DeepEquals(Parse(payload), result));
                AssertCommon(transport);
                Assert.Equal(deleteAssignment ? HttpMethod.Delete : HttpMethod.Get, transport.Method);
                Assert.Equal(AssignmentPath + RouteId, transport.Uri.AbsolutePath);
                Assert.Null(transport.ContentType);
                if (deleteAssignment)
                {
                    Assert.Empty(transport.Body);
                    Assert.Equal(0L, transport.ContentLength);
                    Assert.False(transport.RequestStream.CanRead);
                }
                else Assert.Null(transport.Body);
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

        private static void AssertDelete(DeleteTransport transport, string routeId)
        {
            AssertCommon(transport);
            Assert.Equal(HttpMethod.Delete, transport.Method);
            Assert.Equal(AssignmentPath + Uri.EscapeDataString(routeId) + "/items", transport.Uri.AbsolutePath);
            Assert.Empty(transport.Body);
            Assert.Equal(0L, transport.ContentLength);
            Assert.Null(transport.ContentType);
            Assert.False(transport.RequestStream.CanRead);
            Assert.True(transport.CanBeCanceled);
        }

        private static void AssertCommon(DeleteTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? 0 : 1, query.Count);
            Assert.Equal(string.IsNullOrEmpty(transport.ApiKey) ? null : transport.ApiKey, query["api_key"]);
        }

        private sealed class DeleteTransport : IDisposable
        {
            private readonly string payload;
            private readonly int status;
            private readonly bool streamContent;
            private readonly string failure;
            private HttpResponseMessage response;
            internal readonly Route4MeManagerV5 Manager;
            internal readonly string ApiKey;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal byte[] Body;
            internal string ContentType;
            internal long? ContentLength;
            internal string Accept;
            internal bool CanBeCanceled;
            internal Stream RequestStream;

            internal DeleteTransport(string payload, int status = 200, bool streamContent = true,
                string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.status = status;
                this.streamContent = streamContent;
                this.failure = failure;
                ApiKey = apiKey;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-route-schedule-items-delete.invalid");
            }

            private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                RequestCount++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                CanBeCanceled = token.CanBeCanceled;
                if (request.Content != null)
                {
                    Body = await request.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    RequestStream = await request.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    ContentType = request.Content.Headers.ContentType?.ToString();
                    ContentLength = request.Content.Headers.ContentLength;
                }
                if (failure == "transport") throw new HttpRequestException("Fixture transport failed");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);
                response = new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = streamContent
                        ? (HttpContent)new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                        : new StringContent(payload, Encoding.UTF8, "application/json")
                };
                return response;
            }

            public void Dispose() { response?.Dispose(); Client?.Dispose(); }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly DeleteTransport owner;
                internal FakeHandler(DeleteTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }
    }
}
