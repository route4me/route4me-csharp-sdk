using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class LegacyRouteRenameTests
    {
        private const string ApiKey = "fixture-key";
        private const string RouteId = "0123456789ABCDEF0123456789ABCDEF";

        [Theory]
        [InlineData("Fixture /?&=+# café 日本語")]
        [InlineData("%26%3D%23%2F+")]
        [InlineData("")]
        [InlineData(null)]
        public void SendsExactUtf8FormAndQueryAndPreservesTheCompleteObject(string apiKey)
        {
            const string routeId = "route/+?&=#%2F";
            const string routeName = " Café 日本語 +&=?#/%20 ";
            const string json = "{\"success\":true,\"error\":null,\"extra\":{\"at\":\"2030-01-02T03:04:05Z\"," +
                "\"id\":9007199254740993,\"price\":0.1234567890123456789012345678,\"flags\":[false,null]}}";

            using (var transport = new RenameTransport(json, apiKey: apiKey))
            {
                var result = transport.Manager.RenameRoute(routeId, routeName, out var error);

                Assert.Empty(error);
                Assert.True((bool)result["success"]);
                Assert.Equal(JTokenType.Null, result["error"].Type);
                Assert.Equal(JTokenType.String, result["extra"]["at"].Type);
                Assert.Equal("2030-01-02T03:04:05Z", (string)result["extra"]["at"]);
                Assert.Equal(9007199254740993L, (long)result["extra"]["id"]);
                Assert.Equal(0.1234567890123456789012345678m, (decimal)result["extra"]["price"]);
                Assert.True(JToken.DeepEquals(JArray.Parse("[false,null]"), result["extra"]["flags"]));
                AssertRenameRequest(transport, routeId, routeName, apiKey);
                Assert.False(transport.ResponseStream.CanRead);
            }
        }

        [Theory]
        [InlineData("{\"success\":false,\"error\":\"Name unavailable\"}")]
        [InlineData("{\"errors\":[\"Route is archived\"],\"note\":\"preserved\"}")]
        public void ReturnsBusinessErrorsInTheCompleteObject(string json)
        {
            using (var transport = new RenameTransport(json))
            {
                var result = transport.Manager.RenameRoute(RouteId, "New name", out var error);

                Assert.Empty(error);
                Assert.True(JToken.DeepEquals(JObject.Parse(json), result));
                AssertRenameRequest(transport, RouteId, "New name");
            }
        }

        [Theory]
        [InlineData(null, "New name")]
        [InlineData("", "New name")]
        [InlineData(" \t", "New name")]
        [InlineData(RouteId, null)]
        [InlineData(RouteId, "")]
        [InlineData(RouteId, " \t")]
        public void ValidatesRequiredValuesBeforeSending(string routeId, string routeName)
        {
            using (var transport = new RenameTransport("{}"))
            {
                Assert.Null(transport.Manager.RenameRoute(routeId, routeName, out var error));
                Assert.Equal("A route ID and new route name are required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.SendCount);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n")]
        [InlineData("null")]
        public void RetainsEmptyAndNullSuccess(string payload)
        {
            using (var transport = new RenameTransport(payload))
            {
                Assert.Null(transport.Manager.RenameRoute(RouteId, "New name", out var error));
                Assert.Empty(error);
                AssertRenameRequest(transport, RouteId, "New name");
            }
        }

        [Theory]
        [InlineData("403", "Route rename request failed (HTTP 403).")]
        [InlineData("transport", "Route rename request failed.")]
        [InlineData("canceled", "Route rename request failed.")]
        public void ReportsRequestFailuresWithoutRequestOrResponseContents(string failure, string expectedError)
        {
            using (var transport = new RenameTransport("fixture-key and route name", failure))
            {
                Assert.Null(transport.Manager.RenameRoute(RouteId, "New name", out var error));
                Assert.Equal(expectedError, error);
                AssertRenameRequest(transport, RouteId, "New name");
            }
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"fixture-key\":]")]
        public void ReportsInvalidJsonWithoutResponseContents(string payload)
        {
            using (var transport = new RenameTransport(payload))
            {
                Assert.Null(transport.Manager.RenameRoute(RouteId, "New name", out var error));
                Assert.Equal("Route rename response was not a JSON object.", error);
                AssertRenameRequest(transport, RouteId, "New name");
            }
        }

        [Fact]
        public void ExistingUpdateRouteKeepsItsTypedResponseAndV4Put()
        {
            using (var transport = new RenameTransport("{\"route_id\":\"" + RouteId + "\"}"))
            {
                var route = transport.Manager.UpdateRoute(new RouteParametersQuery { RouteId = RouteId }, out var error);

                Assert.Empty(error);
                Assert.Equal(RouteId, route.RouteId);
                var query = AssertRequest(transport, HttpMethod.Put, "/api.v4/route.php");
                Assert.Equal(RouteId, Assert.Single(query.GetValues("route_id")));
                Assert.Equal(ApiKey, Assert.Single(query.GetValues("api_key")));
                Assert.Equal("application/json", transport.MediaType);
            }
        }

        [Theory]
        [InlineData(false, false, null, null, false, false)]
        [InlineData(false, false, false, null, false, false)]
        [InlineData(false, false, null, false, false, false)]
        [InlineData(false, false, true, true, false, true)]
        [InlineData(true, true, false, false, false, true)]
        [InlineData(true, true, null, false, true, false)]
        [InlineData(false, true, true, null, true, true)]
        [InlineData(true, false, null, true, false, false)]
        public void ExplicitFlagsOnlyChangeSelectedTopLevelValues(bool typedApproval, bool typedUnlink,
            bool? explicitApproval, bool? explicitUnlink, bool fallbackRequest, bool newtonResponse)
        {
            const string approvalKey = "approved_for_execution";
            const string unlinkKey = "unlink_from_master_optimization";
            const string response = "{\"route_id\":\"" + RouteId +
                "\",\"APPROVED_FOR_EXECUTION\":true,\"parameters\":{\"route_date\":86400,\"route_time\":3600}}";
            Address address = fallbackRequest ? new FallbackAddress { Marker = "preserved" } : new Address();
            address.AddressString = "Café 日本語 / 2030-01-02T03:04:05Z";
            address.Weight = 1e200;
            address.CustomFields = new Dictionary<string, string>
            {
                [approvalKey] = "nested approval",
                [unlinkKey] = "nested unlink"
            };
            var request = new RouteParametersQuery
            {
                RouteId = RouteId,
                Directions = true,
                RoutePathOutput = "Points",
                ApprovedForExecution = typedApproval,
                UnlinkFromMasterOptimization = typedUnlink,
                Parameters = new RouteParameters { RouteDate = 9007199254740993L },
                Addresses = new[] { address },
                Depots = new[] { new Address { AddressString = "Depot" } },
                DeviceType = "iphone",
                ShiftByTimeZone = true
            };

            using (var legacy = new RenameTransport(response))
            using (var updated = new RenameTransport(response))
            {
                if (newtonResponse)
                {
                    Assert.Null(legacy.Manager.UpdateRoute(null, null, out _));
                    Assert.Null(updated.Manager.UpdateRoute(null, null, out _));
                }

                var baseline = legacy.Manager.UpdateRoute(request, out var legacyError);
                var route = updated.Manager.UpdateRouteWithFlags(request, explicitApproval, explicitUnlink,
                    out var error);

                Assert.Empty(legacyError);
                Assert.Empty(error);
                Assert.Equal(RouteId, route.RouteId);
                Assert.Equal(newtonResponse, route.ApprovedForExecution);
                Assert.Equal(baseline.ApprovedForExecution, route.ApprovedForExecution);
                Assert.Equal(baseline.Parameters.RouteDate, route.Parameters.RouteDate);
                Assert.Equal(baseline.Parameters.RouteTime, route.Parameters.RouteTime);
                Assert.Equal(typedApproval, request.ApprovedForExecution);
                Assert.Equal(typedUnlink, request.UnlinkFromMasterOptimization);

                var query = AssertRequest(updated, HttpMethod.Put, "/api.v4/route.php");
                Assert.Equal(RouteId, Assert.Single(query.GetValues("route_id")));
                Assert.Equal(ApiKey, Assert.Single(query.GetValues("api_key")));
                Assert.Equal(legacy.Uri, updated.Uri);
                Assert.Equal("application/json", updated.ContentType);
                if (fallbackRequest)
                    Assert.Equal(R4MeUtils.SerializeObjectToJson(request, true), legacy.Body);
                if (!explicitApproval.HasValue && !explicitUnlink.HasValue)
                    Assert.Equal(legacy.Body, updated.Body);

                using (var before = JsonDocument.Parse(legacy.Body))
                using (var after = JsonDocument.Parse(updated.Body))
                {
                    var original = before.RootElement;
                    var actual = after.RootElement;
                    if (!fallbackRequest)
                    {
                        Assert.Equal(typedApproval, original.TryGetProperty(approvalKey, out _));
                        Assert.Equal(typedUnlink, original.TryGetProperty(unlinkKey, out _));
                    }

                    AssertFlag(original, actual, approvalKey, explicitApproval);
                    AssertFlag(original, actual, unlinkKey, explicitUnlink);
                    Assert.Equal(OtherRouteMembers(original), OtherRouteMembers(actual));
                    Assert.Equal(9007199254740993L, actual.GetProperty("parameters").GetProperty("route_date").GetInt64());
                    Assert.Equal(1e200, actual.GetProperty("addresses")[0].GetProperty("weight").GetDouble());
                    var custom = actual.GetProperty("addresses")[0].GetProperty("custom_fields");
                    Assert.Equal("nested approval", custom.GetProperty(approvalKey).GetString());
                    Assert.Equal("nested unlink", custom.GetProperty(unlinkKey).GetString());
                }
            }
        }

        [Fact]
        public void ExplicitFlagsCanPopulateAnOtherwiseEmptyBody()
        {
            using (var transport = new RenameTransport("{\"route_id\":\"" + RouteId + "\"}"))
            {
                var route = transport.Manager.UpdateRouteWithFlags(new RouteParametersQuery { RouteId = RouteId },
                    false, true, out var error);

                Assert.Empty(error);
                Assert.Equal(RouteId, route.RouteId);
                AssertRequest(transport, HttpMethod.Put, "/api.v4/route.php");
                Assert.Equal("{\"approved_for_execution\":false,\"unlink_from_master_optimization\":true}", transport.Body);
            }
        }

        [Fact]
        public void ExplicitFlagsRequireRouteParametersBeforeSending()
        {
            using (var transport = new RenameTransport("{}"))
            {
                Assert.Null(transport.Manager.UpdateRouteWithFlags(null, false, null, out var error));
                Assert.Equal("Route parameters are required.", error);
                Assert.Equal(0, transport.AcquireCount);
                Assert.Equal(0, transport.SendCount);
            }
        }

        private static string[] OtherRouteMembers(JsonElement body)
        {
            return body.EnumerateObject()
                .Where(member => member.Name != "approved_for_execution" && member.Name != "unlink_from_master_optimization")
                .Select(member => member.ToString()).ToArray();
        }

        private static void AssertFlag(JsonElement original, JsonElement actual, string key, bool? explicitValue)
        {
            var originalHasFlag = original.TryGetProperty(key, out var originalValue);
            Assert.Equal(explicitValue.HasValue || originalHasFlag, actual.TryGetProperty(key, out var actualValue));
            if (explicitValue.HasValue)
                Assert.Equal(explicitValue.Value, actualValue.GetBoolean());
            else if (originalHasFlag)
                Assert.Equal(originalValue.GetRawText(), actualValue.GetRawText());

            Assert.True(actual.EnumerateObject().Count(member => member.Name == key) <= 1);
        }

        [DataContract]
        private sealed class FallbackAddress : Address
        {
            [DataMember(Name = "fallback_marker")]
            public string Marker { get; set; }
        }

        private static void AssertRenameRequest(RenameTransport transport, string routeId, string routeName,
            string apiKey = ApiKey)
        {
            var query = AssertRequest(transport, HttpMethod.Post, "/actions/route/rename_route.php");
            Assert.Equal(string.IsNullOrEmpty(apiKey) ? 1 : 2, query.Count);
            Assert.Equal("json", Assert.Single(query.GetValues("format")));
            if (string.IsNullOrEmpty(apiKey))
                Assert.Null(query["api_key"]);
            else
                Assert.Equal(apiKey, Assert.Single(query.GetValues("api_key")));

            Assert.Equal("application/x-www-form-urlencoded", transport.MediaType);
            var form = HttpUtility.ParseQueryString(transport.Body, Encoding.UTF8);
            Assert.Equal(2, form.Count);
            Assert.Equal(routeId, Assert.Single(form.GetValues("route_id")));
            Assert.Equal(routeName, Assert.Single(form.GetValues("route_name")));
        }

        private static NameValueCollection AssertRequest(RenameTransport transport, HttpMethod method, string path)
        {
            Assert.Equal(1, transport.AcquireCount);
            Assert.Equal(1, transport.SendCount);
            Assert.Equal("https://api.route4me.com", transport.Authority);
            Assert.Equal(method, transport.Method);
            Assert.Equal(path, transport.Uri.AbsolutePath);
            Assert.Empty(transport.Uri.Fragment);
            return HttpUtility.ParseQueryString(transport.Uri.Query, Encoding.UTF8);
        }

        private sealed class RenameTransport : HttpMessageHandler
        {
            private readonly string payload;
            private readonly string failure;
            private HttpClient client;
            private HttpResponseMessage response;

            internal RenameTransport(string payload, string failure = null, string apiKey = ApiKey)
            {
                this.payload = payload;
                this.failure = failure;
                Manager = new Route4MeManager(apiKey, Acquire);
            }

            internal Route4MeManager Manager { get; }
            internal int AcquireCount { get; private set; }
            internal int SendCount { get; private set; }
            internal string Authority { get; private set; }
            internal Uri Uri { get; private set; }
            internal HttpMethod Method { get; private set; }
            internal string MediaType { get; private set; }
            internal string ContentType { get; private set; }
            internal string Body { get; private set; }
            internal Stream ResponseStream { get; private set; }

            private HttpClientHolder Acquire(string authority)
            {
                AcquireCount++;
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline-route-rename.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                SendCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                MediaType = request.Content?.Headers.ContentType?.MediaType;
                ContentType = request.Content?.Headers.ContentType?.ToString();
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (failure == "transport")
                    throw new HttpRequestException("fixture-key and route name");
                if (failure == "canceled")
                    return await Task.FromCanceled<HttpResponseMessage>(new CancellationToken(true)).ConfigureAwait(false);

                ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                response = new HttpResponseMessage(failure == "403" ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
                {
                    Content = new StreamContent(ResponseStream),
                    RequestMessage = request
                };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
