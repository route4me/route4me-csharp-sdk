using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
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
    public class TeamMemberRawTests
    {
        private const string UsersPath = "/modules/api/v5.0/team/users/";
        private const long UserId = 9007199254740993L;

        [Theory]
        [InlineData("true", JTokenType.Boolean)]
        [InlineData("false", JTokenType.Boolean)]
        [InlineData("0", JTokenType.Integer)]
        [InlineData("14", JTokenType.Integer)]
        [InlineData("null", JTokenType.Null)]
        public void PreservesPublishedBooleanNumericAndNullVariants(string field, JTokenType type)
        {
            var json = "{\"member_id\":42,\"member_first_name\":\"Fixture\",\"display_max_routes_future_days\":" + field + "}";
            using (var transport = new MemberTransport(json))
            {
                var result = transport.Manager.GetTeamMemberByIdRaw(42, out var error);
                Assert.Null(error);
                Assert.Equal(type, result["display_max_routes_future_days"].Type);
                Assert.True(JToken.DeepEquals(Parse(json), result));
                AssertRequest(transport, "42");
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void RetainsCompleteMemberFieldsAndInvariantPath(string cultureName)
        {
            const string json = "{\"member_id\":9007199254740993,\"OWNER_MEMBER_ID\":9223372036854775807," +
                "\"member_first_name\":\"Café 日本語\",\"display_max_routes_future_days\":true," +
                "\"READONLY_USER\":false,\"member_picture\":null,\"driving_rate\":0," +
                "\"date_of_birth\":\"2100-01-01T10:15:30+02:00\",\"allowed_submember_types\":[]," +
                "\"custom_data\":{\"amount\":0.1234567890123456789012345678,\"values\":[false,0,null,{},[]]}," +
                "\"future\":{\"timestamp\":\"2100-01-01T00:00:00Z\"}}";
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                using (var transport = new MemberTransport(json))
                {
                    var result = transport.Manager.GetTeamMemberByIdRaw(UserId, out var error);
                    Assert.Null(error);
                    Assert.True(JToken.DeepEquals(Parse(json), result));
                    Assert.Equal(UserId, (long)result["member_id"]);
                    Assert.Equal(long.MaxValue, (long)result["OWNER_MEMBER_ID"]);
                    Assert.Equal(JTokenType.String, result["date_of_birth"].Type);
                    Assert.Equal(JTokenType.String, result["future"]["timestamp"].Type);
                    Assert.Equal(0.1234567890123456789012345678m, (decimal)result["custom_data"]["amount"]);
                    Assert.Null(result["data"]);
                    AssertRequest(transport, "9007199254740993");
                    Assert.True(transport.ResponseStream.IsDisposed);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData(0L, "0")]
        [InlineData(-1L, "-1")]
        [InlineData(long.MinValue, "-9223372036854775808")]
        [InlineData(long.MaxValue, "9223372036854775807")]
        [InlineData(2147483648L, "2147483648")]
        public void LeavesIntegerRangeValidationToTheApi(long id, string expected)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
                culture.NumberFormat.NegativeSign = "negative";
                CultureInfo.CurrentCulture = culture;
                using (var transport = new MemberTransport("{}"))
                {
                    Assert.Empty(transport.Manager.GetTeamMemberByIdRaw(id, out var error));
                    Assert.Null(error);
                    AssertRequest(transport, expected);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Theory]
        [InlineData("fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData(null)]
        [InlineData("")]
        public void EncodesTheKeyOnceAndOmitsAbsentKeys(string apiKey)
        {
            using (var transport = new MemberTransport("{}", apiKey: apiKey))
            {
                Assert.Empty(transport.Manager.GetTeamMemberByIdRaw(42, out var error));
                Assert.Null(error);
                AssertRequest(transport, "42", apiKey);
            }
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        public void PreservesEmptyAndNullResponses(string json)
        {
            using (var transport = new MemberTransport(json))
            {
                var result = transport.Manager.GetTeamMemberByIdRaw(42, out var error);
                Assert.Null(error);
                if (json == "{}") Assert.Empty(result);
                else Assert.Null(result);
                AssertRequest(transport, "42");
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Theory]
        [InlineData("403")]
        [InlineData("406")]
        [InlineData("500")]
        [InlineData("transport")]
        [InlineData("canceled")]
        [InlineData("malformed")]
        [InlineData("array")]
        [InlineData("scalar")]
        public void PreservesTheExistingGetAndParseErrorShape(string failure)
        {
            var json = failure == "array" ? "[]" : failure == "scalar" ? "42" : "{\"invalid\":]}";
            using (var transport = new MemberTransport(json, failure: failure))
            {
                Assert.Null(transport.Manager.GetTeamMemberByIdRaw(42, out var error));
                Assert.False(error.Status);
                var message = Assert.Single(error.Messages["Error"]);
                Assert.False(string.IsNullOrEmpty(message));
                if (failure == "403" || failure == "406" || failure == "500") Assert.Contains(failure, message);
                if (failure == "transport") Assert.Contains("Fixture transport failed", message);
                if (failure == "malformed" || failure == "array" || failure == "scalar")
                    Assert.True(transport.ResponseStream.IsDisposed);
                AssertRequest(transport, "42");
            }
        }

        [Theory]
        [InlineData("14", true)]
        [InlineData("0", true)]
        [InlineData("null", true)]
        [InlineData("true", false)]
        [InlineData("false", false)]
        public void ExistingTypedLookupKeepsItsWireAndIntegerContract(string field, bool supported)
        {
            var json = "{\"member_id\":42,\"member_first_name\":\"Fixture\",\"display_max_routes_future_days\":" + field + "}";
            using (var transport = new MemberTransport(json))
            {
                var parameters = new Route4MeManagerV5.MemberQueryParameters { UserId = "42" };
                var result = transport.Manager.GetTeamMemberById(parameters, out var error);
                if (supported)
                {
                    Assert.Null(error);
                    Assert.Equal(42, result.MemberId);
                    Assert.Equal("Fixture", result.MemberFirstName);
                    Assert.Equal(field == "null" ? (int?)null : int.Parse(field, CultureInfo.InvariantCulture),
                        result.DisplayMaxRoutesFutureDays);
                }
                else
                {
                    Assert.Null(result);
                    Assert.False(error.Status);
                    Assert.NotEmpty(error.Messages["Error"]);
                }
                Assert.Equal("42", parameters.UserId);
                AssertRequest(transport, "42", legacy: true);
                Assert.True(transport.ResponseStream.IsDisposed);
            }
        }

        [Fact]
        public void ExistingTypedLookupKeepsItsMissingIdGuard()
        {
            using (var transport = new MemberTransport("{}"))
            {
                Assert.Null(transport.Manager.GetTeamMemberById(null, out var error));
                Assert.False(error.Status);
                Assert.Contains("UserId", Assert.Single(error.Messages["Error"]));
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.RequestCount);
            }
        }

        [Fact]
        public void ExistingPublicResponseMetadataRemainsUnchanged()
        {
            Assert.NotNull(typeof(TeamResponse).GetCustomAttribute<DataContractAttribute>());
            var property = typeof(TeamResponse).GetProperty(nameof(TeamResponse.DisplayMaxRoutesFutureDays));
            Assert.Equal(typeof(int?), property.PropertyType);
            var attribute = property.GetCustomAttribute<DataMemberAttribute>();
            Assert.Equal("display_max_routes_future_days", attribute.Name);
            Assert.False(attribute.EmitDefaultValue);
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

        private static void AssertRequest(MemberTransport transport, string id, string apiKey = "fixture-key",
            bool legacy = false)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.RequestCount);
            Assert.Equal("https://wh.route4me.com", transport.Authority);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal(UsersPath + id, transport.Uri.AbsolutePath);
            Assert.Equal(string.Empty, transport.Uri.Fragment);
            Assert.False(transport.HasBody);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal((string.IsNullOrEmpty(apiKey) ? 0 : 1) + (legacy ? 1 : 0), query.Count);
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? null : apiKey, query["api_key"]);
            if (!string.IsNullOrEmpty(apiKey)) Assert.Equal(new[] { apiKey }, query.GetValues("api_key"));
            Assert.Equal(legacy ? id : null, query["user_id"]);
            Assert.Equal("application/json", transport.Accept);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.True(transport.CanBeCanceled);
        }

        private sealed class MemberTransport : IDisposable
        {
            private readonly string payload;
            private readonly string failure;
            private HttpResponseMessage response;
            internal Route4MeManagerV5 Manager;
            internal HttpClient Client;
            internal int AcquireCount;
            internal int RequestCount;
            internal string Authority;
            internal Uri Uri;
            internal HttpMethod Method;
            internal string Accept;
            internal bool HasBody;
            internal bool CanBeCanceled;
            internal TrackingStream ResponseStream;

            internal MemberTransport(string payload, string failure = null, string apiKey = "fixture-key")
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManagerV5(apiKey, Acquire);
            }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                Client = HttpClientHolderManager.CreateHttpClient(authority, new FakeHandler(this));
                return new HttpClientHolder(Client, "offline-team-member-raw.invalid");
            }

            private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                Accept = request.Headers.Accept.ToString();
                HasBody = request.Content != null;
                CanBeCanceled = cancellationToken.CanBeCanceled;
                if (failure == "transport")
                    return Task.FromException<HttpResponseMessage>(new HttpRequestException("Fixture transport failed"));
                if (failure == "canceled")
                    return Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true));
                var status = int.TryParse(failure, out var code) ? (HttpStatusCode)code : HttpStatusCode.OK;
                ResponseStream = new TrackingStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(status) { Content = new StreamContent(ResponseStream) };
                return Task.FromResult(response);
            }

            public void Dispose()
            {
                response?.Dispose();
                Client?.Dispose();
            }

            private sealed class FakeHandler : HttpMessageHandler
            {
                private readonly MemberTransport owner;
                internal FakeHandler(MemberTransport owner) { this.owner = owner; }
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                    CancellationToken cancellationToken) => owner.SendAsync(request, cancellationToken);
            }
        }

        private sealed class TrackingStream : MemoryStream
        {
            internal TrackingStream(byte[] bytes) : base(bytes) { }
            internal bool IsDisposed;
            protected override void Dispose(bool disposing)
            {
                if (disposing) IsDisposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
