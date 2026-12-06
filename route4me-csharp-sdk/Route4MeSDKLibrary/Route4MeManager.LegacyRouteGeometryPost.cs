using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Posts an explicit route document and requests uncompressed path points.</summary>
        /// <param name="routeId">The route ID sent in the query.</param>
        /// <param name="routeDocument">The complete caller-supplied JSON object, sent without adding fields.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete route object, or null for an empty, JSON-null or failed response.</returns>
        /// <remarks>This provider POST forwards a route document and is not guaranteed to be read-only.
        /// Use an intended test route and document. Existing GET methods remain separate.</remarks>
        public JObject GetRoutePathPointsViaPost(string routeId, JObject routeDocument, out string errorString)
        {
            return GetRouteGeometryViaPost(routeId, routeDocument, LegacyRouteGeometryPostMode.Points, out errorString);
        }

        /// <summary>Posts an explicit route document and requests compressed path points.</summary>
        /// <param name="routeId">The route ID sent in the query.</param>
        /// <param name="routeDocument">The complete caller-supplied JSON object, sent without adding fields.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete route object. Encoded path strings are retained without decoding.</returns>
        /// <remarks>This provider POST can affect the supplied route. It is distinct from the existing
        /// compressed-path GET. The SDK does not infer or generate a route document.</remarks>
        public JObject GetRouteCompressedPathPointsViaPost(string routeId, JObject routeDocument,
            out string errorString)
        {
            return GetRouteGeometryViaPost(routeId, routeDocument, LegacyRouteGeometryPostMode.CompressedPoints,
                out errorString);
        }

        /// <summary>Posts an explicit route document and requests route directions.</summary>
        /// <param name="routeId">The route ID sent in the query.</param>
        /// <param name="routeDocument">The complete caller-supplied JSON object, sent without adding fields.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete route object, including directions and any additional fields.</returns>
        /// <remarks>This provider POST is not guaranteed to be read-only. It is separate from route GET
        /// and direction recomputation PUT. No route fields are synthesized.</remarks>
        public JObject GetRouteDirectionsViaPost(string routeId, JObject routeDocument, out string errorString)
        {
            return GetRouteGeometryViaPost(routeId, routeDocument, LegacyRouteGeometryPostMode.Directions,
                out errorString);
        }

        private enum LegacyRouteGeometryPostMode { Points, CompressedPoints, Directions }

        private JObject GetRouteGeometryViaPost(string routeId, JObject routeDocument,
            LegacyRouteGeometryPostMode mode, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(routeId))
            {
                errorString = "A route ID is required.";
                return null;
            }
            if (routeDocument == null)
            {
                errorString = "An explicit route JSON object is required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return CompleteAsyncRequest(() => SendLegacyRouteGeometryPostAsync(routeId, routeDocument, mode),
                out errorString);
        }

        private async Task<Tuple<JObject, string>> SendLegacyRouteGeometryPostAsync(string routeId,
            JObject routeDocument, LegacyRouteGeometryPostMode mode)
        {
            try
            {
                var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
                query.ParametersCollection.Add("route_id", routeId);
                if (mode == LegacyRouteGeometryPostMode.Directions)
                    query.ParametersCollection.Add("directions", "1");
                else
                {
                    query.ParametersCollection.Add("route_path_output", "Points");
                    if (mode == LegacyRouteGeometryPostMode.CompressedPoints)
                        query.ParametersCollection.Add("compress_path_points", "true");
                }

                var client = _legacyRouteMutationClient ?? LegacyRouteMutationClient.Value;
                using (var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
                using (var request = new HttpRequestMessage(HttpMethod.Post,
                    R4MEInfrastructureSettings.RouteHost + query.Serialize()))
                {
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    request.Content = new StringContent(routeDocument.ToString(Formatting.None), Encoding.UTF8);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    using (var response = await client.SendAsync(request, deadline.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<JObject, string>(null, "Route geometry POST request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                        var json = response.Content == null ? null :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (string.IsNullOrWhiteSpace(json))
                            return Tuple.Create<JObject, string>(null, string.Empty);
                        return Tuple.Create(JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        }), string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, string>(null, "Route geometry POST response was not a JSON object.");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, string>(null, "Route geometry POST request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, string>(null, "Route geometry POST request failed.");
            }
        }
    }
}
