using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaParticipantTableTests
    {
        private const string FixtureKey = "synthetic OA +/?&#雪";
        private const string ParticipantPath = "/api/v1/user/participants/plain";
        private const string ConnectionPath = "/api/v1/user/telematics-connections";

        [Theory]
        [InlineData(null, null)]
        [InlineData("0", null)]
        [InlineData(null, "100")]
        [InlineData("0", "0")]
        [InlineData("9007199254740993", "100")]
        [InlineData("18446744073709551615", "18446744073709551615")]
        public void ReadsOneParticipantListWithOnlyExplicitPagination(string offset, string limit)
        {
            const string body = "{\"data\":[{\"user_id\":9007199254740993,\"note\":\"fixture 北\"}]," +
                "\"metadata\":{\"next\":\"https://example.invalid/pagination\",\"total\":1}}";
            using (var transport = new TableTransport(body))
            {
                var response = transport.Manager.ListOaParticipants(out var error, ToNullableUlong(offset),
                    ToNullableUlong(limit));

                Assert.Empty(error);
                Assert.Equal(9007199254740993L, response["data"][0]["user_id"].Value<long>());
                Assert.Equal("fixture 北", response["data"][0]["note"].Value<string>());
                Assert.Equal(1, response["metadata"]["total"].Value<int>());
                Assert.Equal("https://example.invalid/pagination", response["metadata"]["next"].Value<string>());
                var query = AssertRequest(transport, HttpMethod.Get, ParticipantPath);
                Assert.False(transport.HasContent);
                Assert.Equal(1 + (offset == null ? 0 : 1) + (limit == null ? 0 : 1), query.Count);
                if (offset != null) Assert.Equal(offset, Assert.Single(query.GetValues("offset")));
                if (limit != null) Assert.Equal(limit, Assert.Single(query.GetValues("limit")));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PreservesEveryTableFieldAndUsesOnlyTheThreeMultipartFields(bool connections)
        {
            const string body = "{\"data\":[{\"when\":\"2030-01-02T03:04:05Z\"," +
                "\"ratio\":0.1234567890123456789012345678,\"flag\":false,\"unknown\":[null,0,{},[],\"北\"]}]," +
                "\"recordsTotal\":9007199254740993,\"recordsFiltered\":0,\"draw\":17,\"extra\":{\"enabled\":false}}";
            using (var transport = new TableTransport(body))
            {
                var response = ReadTable(transport.Manager, connections, 17, 0, 30, out var error);

                Assert.Empty(error);
                Assert.Equal(9007199254740993L, response["recordsTotal"].Value<long>());
                Assert.Equal(0, response["recordsFiltered"].Value<int>());
                Assert.Equal(17, response["draw"].Value<int>());
                Assert.False(response["extra"]["enabled"].Value<bool>());
                Assert.Equal(JTokenType.String, response["data"][0]["when"].Type);
                Assert.Equal(0.1234567890123456789012345678m, response["data"][0]["ratio"].Value<decimal>());
                Assert.False(response["data"][0]["flag"].Value<bool>());
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,0,{},[],\"北\"]"), response["data"][0]["unknown"]));
                AssertTableForm(transport, connections, "17", "0", "30");
            }
        }

        [Theory]
        [InlineData(false, "0", "0", "0")]
        [InlineData(true, "0", "0", "0")]
        [InlineData(false, "9007199254740993", "9223372036854775807", "-1")]
        [InlineData(true, "9007199254740993", "9223372036854775807", "-1")]
        public void KeepsExplicitZeroAndIntegerValuesInTheirOriginalFormFields(bool connections, string draw,
            string start, string length)
        {
            using (var transport = new TableTransport("{\"data\":[]}"))
            {
                Assert.NotNull(ReadTable(transport.Manager, connections, ToLong(draw), ToLong(start), ToLong(length),
                    out var error));

                Assert.Empty(error);
                AssertTableForm(transport, connections, draw, start, length);
            }
        }

        [Theory]
        [InlineData(false, 302)]
        [InlineData(true, 307)]
        [InlineData(false, 401)]
        [InlineData(true, 403)]
        [InlineData(false, 422)]
        [InlineData(true, 500)]
        public void ReportsFixedHttpErrorsWithNoRedirectOrRepeat(bool connections, int status)
        {
            using (var transport = new TableTransport("fixture private response", status))
            {
                Assert.Null(ReadTable(transport.Manager, connections, 1, 0, 30, out var error));

                var operation = connections ? "OA telematics connection table" : "OA participant table";
                Assert.Equal(operation + " request failed (HTTP " + status.ToString(CultureInfo.InvariantCulture) + ").",
                    error);
                AssertTableForm(transport, connections, "1", "0", "30");
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresAnApiKeyBeforeSendingEitherRequestMethod(string key)
        {
            using (var transport = new TableTransport("{}", key: key))
            {
                Assert.Null(transport.Manager.ListOaParticipants(out var listError));
                Assert.Null(transport.Manager.GetOaParticipantsTable(1, 0, 30, out var participantError));
                Assert.Null(transport.Manager.GetOaTelematicsConnectionsTable(1, 0, 30, out var connectionError));
                Assert.Equal("A Route4Me API key is required.", listError);
                Assert.Equal(listError, participantError);
                Assert.Equal(listError, connectionError);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(false, "", 200)]
        [InlineData(true, "null", 200)]
        [InlineData(true, null, 204)]
        public void RetainsEmptyAndJsonNullSuccess(bool connections, string body, int status)
        {
            using (var transport = new TableTransport(body, status))
            {
                Assert.Null(ReadTable(transport.Manager, connections, 1, 0, 30, out var error));

                Assert.Empty(error);
                AssertTableForm(transport, connections, "1", "0", "30");
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"fixture private response\":")]
        public void ReportsFixedParsingErrorsForUnexpectedTableResponses(string body)
        {
            using (var transport = new TableTransport(body))
            {
                Assert.Null(transport.Manager.GetOaTelematicsConnectionsTable(1, 0, 30, out var error));

                Assert.Equal("OA telematics connection table response was not a JSON object.", error);
                AssertTableForm(transport, true, "1", "0", "30");
            }
        }

        [Theory]
        [InlineData("network", "failed.")]
        [InlineData("timeout", "was canceled or timed out.")]
        public void ReturnsFixedTransportErrorsWithoutAnExtraPost(string failure, string suffix)
        {
            using (var transport = new TableTransport(null, failure: failure))
            {
                Assert.Null(transport.Manager.GetOaParticipantsTable(1, 0, 30, out var error));

                Assert.Equal("OA participant table request " + suffix, error);
                AssertTableForm(transport, false, "1", "0", "30");
            }
        }

        private static JObject ReadTable(Route4MeManager manager, bool connections, long draw, long start, long length,
            out string error)
        {
            return connections
                ? manager.GetOaTelematicsConnectionsTable(draw, start, length, out error)
                : manager.GetOaParticipantsTable(draw, start, length, out error);
        }

        private static ulong? ToNullableUlong(string value)
        {
            return value == null ? (ulong?)null : ulong.Parse(value, CultureInfo.InvariantCulture);
        }

        private static long ToLong(string value)
        {
            return long.Parse(value, CultureInfo.InvariantCulture);
        }

        private static System.Collections.Specialized.NameValueCollection AssertRequest(TableTransport transport,
            HttpMethod method, string path)
        {
            Assert.Equal(1, transport.Sends);
            Assert.Equal(method, transport.Method);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(FixtureKey, Assert.Single(query.GetValues("api_key")));
            return query;
        }

        private static void AssertTableForm(TableTransport transport, bool connections, string draw, string start,
            string length)
        {
            var query = AssertRequest(transport, HttpMethod.Post, connections ? ConnectionPath : ParticipantPath);
            Assert.Single(query.AllKeys);
            Assert.True(transport.HasContent);
            Assert.True(transport.HasCancellationToken);
            Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            Assert.Equal("multipart/form-data", transport.MediaType);
            Assert.False(string.IsNullOrEmpty(transport.Boundary));
            Assert.Contains("--" + transport.Boundary + "--", transport.SerializedForm);
            Assert.Equal(3, transport.Form.Count);
            Assert.Equal(draw, transport.Form["draw"]);
            Assert.Equal(start, transport.Form["start"]);
            Assert.Equal(length, transport.Form["length"]);
        }

        private sealed class TableTransport : HttpMessageHandler
        {
            private readonly string _body;
            private readonly int _status;
            private readonly string _failure;

            internal TableTransport(string body, int status = 200, string key = FixtureKey, string failure = null)
            {
                _body = body;
                _status = status;
                _failure = failure;
                Client = new HttpClient(this, disposeHandler: false) { Timeout = TimeSpan.FromMinutes(30) };
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: Client);
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasContent { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal bool HasCancellationToken { get; private set; }
            internal string MediaType { get; private set; }
            internal string Boundary { get; private set; }
            internal string SerializedForm { get; private set; }
            internal Dictionary<string, string> Form { get; } = new Dictionary<string, string>();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                HasContent = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                HasCancellationToken = cancellationToken.CanBeCanceled;
                if (request.Content is MultipartFormDataContent multipart)
                {
                    MediaType = multipart.Headers.ContentType.MediaType;
                    Boundary = multipart.Headers.ContentType.Parameters.Single(p => p.Name == "boundary").Value.Trim('"');
                    SerializedForm = await multipart.ReadAsStringAsync().ConfigureAwait(false);
                    foreach (var part in multipart)
                    {
                        var field = part.Headers.ContentDisposition;
                        if (field.DispositionType != "form-data" || field.FileName != null || field.FileNameStar != null)
                            throw new InvalidOperationException("Unexpected multipart field.");

                        Form.Add(field.Name.Trim('"'), await part.ReadAsStringAsync().ConfigureAwait(false));
                    }
                }

                if (_failure == "network") throw new HttpRequestException("fixture private response");
                if (_failure == "timeout") throw new OperationCanceledException("fixture private response");

                var response = new HttpResponseMessage((HttpStatusCode)_status);
                if (_body != null) response.Content = new StringContent(_body);
                if (_status == 302 || _status == 307) response.Headers.Location = new Uri("https://example.invalid/");
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) Client.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
