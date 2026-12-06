using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class AutomaticTerritoriesJobCreateTests
    {
        private const string FixtureKey = "synthetic +&?=/ key 日本語";
        private const string RequestPath = "/modules/api/v5.0/automatic-territories";
        private const string DefaultPayload = "{\"addresses\":[],\"mode\":0,\"params\":[]}";
        private const string StatusLocation = "/modules/api/v5.0/automatic-territories/job-tracker/status/job";

        [Fact]
        public void DefaultsToModeZeroAndAnEmptyParametersArray()
        {
            using (var transport = new CreateTransport(HttpStatusCode.Accepted, "", "fixture-job", StatusLocation))
            {
                var input = JArray.Parse("[{\"id\":\"point-1\",\"lat\":0,\"lng\":0.25}]");
                var reply = transport.Manager.CreateAutomaticTerritoriesJob(input, out var error);

                Assert.Null(error);
                Assert.Equal("fixture-job", reply.JobId);
                Assert.Equal(StatusLocation, reply.Location);
                Assert.Equal(HttpStatusCode.Accepted, reply.StatusCode);
                Assert.Equal(string.Empty, reply.RawBody);
                Assert.Null(input.Parent);
                AssertRequest(transport, "{\"addresses\":[{\"id\":\"point-1\",\"lat\":0,\"lng\":0.25}],\"mode\":0,\"params\":[]}");
            }
        }

        [Fact]
        public void SendsPreciseAddressValuesAndModeParametersWithoutMutatingTheInput()
        {
            using (var transport = new CreateTransport(HttpStatusCode.Accepted, "[]", "fixture-job"))
            {
                var addresses = new JArray(new JObject
                {
                    ["id"] = 9007199254740993L,
                    ["lat"] = 0,
                    ["lng"] = -121.987654321987654321m,
                    ["other"] = "omit"
                });
                var parameters = new JArray(2, "param 雪", 0.1234567890123456789012345678m);
                var reply = transport.Manager.CreateAutomaticTerritoriesJob(addresses, out var error, 1, parameters);

                Assert.Null(error);
                Assert.Equal("[]", reply.RawBody);
                Assert.Null(addresses.Parent);
                Assert.Null(parameters.Parent);
                Assert.Equal("omit", addresses[0]["other"].Value<string>());
                AssertRequest(transport,
                    "{\"addresses\":[{\"id\":9007199254740993,\"lat\":0,\"lng\":-121.987654321987654321}]," +
                    "\"mode\":1,\"params\":[2,\"param 雪\",0.1234567890123456789012345678]}");
                Assert.Contains("-121.987654321987654321", transport.Payload);
                Assert.Contains("0.1234567890123456789012345678", transport.Payload);
            }
        }

        [Fact]
        public void EmptyPointArrayIsSentAndMissingAcknowledgmentFieldsRemainAbsent()
        {
            using (var transport = new CreateTransport(HttpStatusCode.Accepted, ""))
            {
                var reply = transport.Manager.CreateAutomaticTerritoriesJob(new JArray(), out var error);

                Assert.Null(error);
                Assert.Null(reply.JobId);
                Assert.Null(reply.Location);
                Assert.Equal(string.Empty, reply.RawBody);
                AssertRequest(transport, DefaultPayload);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Accepted, "header-job", "accepted", "header-job")]
        [InlineData(HttpStatusCode.Accepted, "header-job", "{\"job_id\":\"body-job\"}", "header-job")]
        [InlineData(HttpStatusCode.Accepted, null, "{\"job_id\":\"body-job\"}", "body-job")]
        [InlineData(HttpStatusCode.Accepted, null, "opaque response", null)]
        [InlineData(HttpStatusCode.OK, null, "{\"job_id\":\"body-job\",\"other\":[null,{},[]]}", "body-job")]
        [InlineData(HttpStatusCode.OK, "header-job", "", "header-job")]
        [InlineData(HttpStatusCode.OK, null, "{}", null)]
        [InlineData(HttpStatusCode.OK, null, "null", null)]
        public void PreservesAcknowledgmentBodyAndUsesTheHeaderBeforeTheJsonFallback(HttpStatusCode status,
            string headerJobId, string body, string expectedJobId)
        {
            using (var transport = new CreateTransport(status, body, headerJobId,
                "https://redirect.invalid/status/opaque"))
            {
                var reply = transport.Manager.CreateAutomaticTerritoriesJob(new JArray(), out var error);

                Assert.Null(error);
                Assert.Equal(status, reply.StatusCode);
                Assert.Equal(expectedJobId, reply.JobId);
                Assert.Equal("https://redirect.invalid/status/opaque", reply.Location);
                Assert.Equal(body, reply.RawBody);
                AssertRequest(transport, DefaultPayload);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("not JSON")]
        [InlineData("{\"job_id\":42}")]
        [InlineData("[]")]
        public void A200WithoutAHeaderRequiresAValidJsonAcknowledgment(string body)
        {
            using (var transport = new CreateTransport(HttpStatusCode.OK, body))
            {
                Assert.Null(transport.Manager.CreateAutomaticTerritoriesJob(new JArray(), out var error));
                AssertError(error, "Automatic territories job creation returned an invalid acknowledgment.");
                AssertRequest(transport, DefaultPayload);
            }
        }

        [Fact]
        public void MissingAddressArrayFailsBeforeTransport()
        {
            using (var transport = new CreateTransport(HttpStatusCode.Accepted, ""))
            {
                Assert.Null(transport.Manager.CreateAutomaticTerritoriesJob(null, out var error));
                AssertError(error, "addresses");
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData("[null]")]
        [InlineData("[false]")]
        [InlineData("[{}]")]
        [InlineData("[{\"id\":true,\"lat\":0,\"lng\":1}]")]
        [InlineData("[{\"id\":\"point\",\"lat\":\"0\",\"lng\":1}]")]
        [InlineData("[{\"id\":\"point\",\"lat\":0}]")]
        [InlineData("[{\"id\":\"point\",\"lat\":0,\"lng\":null}]")]
        [InlineData("[{\"id\":\"point\",\"lat\":NaN,\"lng\":1}]")]
        public void MalformedAddressFailsBeforeTransport(string addresses)
        {
            using (var transport = new CreateTransport(HttpStatusCode.Accepted, ""))
            {
                Assert.Null(transport.Manager.CreateAutomaticTerritoriesJob(JArray.Parse(addresses), out var error));
                AssertError(error, "Each address must contain a string or numeric id and finite numeric lat and lng.");
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Created)]
        [InlineData(HttpStatusCode.SeeOther)]
        [InlineData(HttpStatusCode.TemporaryRedirect)]
        [InlineData(HttpStatusCode.Conflict)]
        [InlineData(HttpStatusCode.InternalServerError)]
        public void UnexpectedHttpResponsesAreReportedWithoutFollowingLocation(HttpStatusCode status)
        {
            using (var transport = new CreateTransport(status, FixtureKey, location: "https://redirect.invalid/"))
            {
                Assert.Null(transport.Manager.CreateAutomaticTerritoriesJob(new JArray(), out var error));
                var code = ((int)status).ToString(CultureInfo.InvariantCulture);
                AssertError(error, $"Automatic territories job creation request failed (HTTP {code}).");
                AssertRequest(transport, DefaultPayload);
            }
        }

        [Theory]
        [InlineData("send", "failed.")]
        [InlineData("body", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void TransportErrorsDoNotEchoRequestDetails(string failure, string expectedError)
        {
            using (var transport = new CreateTransport(HttpStatusCode.Accepted, "{}", failure: failure))
            {
                Assert.Null(transport.Manager.CreateAutomaticTerritoriesJob(new JArray(), out var error));
                AssertError(error, "Automatic territories job creation request " + expectedError);
                AssertRequest(transport, DefaultPayload);
            }
        }

        [Fact]
        public void MissingManagerKeyDoesNotAddAQueryParameter()
        {
            using (var transport = new CreateTransport(HttpStatusCode.Accepted, "", "fixture-job", key: null))
            {
                Assert.NotNull(transport.Manager.CreateAutomaticTerritoriesJob(new JArray(), out var error));
                Assert.Null(error);
                AssertRequest(transport, DefaultPayload, key: null);
            }
        }

        private static void AssertError(ResultResponse error, string expected)
        {
            Assert.NotNull(error);
            Assert.False(error.Status);
            var message = Assert.Single(error.Messages["Error"]);
            Assert.Contains(expected, message);
            Assert.DoesNotContain(FixtureKey, message);
        }

        private static void AssertRequest(CreateTransport transport, string expectedPayload, string key = FixtureKey)
        {
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("https://wh.route4me.com", transport.RequestUri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(RequestPath, transport.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, transport.RequestUri.Fragment);
            Assert.Equal("application/json", transport.ContentType);
            Assert.False(transport.HasAuthorization);
            Assert.True(transport.CanCancel);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.ClientTimeout);
            Assert.True(JToken.DeepEquals(JToken.Parse(expectedPayload), JToken.Parse(transport.Payload)));
            var query = HttpUtility.ParseQueryString(transport.RequestUri.Query);
            if (key == null) Assert.Empty(query.AllKeys);
            else
            {
                Assert.Equal("api_key", Assert.Single(query.AllKeys));
                Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
            }
        }

        private sealed class CreateTransport : HttpMessageHandler
        {
            private readonly HttpStatusCode status;
            private readonly string body;
            private readonly string jobId;
            private readonly string location;
            private readonly string failure;
            private readonly HttpClient client;
            internal Route4MeManagerV5 Manager { get; }
            internal TimeSpan ClientTimeout => client.Timeout;
            internal int RequestCount;
            internal Uri RequestUri;
            internal HttpMethod Method;
            internal string ContentType;
            internal string Payload;
            internal bool HasAuthorization;
            internal bool CanCancel;

            internal CreateTransport(HttpStatusCode status, string body, string jobId = null, string location = null,
                string failure = null, string key = FixtureKey)
            {
                this.status = status;
                this.body = body;
                this.jobId = jobId;
                this.location = location;
                this.failure = failure;
                client = new HttpClient(this, false)
                {
                    BaseAddress = new Uri("https://wh.route4me.com"),
                    Timeout = TimeSpan.FromMinutes(30)
                };
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                Manager = new Route4MeManagerV5(key,
                    _ => throw new InvalidOperationException("Unexpected use of the redirecting transport."),
                    null, automaticTerritoriesCreateClient: client);
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                RequestUri = request.RequestUri;
                Method = request.Method;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Payload = request.Content == null ? null :
                    await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                HasAuthorization = request.Headers.Authorization != null;
                CanCancel = cancellationToken.CanBeCanceled;
                var detail = request.RequestUri.ToString();
                if (failure == "send") throw new HttpRequestException(detail);
                if (failure == "timeout") throw new TaskCanceledException(detail);

                var response = new HttpResponseMessage(status)
                {
                    Content = failure == "body"
                        ? (HttpContent)new UnreadableContent(detail)
                        : new StringContent(body, Encoding.UTF8, "application/json")
                };
                if (location != null) response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
                if (jobId != null) response.Headers.TryAddWithoutValidation("x-JoB-Id", jobId);
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) client.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class UnreadableContent : HttpContent
        {
            private readonly string detail;

            internal UnreadableContent(string detail)
            {
                this.detail = detail;
            }

            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                return Task.FromException(new IOException(detail));
            }

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
