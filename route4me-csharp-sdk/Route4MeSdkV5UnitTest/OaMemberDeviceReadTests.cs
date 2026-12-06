using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class OaMemberDeviceReadTests
    {
        private const string FixtureKey = "synthetic +/?&#%雪";
        private const string DeviceId = "0007 /?#%雪";
        private const string StopTimestamp = "0000 /?#%北";
        private const string DevicePath = "/api/v1/user/members/devices/0007%20%2F%3F%23%25%E9%9B%AA";
        private const string StopPath = DevicePath + "/stops/0000%20%2F%3F%23%25%E5%8C%97";
        private const string LargeInteger = "1234567890123456789012345678901234567890";
        private const string Row = "{\"device_id\":\"fixture\",\"timestamp\":9007199254740993," +
            "\"longitude\":0.1234567890123456789012345678,\"latitude\":0,\"speed\":0," +
            "\"custom_data\":{\"disabled\":0,\"typeId\":1,\"volts\":0,\"buzzer\":0,\"distance\":0}," +
            "\"future\":{\"when\":\"2030-01-02T03:04:05Z\",\"flag\":false,\"values\":[null,0,{},[],\"北\"]}}";

        [Theory]
        [InlineData("detail")]
        [InlineData("stop")]
        [InlineData("track")]
        [InlineData("member")]
        [InlineData("all")]
        public void SendsTheExactBodylessReadAndPreservesTheFullResponse(string operation)
        {
            var body = operation == "track" ? "[" + Row + "]" :
                "{\"data\":" + (operation == "stop" ? Row : "[" + Row + "]") +
                ",\"metadata\":{\"total\":9007199254740993,\"unknown\":null}}";
            using (var transport = new DeviceTransport(body))
            {
                var response = Read(transport.Manager, operation, out var error);
                Assert.Empty(error);
                var row = operation == "track" ? response[0] :
                    operation == "stop" ? response["data"] : response["data"][0];
                Assert.Equal(9007199254740993L, row["timestamp"].Value<long>());
                Assert.Equal(0.1234567890123456789012345678m, row["longitude"].Value<decimal>());
                Assert.Equal(JTokenType.String, row["future"]["when"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", row["future"]["when"].Value<string>());
                Assert.False(row["future"]["flag"].Value<bool>());
                Assert.True(JToken.DeepEquals(JArray.Parse("[null,0,{},[],\"北\"]"), row["future"]["values"]));
                if (operation != "track")
                {
                    Assert.Equal(9007199254740993L, response["metadata"]["total"].Value<long>());
                    Assert.Equal(JTokenType.Null, response["metadata"]["unknown"].Type);
                }
                AssertRequest(transport, ExpectedPath(operation));
                Assert.Single(HttpUtility.ParseQueryString(transport.Uri.Query).AllKeys);
                Assert.True(transport.ResponseContent.Disposed);
                Assert.Equal(TimeSpan.FromMinutes(30), transport.Client.Timeout);
            }
        }

        [Theory]
        [InlineData("detail", 8)]
        [InlineData("member", 10)]
        [InlineData("all", 11)]
        public void SendsOnlyTheDocumentedOptionsForEachRead(string operation, int queryCount)
        {
            var options = new OaDeviceListOptions
            {
                Search = "synthetic /?&%北", Limit = 0, Offset = -1,
                CreatedTimeFromTs = 0, CreatedTimeTrimTs = 1,
                LastMovedAtFromTs = 2, LastMovedAtTrimTs = 3,
                LastPositionReceivedFromTs = 4, LastPositionReceivedTrimTs = BigInteger.Parse(LargeInteger)
            };
            using (var transport = new DeviceTransport("{}"))
            {
                var response = Read(transport.Manager, operation, out var error, options);
                Assert.NotNull(response);
                Assert.Empty(error);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(queryCount, query.Count);
                Assert.Equal("-1", query["offset"]);
                Assert.Equal("0", query["created_time_from_ts"]);
                Assert.Equal("1", query["created_time_trim_ts"]);
                Assert.Equal("2", query["last_moved_at_from_ts"]);
                Assert.Equal("3", query["last_moved_at_trim_ts"]);
                Assert.Equal("4", query["last_position_received_from_ts"]);
                Assert.Equal(LargeInteger, query["last_position_received_trim_ts"]);
                Assert.Equal(operation == "detail" ? null : options.Search, query["search"]);
                Assert.Equal(operation == "detail" ? null : "0", query["limit"]);
                Assert.Equal(operation == "all" ? LargeInteger : null, query["member_id"]);
                Assert.Equal("synthetic /?&%北", options.Search);
                Assert.Equal(BigInteger.Parse(LargeInteger), options.LastPositionReceivedTrimTs.Value);
                AssertRequest(transport, ExpectedPath(operation));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OmitsUnspecifiedOptionsWithoutAddingDefaults(bool emptyOptions)
        {
            foreach (var operation in new[] { "detail", "member", "all" })
            {
                using (var transport = new DeviceTransport("{}"))
                {
                    var options = emptyOptions ? new OaDeviceListOptions() : null;
                    JToken response;
                    string error;
                    if (operation == "all")
                        response = transport.Manager.GetOaAllMemberDevices(out error, options);
                    else
                        response = Read(transport.Manager, operation, out error, options);
                    Assert.NotNull(response);
                    Assert.Empty(error);
                    Assert.Single(HttpUtility.ParseQueryString(transport.Uri.Query).AllKeys);
                }
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        [InlineData("ar-SA")]
        public void FormatsUnrestrictedIntegersIndependentlyOfCulture(string culture)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var transport = new DeviceTransport("{}"))
                {
                    Assert.NotNull(transport.Manager.GetOaMemberDevices(-BigInteger.Parse(LargeInteger),
                        out var error, new OaDeviceListOptions { Limit = -1, Offset = 0 }));
                    Assert.Empty(error);
                    AssertRequest(transport, "/api/v1/user/members/-" + LargeInteger + "/devices");
                    var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                    Assert.Equal("-1", query["limit"]);
                    Assert.Equal("0", query["offset"]);
                }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Fact]
        public void PreservesEmptySearchAndZeroMemberFilter()
        {
            using (var transport = new DeviceTransport("{}"))
            {
                Assert.NotNull(transport.Manager.GetOaAllMemberDevices(out var error,
                    new OaDeviceListOptions { Search = "" }, BigInteger.Zero));
                Assert.Empty(error);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal(3, query.Count);
                Assert.Equal("", query["search"]);
                Assert.Equal("0", query["member_id"]);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" \t")]
        [InlineData(".")]
        [InlineData("..")]
        public void RejectsMissingOrDotSegmentPathIdsBeforeSending(string id)
        {
            using (var transport = new DeviceTransport("{}"))
            {
                Assert.Null(transport.Manager.GetOaMemberDevice(id, out var detailError));
                Assert.Null(transport.Manager.GetOaMemberDeviceTrack(id, out var trackError));
                Assert.Null(transport.Manager.GetOaMemberDeviceStop(id, StopTimestamp, out var deviceError));
                Assert.Null(transport.Manager.GetOaMemberDeviceStop(DeviceId, id, out var timestampError));
                Assert.Equal("An OA device ID other than a dot segment is required.", detailError);
                Assert.Equal(detailError, trackError);
                Assert.Equal(detailError, deviceError);
                Assert.Equal("An OA stop timestamp other than a dot segment is required.", timestampError);
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void RequiresTheConfiguredKeyBeforeSending(string key)
        {
            using (var transport = new DeviceTransport("{}", key: key))
            {
                foreach (var operation in new[] { "detail", "stop", "track", "member", "all" })
                {
                    Assert.Null(Read(transport.Manager, operation, out var error));
                    Assert.Equal("A Route4Me API key is required.", error);
                }
                Assert.Equal(0, transport.Sends);
            }
        }

        [Theory]
        [InlineData("synthetic &other=value+/?#雪")]
        [InlineData("synthetic%26other%3Dvalue")]
        public void EncodesTheKeyAsOneValueWithoutDecodingItFirst(string key)
        {
            foreach (var operation in new[] { "detail", "stop", "track", "member", "all" })
            {
                using (var transport = new DeviceTransport(operation == "track" ? "[]" : "{}", key: key))
                {
                    Assert.NotNull(Read(transport.Manager, operation, out var error));
                    Assert.Empty(error);
                    var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                    Assert.Single(query.AllKeys);
                    Assert.Equal(key, Assert.Single(query.GetValues("api_key")));
                    Assert.Empty(transport.Uri.Fragment);
                }
            }
        }

        [Theory]
        [InlineData("detail", 302)]
        [InlineData("track", 307)]
        [InlineData("stop", 401)]
        [InlineData("member", 403)]
        [InlineData("all", 404)]
        [InlineData("track", 500)]
        public void ReturnsFixedHttpErrorsWithOneSendAndDisposesTheResponse(string operation, int status)
        {
            using (var transport = new DeviceTransport("synthetic private response details", status))
            {
                Assert.Null(Read(transport.Manager, operation, out var error));
                Assert.Equal(Label(operation) + " request failed (HTTP " +
                    status.ToString(CultureInfo.InvariantCulture) + ").", error);
                Assert.Equal(1, transport.Sends);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("detail", "[]")]
        [InlineData("detail", "true")]
        [InlineData("detail", "{\"invalid\":]}")]
        [InlineData("track", "{}")]
        [InlineData("track", "true")]
        [InlineData("track", "[{\"invalid\":]}]")]
        public void ReturnsFixedShapeErrorsWithoutResponseDetails(string operation, string body)
        {
            using (var transport = new DeviceTransport(body))
            {
                Assert.Null(Read(transport.Manager, operation, out var error));
                Assert.Equal(Label(operation) + " response was not a JSON " +
                    (operation == "track" ? "array." : "object."), error);
                Assert.Equal(1, transport.Sends);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("detail", "")]
        [InlineData("detail", "null")]
        [InlineData("detail", null)]
        [InlineData("track", "")]
        [InlineData("track", "null")]
        [InlineData("track", null)]
        public void PreservesEmptyAndJsonNullSuccess(string operation, string body)
        {
            using (var transport = new DeviceTransport(body, body == null ? 204 : 200))
            {
                Assert.Null(Read(transport.Manager, operation, out var error));
                Assert.Empty(error);
                AssertRequest(transport, ExpectedPath(operation));
                if (transport.ResponseContent != null) Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("detail", "network", "failed.")]
        [InlineData("track", "network", "failed.")]
        [InlineData("detail", "timeout", "was canceled or timed out.")]
        [InlineData("track", "timeout", "was canceled or timed out.")]
        public void SanitizesTransportFailuresWithoutRetrying(string operation, string failure, string suffix)
        {
            using (var transport = new DeviceTransport(null, failure: failure))
            {
                Assert.Null(Read(transport.Manager, operation, out var error));
                Assert.Equal(Label(operation) + " request " + suffix, error);
                AssertRequest(transport, ExpectedPath(operation));
            }
        }

        [Theory]
        [InlineData("detail", "{}")]
        [InlineData("track", "[]")]
        public void CompletesActualAsyncTransportUnderANonPumpingContext(string operation, string body)
        {
            using (var transport = new DeviceTransport(body, asynchronous: true))
            {
                var task = Task.Run(() =>
                {
                    var previous = SynchronizationContext.Current;
                    try
                    {
                        SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
                        var response = Read(transport.Manager, operation, out var error);
                        return Tuple.Create(response, error);
                    }
                    finally { SynchronizationContext.SetSynchronizationContext(previous); }
                });
                Assert.True(task.Wait(TimeSpan.FromSeconds(10)));
                Assert.NotNull(task.Result.Item1);
                Assert.Empty(task.Result.Item2);
                Assert.True(transport.ResponseContent.Disposed);
            }
        }

        [Theory]
        [InlineData("affiliate", "/api/v1/user/affiliates/")]
        [InlineData("depot", "/api/v1/depot/")]
        [InlineData("route", "/api/v1/route-data-proxy/")]
        public void PreservesExistingOaReadRequests(string operation, string prefix)
        {
            using (var transport = new DeviceTransport("{\"data\":[],\"metadata\":{\"total\":0}}"))
            {
                JObject response;
                string error;
                if (operation == "affiliate") response = transport.Manager.GetOaAffiliate(DeviceId, out error);
                else if (operation == "depot") response = transport.Manager.GetOaDepot(DeviceId, out error);
                else response = transport.Manager.GetOaRouteData(DeviceId, out error);
                Assert.Empty(error);
                Assert.Empty((JArray)response["data"]);
                AssertRequest(transport, prefix + "0007%20%2F%3F%23%25%E9%9B%AA");
                Assert.Single(HttpUtility.ParseQueryString(transport.Uri.Query).AllKeys);
            }
        }

        private static JToken Read(Route4MeManager manager, string operation, out string error,
            OaDeviceListOptions options = null)
        {
            switch (operation)
            {
                case "detail": return manager.GetOaMemberDevice(DeviceId, out error, options);
                case "stop": return manager.GetOaMemberDeviceStop(DeviceId, StopTimestamp, out error);
                case "track": return manager.GetOaMemberDeviceTrack(DeviceId, out error);
                case "member": return manager.GetOaMemberDevices(7, out error, options);
                case "all": return manager.GetOaAllMemberDevices(out error, options,
                    options?.LastPositionReceivedTrimTs);
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static string ExpectedPath(string operation)
        {
            switch (operation)
            {
                case "detail": return DevicePath;
                case "stop": return StopPath;
                case "track": return DevicePath + "/track";
                case "member": return "/api/v1/user/members/7/devices";
                case "all": return "/api/v1/user/members/devices";
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static string Label(string operation)
        {
            switch (operation)
            {
                case "detail": return "OA member device";
                case "stop": return "OA member device stop";
                case "track": return "OA member device track";
                case "member": return "OA member devices";
                case "all": return "OA all member devices";
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static void AssertRequest(DeviceTransport transport, string path)
        {
            Assert.Equal(1, transport.Sends);
            Assert.Equal(HttpMethod.Get, transport.Method);
            Assert.Equal("https://oa.route4me.com", transport.Uri.GetLeftPart(UriPartial.Authority));
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            Assert.Equal("application/json", transport.Accept);
            Assert.False(transport.HasBody);
            Assert.False(transport.HasAuthorization);
            Assert.False(transport.HasCookie);
            var query = HttpUtility.ParseQueryString(transport.Uri.Query);
            Assert.Equal(FixtureKey, Assert.Single(query.GetValues("api_key")));
        }

        private sealed class NonPumpingContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state) { }
        }

        private sealed class ObservedContent : StringContent
        {
            internal ObservedContent(string body) : base(body) { }
            internal bool Disposed { get; private set; }
            protected override void Dispose(bool disposing)
            {
                if (disposing) Disposed = true;
                base.Dispose(disposing);
            }
        }

        private sealed class DeviceTransport : HttpMessageHandler
        {
            private readonly string _body;
            private readonly int _status;
            private readonly string _failure;
            private readonly bool _asynchronous;
            private bool _disposed;

            internal DeviceTransport(string body, int status = 200, string key = FixtureKey,
                string failure = null, bool asynchronous = false)
            {
                _body = body;
                _status = status;
                _failure = failure;
                _asynchronous = asynchronous;
                Client = HttpClientHolderManager.CreateHttpClient("https://oa.route4me.com", this,
                    allowAutoRedirect: false, useCookies: false);
                Manager = new Route4MeManager(key, _ => throw new InvalidOperationException("Unexpected transport."),
                    oaClientOverride: Client);
            }

            internal Route4MeManager Manager { get; }
            internal HttpClient Client { get; }
            internal int Sends { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal Uri Uri { get; private set; }
            internal string Accept { get; private set; }
            internal bool HasBody { get; private set; }
            internal bool HasAuthorization { get; private set; }
            internal bool HasCookie { get; private set; }
            internal ObservedContent ResponseContent { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Sends++;
                Method = request.Method;
                Uri = request.RequestUri;
                Accept = request.Headers.Accept.ToString();
                HasBody = request.Content != null;
                HasAuthorization = request.Headers.Authorization != null;
                HasCookie = request.Headers.Contains("Cookie");
                if (_asynchronous) await Task.Yield();
                if (_failure == "network") throw new HttpRequestException("synthetic private URI and account details");
                if (_failure == "timeout") throw new OperationCanceledException("synthetic private request details");
                var response = new HttpResponseMessage((HttpStatusCode)_status);
                if (_body != null) response.Content = ResponseContent = new ObservedContent(_body);
                if (_status == 302 || _status == 307)
                    response.Headers.Location = new Uri("https://example.invalid/not-followed");
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !_disposed)
                {
                    _disposed = true;
                    Client.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
