using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Numerics;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string OaMemberDeviceCollectionPath = "/api/v1/user/members/devices";

        /// <summary>Reads an OA device, preserving its complete data and metadata envelope.</summary>
        /// <param name="deviceId">The unescaped device ID.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <param name="options">Optional offset and timestamp filters. Null omits all filters.</param>
        public JObject GetOaMemberDevice(string deviceId, out string errorString, OaDeviceReadOptions options = null)
        {
            if (!IsOaMemberDevicePathId(deviceId))
            {
                errorString = "An OA device ID other than a dot segment is required.";
                return null;
            }
            return ReadOaJsonResponse(() => OaMemberDeviceCollectionPath + "/" + Uri.EscapeDataString(deviceId),
                CreateOaMemberDeviceQuery(options), "OA member device", out errorString);
        }

        /// <summary>Reads the stop for an OA device at the supplied timestamp string.</summary>
        /// <param name="deviceId">The unescaped device ID.</param>
        /// <param name="stopTimestamp">The timestamp string, preserved and encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        public JObject GetOaMemberDeviceStop(string deviceId, string stopTimestamp, out string errorString)
        {
            if (!IsOaMemberDevicePathId(deviceId))
            {
                errorString = "An OA device ID other than a dot segment is required.";
                return null;
            }
            if (!IsOaMemberDevicePathId(stopTimestamp))
            {
                errorString = "An OA stop timestamp other than a dot segment is required.";
                return null;
            }
            return ReadOaJsonResponse(() => OaMemberDeviceCollectionPath + "/" + Uri.EscapeDataString(deviceId) +
                "/stops/" + Uri.EscapeDataString(stopTimestamp), CreateOaMemberDeviceQuery(null),
                "OA member device stop", out errorString);
        }

        /// <summary>Reads the complete bare track array for an OA device.</summary>
        /// <param name="deviceId">The unescaped device ID.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        public JArray GetOaMemberDeviceTrack(string deviceId, out string errorString)
        {
            if (!IsOaMemberDevicePathId(deviceId))
            {
                errorString = "An OA device ID other than a dot segment is required.";
                return null;
            }
            if (string.IsNullOrEmpty(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }
            return CompleteAsyncRequest(() => ReadOaMemberDeviceTrackAsync(deviceId), out errorString);
        }

        /// <summary>Lists devices for one OA member, preserving the complete response object.</summary>
        /// <param name="memberId">The integer member ID, formatted independently of culture.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <param name="options">Optional search, limit, offset and timestamp filters.</param>
        public JObject GetOaMemberDevices(BigInteger memberId, out string errorString, OaDeviceListOptions options = null)
        {
            return ReadOaJsonResponse(() => "/api/v1/user/members/" +
                memberId.ToString(CultureInfo.InvariantCulture) + "/devices",
                CreateOaMemberDeviceListQuery(options), "OA member devices", out errorString);
        }

        /// <summary>Lists devices visible to the current OA user, optionally filtered by member.</summary>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <param name="options">Optional search, limit, offset and timestamp filters.</param>
        /// <param name="memberId">The optional member_id query filter.</param>
        public JObject GetOaAllMemberDevices(out string errorString, OaDeviceListOptions options = null,
            BigInteger? memberId = null)
        {
            var query = CreateOaMemberDeviceListQuery(options);
            AddOaMemberDeviceInteger(query, "member_id", memberId);
            return ReadOaJsonResponse(() => OaMemberDeviceCollectionPath, query,
                "OA all member devices", out errorString);
        }

        private static bool IsOaMemberDevicePathId(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && value != "." && value != "..";
        }

        private LegacyEncodedQueryParameters CreateOaMemberDeviceQuery(OaDeviceReadOptions options)
        {
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            if (options == null) return query;
            AddOaMemberDeviceInteger(query, "offset", options.Offset);
            AddOaMemberDeviceInteger(query, "created_time_from_ts", options.CreatedTimeFromTs);
            AddOaMemberDeviceInteger(query, "created_time_trim_ts", options.CreatedTimeTrimTs);
            AddOaMemberDeviceInteger(query, "last_moved_at_from_ts", options.LastMovedAtFromTs);
            AddOaMemberDeviceInteger(query, "last_moved_at_trim_ts", options.LastMovedAtTrimTs);
            AddOaMemberDeviceInteger(query, "last_position_received_from_ts", options.LastPositionReceivedFromTs);
            AddOaMemberDeviceInteger(query, "last_position_received_trim_ts", options.LastPositionReceivedTrimTs);
            return query;
        }

        private LegacyEncodedQueryParameters CreateOaMemberDeviceListQuery(OaDeviceListOptions options)
        {
            var query = CreateOaMemberDeviceQuery(options);
            if (options == null) return query;
            if (options.Search != null) query.ParametersCollection.Add("search", options.Search);
            AddOaMemberDeviceInteger(query, "limit", options.Limit);
            return query;
        }

        private static void AddOaMemberDeviceInteger(LegacyEncodedQueryParameters query, string key, BigInteger? value)
        {
            if (value.HasValue) query.ParametersCollection.Add(key, value.Value.ToString(CultureInfo.InvariantCulture));
        }

        private async Task<Tuple<JArray, string>> ReadOaMemberDeviceTrackAsync(string deviceId)
        {
            try
            {
                var query = CreateOaMemberDeviceQuery(null);
                var client = _oaClientOverride ?? OaJsonReadClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Get, OaHost + OaMemberDeviceCollectionPath +
                    "/" + Uri.EscapeDataString(deviceId) + "/track" + query.Serialize()))
                {
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<JArray, string>(null, "OA member device track request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");
                        var body = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return Tuple.Create(JsonConvert.DeserializeObject<JArray>(body, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        }), string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JArray, string>(null, "OA member device track response was not a JSON array.");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JArray, string>(null, "OA member device track request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<JArray, string>(null, "OA member device track request failed.");
            }
        }
    }
}
