using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class WebinarRegistrationTests
    {
        private const string WebinarPath = "/actions/webinar_register.php";

        [Theory]
        [InlineData("Café & Sons")]
        [InlineData("")]
        public void SendsThePublishedFormAndPreservesTheFullResponse(string companyName)
        {
            const string json = "{\"status\":true,\"extra\":{\"unmodeled\":42}}\r\n";
            var parameters = Registration();
            parameters.CompanyName = companyName;
            using (var transport = new WebinarTransport(json))
            {
                Assert.Equal(json, transport.Manager.RegisterForWebinar(parameters, out var error));
                Assert.Empty(error);
                AssertWebinarPost(transport);

                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Single(query.AllKeys);
                Assert.Equal("fixture-key", Assert.Single(query.GetValues("api_key")));

                var form = HttpUtility.ParseQueryString(transport.Body);
                Assert.Equal(7, form.Count);
                Assert.Equal(parameters.EmailAddress, form["email_address"]);
                Assert.Equal(parameters.FirstName, form["first_name"]);
                Assert.Equal(parameters.LastName, form["last_name"]);
                Assert.Equal(parameters.PhoneNumber, form["phone_number"]);
                Assert.Equal(companyName, form["company_name"]);
                Assert.Equal("4294967296", form["member_id"]);
                Assert.Equal(parameters.WebinarDate, form["webinar_date"]);
                Assert.Null(form["webiinar_date"]);
                Assert.Null(form["api_key"]);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("key +&=/?# ü")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheQueryKeyOnceAndOmitsAnUnsetKey(string apiKey)
        {
            using (var transport = new WebinarTransport("registered", apiKey: apiKey))
            {
                Assert.Equal("registered", transport.Manager.RegisterForWebinar(Registration(), out var error));
                Assert.Empty(error);
                AssertWebinarPost(transport);

                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                if (string.IsNullOrEmpty(apiKey))
                    Assert.Empty(query.AllKeys);
                else
                    Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));
            }
        }

        [Theory]
        [InlineData(200, " Confirmation – accepted \r\n")]
        [InlineData(200, "{\"status\":false,\"message\":\"Registration declined\"}")]
        [InlineData(200, "")]
        [InlineData(204, null)]
        public void PreservesTextAndUninterpretedApplicationStatus(int status, string payload)
        {
            using (var transport = new WebinarTransport(payload, status))
            {
                Assert.Equal(payload ?? string.Empty,
                    transport.Manager.RegisterForWebinar(Registration(), out var error));
                Assert.Empty(error);
                AssertWebinarPost(transport);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RejectsMissingParametersBeforeAcquiringTransport(bool missingObject)
        {
            var parameters = missingObject ? null : Registration();
            if (parameters != null) parameters.WebinarDate = null;
            using (var transport = new WebinarTransport(null))
            {
                Assert.Null(transport.Manager.RegisterForWebinar(parameters, out var error));
                Assert.Equal("The webinar contact fields, member ID and webinar date are required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData(400, "Webinar registration failed (HTTP 400).")]
        [InlineData(429, "Webinar registration failed (HTTP 429).")]
        public void ReportsHttpFailuresWithoutEchoingTheRequestOrResponse(int status, string expectedError)
        {
            using (var transport = new WebinarTransport("private-response-fixture", status))
            {
                Assert.Null(transport.Manager.RegisterForWebinar(Registration(), out var error));
                Assert.Equal(expectedError, error);
                AssertWebinarPost(transport);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("unavailable")]
        [InlineData("canceled")]
        public void ReportsTransportFailuresWithoutRetrying(string failure)
        {
            using (var transport = new WebinarTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.RegisterForWebinar(Registration(), out var error));
                Assert.Equal("Webinar registration request failed.", error);
                AssertWebinarPost(transport);
            }
        }

        [Fact]
        public void ExistingUserAuthenticationStillUsesItsOriginalRequestAndTypedResponse()
        {
            using (var transport = new WebinarTransport("{\"status\":true,\"member_id\":29}"))
            {
                var response = transport.Manager.UserAuthentication(new MemberParameters
                {
                    StrEmail = "example+member@example.invalid",
                    StrPassword = "fixture-password",
                    Format = "json"
                }, out var error);

                Assert.Empty(error);
                Assert.True(response.Status.GetValueOrDefault());
                Assert.Equal(29, response.MemberId);
                Assert.Equal(1, transport.SendCount);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal("/actions/authenticate.php", transport.Uri.AbsolutePath);
                Assert.Equal("application/x-www-form-urlencoded", transport.ContentType);
                var form = HttpUtility.ParseQueryString(transport.Body);
                Assert.Equal(3, form.Count);
                Assert.Equal("example+member@example.invalid", form["strEmail"]);
                Assert.Equal("fixture-password", form["strPassword"]);
                Assert.Equal("json", form["format"]);
            }
        }

        private static WebinarRegistrationParameters Registration()
        {
            return new WebinarRegistrationParameters
            {
                EmailAddress = "registrant+demo@example.invalid",
                FirstName = "Zoë",
                LastName = "One & Two",
                PhoneNumber = "+1 555 0100",
                CompanyName = "Example Co.",
                MemberId = 4294967296,
                WebinarDate = "2040-01-31 14:15:00"
            };
        }

        private static void AssertWebinarPost(WebinarTransport transport)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(WebinarPath, transport.Uri.AbsolutePath);
            Assert.Equal(HttpMethod.Post, transport.Method);
            Assert.Equal("application/x-www-form-urlencoded", transport.ContentType);
            Assert.True(transport.WasCancellable);
        }

        private sealed class WebinarTransport : HttpMessageHandler
        {
            private readonly HttpClient client;
            private readonly string payload;
            private readonly int status;
            private readonly string failure;
            private HttpResponseMessage response;

            internal Route4MeManager Manager { get; }
            internal int AcquireCount { get; private set; }
            internal int SendCount { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string Body { get; private set; }
            internal string ContentType { get; private set; }
            internal bool WasCancellable { get; private set; }
            internal MemoryStream ResponseStream { get; private set; }

            internal WebinarTransport(string payload, int status = 200, string apiKey = "fixture-key",
                string failure = null)
            {
                this.payload = payload;
                this.status = status;
                this.failure = failure;
                client = new HttpClient(this, false) { BaseAddress = new Uri("https://api.route4me.com") };
                Manager = new Route4MeManager(apiKey, authority =>
                {
                    AcquireCount++;
                    Authority = authority;
                    return new HttpClientHolder(client, "offline-webinar.invalid");
                });
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                SendCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                ContentType = request.Content?.Headers.ContentType?.MediaType;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                WasCancellable = cancellationToken.CanBeCanceled;
                if (failure == "unavailable") throw new HttpRequestException("private-response-fixture");
                if (failure == "canceled") throw new OperationCanceledException(new CancellationToken(true));

                response = new HttpResponseMessage((HttpStatusCode)status);
                if (payload != null)
                {
                    ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                    response.Content = new StreamContent(ResponseStream);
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
