using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class MemberFormNullTests
    {
        [Theory]
        [InlineData(false, null)]
        [InlineData(false, "")]
        [InlineData(false, "json &+ value")]
        [InlineData(true, null)]
        [InlineData(true, "")]
        [InlineData(true, "json &+ value")]
        public void BuildsMemberFormsWithNullEmptyOrEscapedOptionalStrings(bool registration, string format)
        {
            using (var handler = new FormHandler())
            using (var client = new HttpClient(handler) { BaseAddress = new Uri("https://offline.invalid/") })
            {
                var manager = new Route4MeManager("fixture", _ => new HttpClientHolder(client, "offline.invalid"));
                var parameters = new MemberParameters
                {
                    StrEmail = "fixture+test@example.invalid", StrPassword = "fixture &=+ value", Format = format
                };
                string error;
                var result = registration
                    ? manager.UserRegistration(parameters, out error)
                    : manager.UserAuthentication(parameters, out error);

                Assert.NotNull(result);
                Assert.Equal(string.Empty, error);
                Assert.Equal(HttpMethod.Post, handler.Method);
                Assert.Equal("application/x-www-form-urlencoded", handler.ContentType);
                var form = HttpUtility.ParseQueryString(handler.Body);
                Assert.Equal("fixture+test@example.invalid", form["strEmail"]);
                Assert.Equal(format ?? string.Empty, form["format"]);
                if (registration)
                {
                    foreach (var name in new[] { "strIndustry", "strFirstName", "strLastName", "device_type", "strPassword_1", "strPassword_2" })
                        Assert.Equal(string.Empty, form[name]);
                    Assert.Equal("0", form["chkTerms"]);
                }
                else
                {
                    Assert.Equal("fixture &=+ value", form["strPassword"]);
                }
            }
        }

        private sealed class FormHandler : HttpMessageHandler
        {
            internal HttpMethod Method;
            internal string ContentType;
            internal string Body;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Method = request.Method;
                ContentType = request.Content.Headers.ContentType.MediaType;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
            }
        }
    }
}
