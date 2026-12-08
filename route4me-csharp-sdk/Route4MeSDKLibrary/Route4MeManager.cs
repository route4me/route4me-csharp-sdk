using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Numerics;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using fastJSON;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK.DataTypes;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Route4MeSDKLibrary.DataTypes;
using Address = Route4MeSDK.DataTypes.Address;
using AddressBookContact = Route4MeSDK.DataTypes.AddressBookContact;
using AddressBookContactsResponse = Route4MeSDK.DataTypes.AddressBookContactsResponse;
using DataObject = Route4MeSDK.DataTypes.DataObject;
using DataObjectRoute = Route4MeSDK.DataTypes.DataObjectRoute;
using JsonReaderOptions = System.Text.Json.JsonReaderOptions;
using JsonTokenType = System.Text.Json.JsonTokenType;
using RouteParameters = Route4MeSDK.DataTypes.RouteParameters;
using StatusResponse = Route4MeSDK.DataTypes.StatusResponse;
using Utf8JsonReader = System.Text.Json.Utf8JsonReader;

namespace Route4MeSDK
{
    /// <summary>
    ///     This class encapsulates the Route4Me REST API
    ///     1. Create an instance of Route4MeManager with the api_key
    ///     1. Shortcut methods: Use shortcuts methods (for example Route4MeManager.GetOptimization()) to access the most
    ///     popular functionality.
    ///     See examples Route4MeExamples.GetOptimization(), Route4MeExamples.SingleDriverRoundTrip()
    ///     2. Generic methods: Use generic methods (for example Route4MeManager.GetJsonObjectFromAPI() or
    ///     Route4MeManager.GetStringResponseFromAPI())
    ///     to access any availaible functionality.
    ///     See examples Route4MeExamples.GenericExample(), Route4MeExamples.SingleDriverRoundTripGeneric()
    /// </summary>
    public sealed partial class Route4MeManager
    {
        #region Fields

        private const string OaHost = "https://oa.route4me.com";
        private const string OaActivityFeedPath = "/api/v1/feed";
        private const string OaDepotPath = "/api/v1/depot/";
        private static readonly Lazy<HttpClient> OaActivityVisibilityClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(OaHost, allowAutoRedirect: false));
        private static readonly Lazy<HttpClient> OaJsonReadClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(OaHost, allowAutoRedirect: false, useCookies: false));

        private readonly string _mApiKey;
        private readonly Func<string, HttpClientHolder> _acquireHttpClientHolder;
        private readonly HttpClient _oaClientOverride;
        private bool _parseWithNewtonJson;

        #endregion

        #region Methods

        #region Constructors

        public Route4MeManager(string apiKey)
            : this(apiKey, HttpClientHolderManager.AcquireHttpClientHolder)
        {
        }

        internal Route4MeManager(string apiKey, Func<string, HttpClientHolder> acquireHttpClientHolder)
            : this(apiKey, acquireHttpClientHolder, null)
        {
        }

        internal Route4MeManager(string apiKey, Func<string, HttpClientHolder> acquireHttpClientHolder,
            HttpClient oaClientOverride)
        {
            _mApiKey = apiKey;
            _acquireHttpClientHolder = acquireHttpClientHolder ?? throw new ArgumentNullException(nameof(acquireHttpClientHolder));
            _oaClientOverride = oaClientOverride;
            _parseWithNewtonJson = false;
        }

        #endregion

        #region Route4Me Shortcut Methods

        #region Optimizations

        /// <summary>
        ///     Generates optimized routes
        /// </summary>
        /// <param name="optimizationParameters">
        ///     The input parameters for the routes optimization, which encapsulates:
        ///     the route parameters and the addresses.
        /// </param>
        /// <param name="errorString">Returned error string in case of an optimization processs failing</param>
        /// <returns>Generated optimization problem object</returns>
        public DataObject RunOptimization(OptimizationParameters optimizationParameters, out string errorString)
        {
            var result = GetJsonObjectFromAPI<DataObject>(optimizationParameters,
                R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Post,
                false,
                out errorString);

            return result;
        }

        /// <summary>
        ///     Generates optimized routes by order territories.
        /// </summary>
        /// <param name="optimizationParameters">
        ///     The input parameters for the routes optimization, which encapsulates:
        ///     the route parameters, addresses and order territories.
        /// </param>
        /// <param name="errorString">Returned error string in case of an optimization processs failing</param>
        /// <returns>An array of the optimization problem and smart optimization problem objects</returns>
        public DataObject[] RunOptimizationByOrderTerritories(OptimizationParameters optimizationParameters,
            out string errorString)
        {
            var result = GetJsonObjectFromAPI<DataObject[]>(optimizationParameters,
                R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Post,
                false,
                out errorString);

            return result;
        }

        /// <summary>
        ///     Asynchronously generates an optimization problem. Especially important in case of the large addresses arrays.
        /// </summary>
        /// <param name="optimizationParameters">
        ///     The input parameters for the routes optimization, which encapsulates:
        ///     the route parameters and the addresses.
        /// </param>
        /// <param name="errorString">Returned error string in case of an optimization processs failing</param>
        /// <returns>Generated optimization problem object</returns>
        public DataObject RunAsyncOptimization(OptimizationParameters optimizationParameters, out string errorString)
        {
            return CompleteAsyncRequest(() => GetJsonObjectFromAPIAsync<DataObject>(optimizationParameters,
                R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Post,
                false), out errorString);
        }

        /// <summary>
        ///     Returns an optimization problem by the parameter OptimizationProblemID
        /// </summary>
        /// <param name="optimizationParameters">The optimization parameters bject containing the parameter OptimizationProblemID</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>Optimization problem object</returns>
        public DataObject GetOptimization(OptimizationParameters optimizationParameters, out string errorString)
        {
            var result = GetJsonObjectFromAPI<DataObject>(optimizationParameters,
                R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Get,
                out errorString);

            return result;
        }

        /// <summary>
        ///     The response returned by the get optimizations command
        /// </summary>
        [DataContract]
        private sealed class DataObjectOptimizations
        {
            /// <value>Array of the returned optimization problems </value>
            [System.Runtime.Serialization.DataMember(Name = "optimizations")]
            public DataObject[] Optimizations { get; set; }

            /// <value>The number of the returned optimization problems </value>
            [System.Runtime.Serialization.DataMember(Name = "totalRecords")]
            public int TotalRecords { get; set; }
        }

        /// <summary>
        ///     For getting optimization problems limited by the parameters: offset, limit.
        /// </summary>
        /// <param name="queryParameters">
        ///     The array of the query parameters containing the parameters:
        ///     <para><c>offset</c>: Search starting position</para>
        ///     <para><c>limit</c>: The number of records to return.</para>
        /// </param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>Array of the optimization problems</returns>
        public DataObject[] GetOptimizations(OptimizationParameters queryParameters, out string errorString)
        {
            return GetOptimizations(queryParameters, out _, out errorString);
        }

        /// <summary>
        ///     Gets a page of optimization problems and the API's total record count.
        /// </summary>
        /// <param name="queryParameters">Query parameters including offset and limit.</param>
        /// <param name="totalRecords">
        ///     The API's totalRecords value, or zero when the response is unavailable or omits the count.
        /// </param>
        /// <param name="errorString">Returned error string when the request fails.</param>
        /// <returns>The page of optimization problems, or null when the request fails.</returns>
        public DataObject[] GetOptimizations(OptimizationParameters queryParameters, out int totalRecords,
            out string errorString)
        {
            var dataObjectOptimizations = GetJsonObjectFromAPI<DataObjectOptimizations>(queryParameters,
                R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Get,
                out errorString);

            totalRecords = dataObjectOptimizations?.TotalRecords ?? 0;
            return dataObjectOptimizations != null ? dataObjectOptimizations.Optimizations : null;
        }

        /// <summary>
        ///     Predicts the time required for optimization actions such as matrix, optimization and direction.
        /// </summary>
        /// <param name="queryParameters">The route parameters and addresses to use for the prediction.</param>
        /// <param name="errorString">Error message text, or an empty string on success.</param>
        /// <returns>The action duration predictions, or null when the request fails.</returns>
        public OptimizationTimePrediction GetOptimizationPrediction(OptimizationParameters queryParameters,
            out string errorString)
        {
            if (queryParameters == null)
            {
                errorString = "Optimization parameters are required.";
                return null;
            }

            return GetJsonObjectFromAPI<OptimizationTimePrediction>(queryParameters,
                R4MEInfrastructureSettings.TimePrediction, HttpMethodType.Post, out errorString);
        }

        /// <summary>
        ///     Updates an existing optimization problem
        /// </summary>
        /// <param name="optimizationParameters">Parameters for updating an optimization</param>
        /// <param name="errorString">Error string</param>
        /// <returns>Updated optimization</returns>
        public DataObject UpdateOptimization(OptimizationParameters optimizationParameters, out string errorString)
        {
            var result = GetJsonObjectFromAPI<DataObject>(optimizationParameters,
                R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Put,
                false,
                out errorString);

            return result;
        }

        /// <summary>
        ///     The response returned by the remove optimization command
        /// </summary>
        [DataContract]
        private sealed class RemoveOptimizationResponse
        {
            /// <value>True if an optimization was removed successfuly </value>
            [System.Runtime.Serialization.DataMember(Name = "status")]
            public bool Status { get; set; }

            /// <value>The number of the removed optimizations </value>
            [System.Runtime.Serialization.DataMember(Name = "removed")]
            public int Removed { get; set; }
        }

        /// <summary>
        ///     The request parameters for an optimization removing
        /// </summary>
        [DataContract]
        private sealed class RemoveOptimizationRequest : GenericParameters
        {
            /// <value>If true will be redirected</value>
            [HttpQueryMemberAttribute(Name = "redirect", EmitDefaultValue = false)]
            public int Redirect { get; set; }

            /// <value>The array of the optimization problem IDs to be removed</value>
            [System.Runtime.Serialization.DataMember(Name = "optimization_problem_ids", EmitDefaultValue = false)]
            public string[] OptimizationProblemIds { get; set; }
        }

        /// <summary>
        ///     Remove an existing optimization belonging to an user.
        /// </summary>
        /// <param name="optimizationProblemID"> Optimization Problem ID </param>
        /// <param name="errorString"> Returned error string in case of the processs failing </param>
        /// <returns> Result status true/false </returns>
        public bool RemoveOptimization(string[] optimizationProblemIDs, out string errorString)
        {
            var remParameters = new RemoveOptimizationRequest
            {
                Redirect = 0,
                OptimizationProblemIds = optimizationProblemIDs
            };

            var response = GetJsonObjectFromAPI<RemoveOptimizationResponse>(remParameters,
                R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Delete,
                out errorString);
            if (response != null)
            {
                if (response.Status && response.Removed > 0) return true;
                return false;
            }

            if (errorString == "")
                errorString = "Error removing optimization";
            return false;
        }

        /// <summary>
        ///     The response from a destination removing process from an optimization
        /// </summary>
        [DataContract]
        private sealed class RemoveDestinationFromOptimizationResponse
        {
            /// <value>True if a destination was successuly removed from an optimization</value>
            [System.Runtime.Serialization.DataMember(Name = "deleted")]
            public bool Deleted { get; set; }

            /// <value>ID of a removed destination</value>
            [System.Runtime.Serialization.DataMember(Name = "route_destination_id")]
            public int RouteDestinationId { get; set; }
        }

        /// <summary>
        ///     Removes a destination from an optimization
        /// </summary>
        /// <param name="optimizationId">optimization problem ID</param>
        /// <param name="destinationId">ID of a destination to be removed from an optimziation</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>True if  destination as removed from an optimization, otherwise - false</returns>
        public bool RemoveDestinationFromOptimization(string optimizationId, int destinationId, out string errorString)
        {
            var genericParameters = new GenericParameters();
            genericParameters.ParametersCollection.Add("optimization_problem_id", optimizationId);
            genericParameters.ParametersCollection.Add("route_destination_id", destinationId.ToString());

            var response = GetJsonObjectFromAPI<RemoveDestinationFromOptimizationResponse>(genericParameters,
                R4MEInfrastructureSettings.GetAddress,
                HttpMethodType.Delete,
                out errorString);

            return response != null && response.Deleted ? true : false;
        }

        #endregion

        #region Hybrid Optimization

        /// <summary>
        ///     Returns a hybrid optimization for the specified date
        /// </summary>
        /// <param name="hybridOptimizationParameters">The hybrid optimization parameters containing schedule date and timezone</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>A hYbrid optimization object</returns>
        public DataObject GetHybridOptimization(HybridOptimizationParameters hybridOptimizationParameters,
            out string errorString)
        {
            var result = GetJsonObjectFromAPI<DataObject>(hybridOptimizationParameters,
                R4MEInfrastructureSettings.HybridOptimization,
                HttpMethodType.Get,
                out errorString);

            return result;
        }

        /// <summary>
        ///     Adds the depots to a hybrid optimization
        /// </summary>
        /// <param name="hybridDepotParameters">
        ///     The hybrid depot parameters containing parameters:
        ///     optimization_problem_id, delete_old_depots, new_depots
        /// </param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>True if the depots were added to an optimization successfuly, otherwise - false</returns>
        public bool AddDepotsToHybridOptimization(HybridDepotParameters hybridDepotParameters, out string errorString)
        {
            var result = GetJsonObjectFromAPI<StatusResponse>(hybridDepotParameters,
                R4MEInfrastructureSettings.HybridDepots,
                HttpMethodType.Post,
                out errorString);

            return result != null
                ? result.GetType() == typeof(StatusResponse)
                    ? result.Status
                    : false
                : false;
        }

        #endregion

        #region Routes

        /// <summary>
        ///     Returns a route by route ID
        /// </summary>
        /// <param name="routeParameters">The route parameters containg a route ID</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>A route object</returns>
        public DataObjectRoute GetRoute(RouteParametersQuery routeParameters, out string errorString)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute>(routeParameters,
                R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Get,
                out errorString);

            #region Shift the route date and route time to make them as shown in the web app.

            if (result != null && result.GetType() == typeof(DataObjectRoute) && routeParameters.ShiftByTimeZone)
                result = ShiftRouteDateTimeByTz(result);

            #endregion

            return result;
        }

        /// <summary>Gets a route with encoded polyline strings for its path points.</summary>
        /// <param name="routeId">The route ID.</param>
        /// <param name="errorString">An empty string on success or an error description on failure.</param>
        /// <returns>The complete route response, including its encoded path and stop paths, or null when unavailable.</returns>
        public JObject GetRouteCompressedPathPoints(string routeId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(routeId))
            {
                errorString = "A route ID is required.";
                return null;
            }

            var request = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            request.ParametersCollection.Add("route_id", routeId);
            request.ParametersCollection.Add("route_path_output", "Points");
            request.ParametersCollection.Add("compress_path_points", "true");
            var json = GetStringResponseFromAPI(request, R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Compressed route path request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Compressed route path response was not a JSON object.";
                return null;
            }
        }

        /// <summary>
        ///     Shift the route date and route time to make them as shown in the web app.
        /// </summary>
        /// <param name="route">Input route object</param>
        /// <returns>Modified route object</returns>
        public DataObjectRoute ShiftRouteDateTimeByTz(DataObjectRoute route)
        {
            var tz = R4MeUtils.GetLocalTimeZone();
            var totalTime = (long) (route.Parameters.RouteDate + route.Parameters.RouteTime);

            totalTime += tz;

            route.Parameters.RouteDate = totalTime / 86400 * 86400;
            route.Parameters.RouteTime = (int) (totalTime - route.Parameters.RouteDate);

            return route;
        }

        /// <summary>
        ///     Returns array of the routes limited by the parameters: offset and limit.
        /// </summary>
        /// <param name="routeParameters">The route parameters containing the parameters: offset, limit</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>An array of the routes</returns>
        public DataObjectRoute[] GetRoutes(RouteParametersQuery routeParameters, out string errorString)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute[]>(routeParameters,
                R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Get,
                out errorString);

            if (result != null && result.GetType() == typeof(DataObjectRoute[]) && routeParameters.ShiftByTimeZone)
            {
                var lsRoutes = new List<DataObjectRoute>();

                foreach (var route in result) lsRoutes.Add(ShiftRouteDateTimeByTz(route));
            }

            return result;
        }

        /// <summary>
        ///     Returns a route ID from the first route of an optimization
        /// </summary>
        /// <param name="optimizationProblemId">Optimization problem ID</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>A route ID</returns>
        public string GetRouteId(string optimizationProblemId, out string errorString)
        {
            var genericParameters = new GenericParameters();
            genericParameters.ParametersCollection.Add("optimization_problem_id", optimizationProblemId);
            genericParameters.ParametersCollection.Add("wait_for_final_state", "1");

            var response = GetJsonObjectFromAPI<DataObject>(genericParameters,
                R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Get,
                out errorString);

            return response != null && response.Routes != null && response.Routes.Length > 0
                ? response.Routes[0].RouteId
                : null;
        }

        /// <summary>
        ///     Updates route by the rotue parameters
        /// </summary>
        /// <param name="routeParameters">The route parameters</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>A route</returns>
        public DataObjectRoute UpdateRoute(RouteParametersQuery routeParameters, out string errorString)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute>(routeParameters,
                R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Put,
                out errorString);

            if (result != null && result.GetType() == typeof(DataObjectRoute) && routeParameters.ShiftByTimeZone)
                result = ShiftRouteDateTimeByTz(result);

            return result;
        }

        /// <summary>Updates a legacy route with explicit overrides for its approval and unlink flags.</summary>
        /// <param name="routeParameters">The route query and body parameters.</param>
        /// <param name="approvedForExecution">The JSON Boolean to send, or null to keep the typed request's behavior.</param>
        /// <param name="unlinkFromMasterOptimization">The JSON Boolean to send, or null to keep the typed request's behavior.</param>
        /// <param name="errorString">The error message when the request fails.</param>
        /// <returns>The updated route, or null when unavailable.</returns>
        public DataObjectRoute UpdateRouteWithFlags(RouteParametersQuery routeParameters, bool? approvedForExecution,
            bool? unlinkFromMasterOptimization, out string errorString)
        {
            if (routeParameters == null)
            {
                errorString = "Route parameters are required.";
                return null;
            }

            if (!approvedForExecution.HasValue && !unlinkFromMasterOptimization.HasValue)
                return UpdateRoute(routeParameters, out errorString);

            HttpContent content;
            try
            {
                content = CreateLegacyRouteUpdateContent(routeParameters, approvedForExecution,
                    unlinkFromMasterOptimization);
            }
            catch (Exception error) when (error is System.Text.Json.JsonException || error is JsonException)
            {
                errorString = "Unable to serialize the route update.";
                return null;
            }

            using (content)
            {
                var result = GetJsonObjectFromAPI<DataObjectRoute>(routeParameters,
                    R4MEInfrastructureSettings.RouteHost,
                    HttpMethodType.Put,
                    content,
                    out errorString);

                if (result != null && routeParameters.ShiftByTimeZone)
                    result = ShiftRouteDateTimeByTz(result);

                return result;
            }
        }

        private static HttpContent CreateLegacyRouteUpdateContent(RouteParametersQuery routeParameters,
            bool? approvedForExecution, bool? unlinkFromMasterOptimization)
        {
            const string approvalKey = "approved_for_execution";
            const string unlinkKey = "unlink_from_master_optimization";
            var serialized = Encoding.UTF8.GetBytes(R4MeUtils.SerializeObjectToJson(routeParameters));
            var reader = new Utf8JsonReader(serialized, new JsonReaderOptions { MaxDepth = int.MaxValue });
            var unchangedStart = 0;
            var hasMembers = false;

            // Copy the legacy JSON verbatim except for the requested top-level Boolean values.
            using (var output = new MemoryStream())
            {
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == 0)
                    {
                        var objectEnd = (int)reader.TokenStartIndex;
                        output.Write(serialized, unchangedStart, objectEnd - unchangedStart);
                        if (approvedForExecution.HasValue)
                        {
                            WriteRouteUpdateFlag(output, approvalKey, approvedForExecution.Value, hasMembers);
                            hasMembers = true;
                        }
                        if (unlinkFromMasterOptimization.HasValue)
                            WriteRouteUpdateFlag(output, unlinkKey, unlinkFromMasterOptimization.Value, hasMembers);

                        output.Write(serialized, objectEnd, serialized.Length - objectEnd);
                        var content = new ByteArrayContent(output.ToArray());
                        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                        return content;
                    }

                    if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1)
                        continue;

                    hasMembers = true;
                    bool? value;
                    switch (reader.GetString())
                    {
                        case approvalKey:
                            value = approvedForExecution;
                            approvedForExecution = null;
                            break;
                        case unlinkKey:
                            value = unlinkFromMasterOptimization;
                            unlinkFromMasterOptimization = null;
                            break;
                        default:
                            continue;
                    }

                    if (!value.HasValue)
                        continue;

                    if (!reader.Read() || (reader.TokenType != JsonTokenType.True && reader.TokenType != JsonTokenType.False))
                        throw new System.Text.Json.JsonException("The serialized route flag is not a Boolean.");

                    var valueStart = (int)reader.TokenStartIndex;
                    output.Write(serialized, unchangedStart, valueStart - unchangedStart);
                    var replacement = Encoding.UTF8.GetBytes(value.Value ? "true" : "false");
                    output.Write(replacement, 0, replacement.Length);
                    unchangedStart = (int)reader.BytesConsumed;
                }
            }

            throw new System.Text.Json.JsonException("The serialized route is not a JSON object.");
        }

        private static void WriteRouteUpdateFlag(Stream output, string key, bool value, bool hasMembers)
        {
            var separator = hasMembers ? "," : "";
            var fragment = Encoding.UTF8.GetBytes(separator + "\"" + key + "\":" + (value ? "true" : "false"));
            output.Write(fragment, 0, fragment.Length);
        }

        /// <summary>Changes the name of a route through the legacy rename action.</summary>
        /// <param name="routeId">The ID of the route to rename.</param>
        /// <param name="routeName">The new name, preserved as supplied.</param>
        /// <param name="errorString">An empty string when no input, request or parsing error occurred.</param>
        /// <returns>The complete JSON object, including the API's success or error fields, or null when unavailable.</returns>
        public JObject RenameRoute(string routeId, string routeName, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(routeId) || string.IsNullOrWhiteSpace(routeName))
            {
                errorString = "A route ID and new route name are required.";
                return null;
            }

            return CompleteAsyncRequest(() => RenameRouteCoreAsync(routeId, routeName), out errorString);
        }

        private async Task<Tuple<JObject, string>> RenameRouteCoreAsync(string routeId, string routeName)
        {
            try
            {
                var query = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey))
                    query.ParametersCollection.Add("api_key", _mApiKey);
                query.ParametersCollection.Add("format", "json");
                var uri = new Uri(R4MEInfrastructureSettings.RouteRename + query.Serialize());
                var fields = new[]
                {
                    new KeyValuePair<string, string>("route_id", routeId),
                    new KeyValuePair<string, string>("route_name", routeName)
                };

                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var content = new FormUrlEncodedContent(fields))
                using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, content)
                    .ConfigureAwait(false))
                using (response.RequestMessage)
                {
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create((JObject)null, "Route rename request failed (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                    var json = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(json))
                        return Tuple.Create((JObject)null, string.Empty);

                    var result = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                    return Tuple.Create(result, string.Empty);
                }
            }
            catch (JsonException)
            {
                return Tuple.Create((JObject)null, "Route rename response was not a JSON object.");
            }
            catch (Exception)
            {
                return Tuple.Create((JObject)null, "Route rename request failed.");
            }
        }

        private DataObjectRoute RemoveDuplicatedAddressesFromRoute(DataObjectRoute route, bool ShiftByTimeZone = false)
        {
            var lsAddress = new List<Address>();

            foreach (var addr1 in route.Addresses)
                if (!lsAddress.Contains(addr1) &&
                    lsAddress
                        .Where(x => x.RouteDestinationId == addr1.RouteDestinationId)
                        .FirstOrDefault() == null)
                    lsAddress.Add(addr1);

            route.Addresses = lsAddress.ToArray();

            if (route != null && route.GetType() == typeof(DataObjectRoute) && ShiftByTimeZone)
                route = ShiftRouteDateTimeByTz(route);

            return route;
        }

        /// <summary>
        ///     Update route by changed DataObjectRoute object directly.
        /// </summary>
        /// <param name="route">A route of the DataObjectRoute type as input parameters.</param>
        /// <param name="initialRoute">An initial route before update.</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>Updated route</returns>
        public DataObjectRoute UpdateRoute(DataObjectRoute route, DataObjectRoute initialRoute, out string errorString)
        {
            errorString = "";
            _parseWithNewtonJson = true;

            if (initialRoute == null)
            {
                errorString = "An initial route should be specified";
                return null;
            }

            if (route == null)
            {
                errorString = "A route should be specified";
                return null;
            }

            if (route.Addresses == null || initialRoute.Addresses == null)
            {
                errorString = "The initial and modified route addresses should be specified";
                return null;
            }

            route = RemoveDuplicatedAddressesFromRoute(route);
            initialRoute = RemoveDuplicatedAddressesFromRoute(initialRoute);

            #region // ApprovedForExecution

            var approvedForExecution = "";

            if (initialRoute.ApprovedForExecution != route.ApprovedForExecution)
            {
                approvedForExecution = string.Concat("{\"approved_for_execution\": ",
                    route.ApprovedForExecution ? "true" : "false", "}");

                var genParams = new RouteParametersQuery
                {
                    RouteId = initialRoute.RouteId
                };

                var content = new StringContent(approvedForExecution, Encoding.UTF8, "application/json");

                initialRoute = GetJsonObjectFromAPI<DataObjectRoute>
                (genParams, R4MEInfrastructureSettings.RouteHost,
                    HttpMethodType.Put, content, out errorString);

                if (initialRoute == null) return null;
            }

            #endregion

            #region // Resequence if sequence was changed

            var destinationUpdates = new JArray();

            foreach (var addr1 in initialRoute.Addresses)
            {
                var addr = route.Addresses.Where(x => x.RouteDestinationId == addr1.RouteDestinationId)
                    .FirstOrDefault();

                if (addr != null && (addr.SequenceNo != addr1.SequenceNo || addr.IsDepot != addr1.IsDepot))
                {
                    var update = new JObject { ["route_destination_id"] = addr1.RouteDestinationId };

                    if (addr.SequenceNo != addr1.SequenceNo)
                        update["sequence_no"] = addr.SequenceNo;
                    if (addr.IsDepot != addr1.IsDepot)
                        update["is_depot"] = addr.IsDepot;

                    destinationUpdates.Add(update);
                }
            }

            if (destinationUpdates.Count > 0)
            {
                var resequenceJson = new JObject { ["addresses"] = destinationUpdates }.ToString(Formatting.None);

                var genParams = new RouteParametersQuery
                {
                    RouteId = initialRoute.RouteId
                };

                var content = new StringContent(resequenceJson, Encoding.UTF8, "application/json");

                initialRoute = GetJsonObjectFromAPI<DataObjectRoute>
                (genParams, R4MEInfrastructureSettings.RouteHost,
                    HttpMethodType.Put, content, out errorString);

                if (initialRoute == null) return null;
            }

            #endregion

            #region // Update Route Parameters

            if ((route?.Parameters ?? null) != null)
            {
                var updatableRouteParametersProperties = R4MeUtils
                    .GetPropertiesWithDifferentValues(route.Parameters, initialRoute.Parameters, out errorString);

                if (updatableRouteParametersProperties != null && updatableRouteParametersProperties.Count > 0)
                {
                    var dynamicRouteProperties = new Route4MeDynamicClass();

                    dynamicRouteProperties.CopyPropertiesFromClass(route.Parameters, updatableRouteParametersProperties,
                        out var errorString0);

                    var routeParamsJsonString =
                        R4MeUtils.SerializeObjectToJson(dynamicRouteProperties.DynamicProperties, true);

                    routeParamsJsonString = string.Concat("{\"parameters\":", routeParamsJsonString, "}");

                    var genParams = new RouteParametersQuery
                    {
                        RouteId = initialRoute.RouteId
                    };

                    var content = new StringContent(routeParamsJsonString, Encoding.UTF8, "application/json");

                    initialRoute = GetJsonObjectFromAPI<DataObjectRoute>
                    (genParams, R4MEInfrastructureSettings.RouteHost,
                        HttpMethodType.Put, content, out errorString);
                }
            }

            #endregion

            if (initialRoute == null) return null;

            #region // Update Route Addresses

            var lsUpdatedAddresses = new List<Address>();

            if ((route?.Addresses ?? null) != null && route.Addresses.Length > 0)
                foreach (var address in route.Addresses)
                {
                    var initialAddress = initialRoute.Addresses
                        .Where(x => x.RouteDestinationId == address.RouteDestinationId)
                        .FirstOrDefault();

                    if (initialAddress == null)
                        initialAddress = initialRoute.Addresses
                            .Where(x => x.AddressString == address.AddressString)
                            .FirstOrDefault();

                    if (initialAddress == null) continue;

                    var updatableAddressProperties = R4MeUtils
                        .GetPropertiesWithDifferentValues(address, initialAddress, out errorString);

                    if (updatableAddressProperties.Contains("IsDepot")) updatableAddressProperties.Remove("IsDepot");
                    if (updatableAddressProperties.Contains("SequenceNo"))
                        updatableAddressProperties.Remove("SequenceNo");
                    if (updatableAddressProperties.Contains("OptimizationProblemId")
                        && updatableAddressProperties.Count == 1)
                        updatableAddressProperties.Remove("OptimizationProblemId");

                    if (updatableAddressProperties != null && updatableAddressProperties.Count > 0)
                    {
                        var dynamicAddressProperties = new Route4MeDynamicClass();

                        dynamicAddressProperties.CopyPropertiesFromClass(address, updatableAddressProperties,
                            out var errorString0);

                        var addressParamsJsonString =
                            R4MeUtils.SerializeObjectToJson(dynamicAddressProperties.DynamicProperties, true);

                        var genParams = new RouteParametersQuery
                        {
                            RouteId = initialRoute.RouteId,
                            RouteDestinationId = address.RouteDestinationId
                        };

                        var content = new StringContent(addressParamsJsonString, Encoding.UTF8, "application/json");

                        var updatedAddress = GetJsonObjectFromAPI<Address>
                        (genParams, R4MEInfrastructureSettings.GetAddress,
                            HttpMethodType.Put, content, out errorString);

                        if (updatedAddress == null) return null;

                        updatedAddress.IsDepot = initialAddress.IsDepot;
                        updatedAddress.SequenceNo = initialAddress.SequenceNo;

                        if ((address?.Notes?.Length ?? -1) > 0)
                        {
                            var addressNotes = new List<AddressNote>();

                            foreach (var note1 in address.Notes)
                                if ((note1?.NoteId ?? null) == -1)
                                {
                                    var noteParameters = new NoteParameters
                                    {
                                        RouteId = initialRoute.RouteId,
                                        AddressId = updatedAddress.RouteDestinationId != null
                                            ? (int) updatedAddress.RouteDestinationId
                                            : note1.RouteDestinationId,
                                        Latitude = note1.Latitude,
                                        Longitude = note1.Longitude
                                    };

                                    if (note1.ActivityType != null) noteParameters.ActivityType = note1.ActivityType;
                                    if (note1.DeviceType != null) noteParameters.DeviceType = note1.DeviceType;

                                    var noteContent = note1.Contents != null ? note1.Contents : null;

                                    if (noteContent != null) noteParameters.StrNoteContents = noteContent;

                                    Dictionary<string, string> customNotes = null;

                                    if ((note1?.CustomTypes?.Length ?? -1) > 0)
                                    {
                                        customNotes = new Dictionary<string, string>();

                                        foreach (var customNote in note1.CustomTypes)
                                            customNotes.Add("custom_note_type[" + customNote.NoteCustomTypeID + "]",
                                                customNote.NoteCustomValue);
                                    }

                                    if (customNotes != null) noteParameters.CustomNoteTypes = customNotes;

                                    if (note1.UploadUrl != null) noteParameters.StrFileName = note1.UploadUrl;

                                    var addedNote = AddAddressNote(noteParameters, out var errorString3);
                                    if (errorString3 != "") errorString += "\nNote Adding Error: " + errorString3;

                                    if (addedNote != null) addressNotes.Add(addedNote);
                                }
                                else
                                {
                                    addressNotes.Add(note1);
                                }

                            address.Notes = addressNotes.ToArray();
                            updatedAddress.Notes = addressNotes.ToArray();
                        }

                        if (updatedAddress != null && updatedAddress.GetType() == typeof(Address))
                        {
                            var addressIndex = Array.IndexOf(initialRoute.Addresses, initialAddress);
                            if (addressIndex > -1) initialRoute.Addresses[addressIndex] = updatedAddress;
                        }
                    }
                }

            #endregion

            return initialRoute;
        }

        /// <summary>
        ///     The response from a route duplicating process
        /// </summary>
        [DataContract]
        public sealed class DuplicateRouteResponse
        {
            /// If true, the route(s) duplicated successfully
            [System.Runtime.Serialization.DataMember(Name = "status")]
            public bool Status { get; set; }

            /// An array of the duplicated route IDs
            [System.Runtime.Serialization.DataMember(Name = "route_ids")]
            public string[] RouteIDs { get; set; }
        }

        /// <summary>
        ///     Duplicates a route
        /// </summary>
        /// <param name="queryParameters">The query parameters containing a route ID to be duplicated</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>DuplicateRouteResponse type object</returns>
        public DuplicateRouteResponse DuplicateRoute(RouteParametersQuery queryParameters, out string errorString)
        {
            //queryParameters.ParametersCollection["to"] = "none";
            var response = GetJsonObjectFromAPI<DuplicateRouteResponse>(queryParameters,
                R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Post,
                out errorString);

            return response;
        }

        /// <summary>
        ///     The response from the route deleting process
        /// </summary>
        [DataContract]
        private sealed class DeleteRouteResponse
        {
            /// <value>If true, the route was deleted successfuly</value>
            [System.Runtime.Serialization.DataMember(Name = "deleted")]
            public bool Deleted { get; set; }

            /// <value>The array of the error strings</value>
            [System.Runtime.Serialization.DataMember(Name = "errors")]
            public List<string> Errors { get; set; }

            /// <value>The deleted route ID</value>
            [System.Runtime.Serialization.DataMember(Name = "route_id")]
            public string RouteId { get; set; }

            /// <value>The array of the deleted routes IDs</value>
            [System.Runtime.Serialization.DataMember(Name = "route_ids")]
            public string[] RouteIds { get; set; }
        }

        /// <summary>
        ///     Removes the routes from a user's account
        /// </summary>
        /// <param name="routeIds">The array of the route IDs to be removed</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>Array of the removed routes IDs</returns>
        public string[] DeleteRoutes(string[] routeIds, out string errorString)
        {
            var str_route_ids = "";

            foreach (var routeId in routeIds)
            {
                if (str_route_ids.Length > 0) str_route_ids += ",";
                str_route_ids += routeId;
            }

            var genericParameters = new GenericParameters();

            genericParameters.ParametersCollection.Add("route_id", str_route_ids);

            var response = GetJsonObjectFromAPI<DeleteRouteResponse>(genericParameters,
                R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Delete,
                out errorString);

            return response?.RouteIds ?? null;
        }

        /// <summary>
        ///     Merges the routes
        /// </summary>
        /// <param name="mergeRoutesParameters">
        ///     The parameters containing:
        ///     <para>RouteIds: IDs of the routes to be merged</para>
        ///     <para>DepotAddress: a depot address of the merged route</para>
        ///     <para>RemoveOrigin: if true, the origin routes will be removed</para>
        ///     <para>DepotLat: the depot's latitude</para>
        ///     <para>DepotLng: the depot's longitude</para>
        /// </param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>True if the routes were merged successfuly</returns>
        public bool MergeRoutes(MergeRoutesQuery mergeRoutesParameters, out string errorString)
        {
            var roParames = new GenericParameters();

            var keyValues = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("route_ids", mergeRoutesParameters.RouteIds),
                new KeyValuePair<string, string>("depot_address", mergeRoutesParameters.DepotAddress),
                new KeyValuePair<string, string>("remove_origin", mergeRoutesParameters.RemoveOrigin ? "true" : "false"),
                new KeyValuePair<string, string>("depot_lat", mergeRoutesParameters.DepotLat.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("depot_lng", mergeRoutesParameters.DepotLng.ToString(CultureInfo.InvariantCulture))
            };

            using (HttpContent httpContent = new FormUrlEncodedContent(keyValues))
            {
                var response = GetJsonObjectFromAPI<StatusResponse>
                (roParames, R4MEInfrastructureSettings.MergeRoutes,
                    HttpMethodType.Post, httpContent, out errorString);

                return response != null && response.Status ? true : false;
            }

            ;
        }

        /// <summary>
        ///     Resequences/roptimizes a route. TO DO: this endpoint seems to be deprecated and should be disabled
        /// </summary>
        /// <param name="roParames">The parameters for reoptimizng</param>
        /// <param name="errorString">Error string</param>
        /// <returns>True, if a route reoptimized/resequences successfully</returns>
        [Obsolete("The method is obsolete, use the method ReoptimizeRoute instead.")]
        public bool ResequenceReoptimizeRoute(Dictionary<string, string> roParames, out string errorString)
        {
            var request = new RouteParametersQuery
            {
                RouteId = roParames["route_id"],
                DisableOptimization = roParames["disable_optimization"] == "1" ? true : false,
                Optimize = roParames["optimize"]
            };

            var response = GetJsonObjectFromAPI<StatusResponse>(
                request,
                R4MEInfrastructureSettings.RouteReoptimize,
                HttpMethodType.Get,
                out errorString);

            return response != null && response.Status ? true : false;
        }

        /// <summary>
        ///     Reoptimze a route
        /// </summary>
        /// <param name="queryParams">
        ///     Route query parameters containing parameters:
        ///     <para>ReOptimize = true, enables reoptimization of a route</para>
        ///     <para>Remaining=0 - disables resequencing of the remaining stops. </para>
        ///     <para>Remaining=1 - enables resequencing of the remaining stops. </para>
        /// </param>
        /// <param name="errorString">Error string</param>
        /// <returns>Reoptimized route</returns>
        public DataObjectRoute ReoptimizeRoute(RouteParametersQuery queryParams, out string errorString)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute>(queryParams,
                R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Put,
                out errorString);

            if (result != null && result.GetType() == typeof(DataObjectRoute) && queryParams.ShiftByTimeZone)
                result = ShiftRouteDateTimeByTz(result);

            return result;
        }

        /// <summary>
        ///     The request parameters for manually resequencing of a route
        /// </summary>
        [DataContract]
        private sealed class ManuallyResequenceRouteRequest : GenericParameters
        {
            /// <value>The route ID to be resequenced</value>
            [HttpQueryMemberAttribute(Name = "route_id", EmitDefaultValue = false)]
            public string RouteId { get; set; }

            /// <value>The manually resequenced addresses</value>
            [System.Runtime.Serialization.DataMember(Name = "addresses")]
            public AddressInfo[] Addresses { get; set; }
        }

        /// <summary>
        ///     The information about an address
        /// </summary>
        [DataContract]
        private class AddressInfo : GenericParameters
        {
            /// <value>The destination ID</value>
            [System.Runtime.Serialization.DataMember(Name = "route_destination_id")]
            public int DestinationId { get; set; }

            /// <value>The destination's sequence number in a route</value>
            [System.Runtime.Serialization.DataMember(Name = "sequence_no")]
            public int SequenceNo { get; set; }

            /// <value>If true the destination is depot</value>
            [System.Runtime.Serialization.DataMember(Name = "is_depot")]
            public bool IsDepot { get; set; }
        }

        /// <summary>
        ///     Re-sequences manually a route
        /// </summary>
        /// <param name="rParams">The parameters object RouteParametersQuery containing the parameter RouteId </param>
        /// <param name="addresses">The route addresses</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>A re-sequenced route</returns>
        public DataObjectRoute ManuallyResequenceRoute(RouteParametersQuery rParams, Address[] addresses,
            out string errorString)
        {
            var request = new ManuallyResequenceRouteRequest
            {
                RouteId = rParams.RouteId
            };

            var lsAddresses = new List<AddressInfo>();

            var iMaxSequenceNumber = 0;

            foreach (var address in addresses)
            {
                var aInfo = new AddressInfo
                {
                    DestinationId = address.RouteDestinationId != null ? (int) address.RouteDestinationId : -1,
                    SequenceNo = address.SequenceNo != null ? (int) address.SequenceNo : iMaxSequenceNumber
                };

                lsAddresses.Add(aInfo);

                iMaxSequenceNumber++;
            }

            request.Addresses = lsAddresses.ToArray();

            var route1 = GetJsonObjectFromAPI<DataObjectRoute>(request,
                R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Put,
                out errorString);


            if (route1 != null && route1.GetType() == typeof(DataObjectRoute) && rParams.ShiftByTimeZone)
                route1 = ShiftRouteDateTimeByTz(route1);

            return route1;
        }

        /// <summary>
        ///     Shares a route by an email
        /// </summary>
        /// <param name="roParames">
        ///     The RouteParametersQuery parameters object contains parameters:
        ///     <para>RouteId: a route ID to be shared</para>
        ///     <para>ResponseFormat: the response format</para>
        /// </param>
        /// <param name="Email">Recipient email</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>True if a route was shared</returns>
        public bool RouteSharing(RouteParametersQuery roParames, string Email, out string errorString)
        {
            var keyValues = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("recipient_email", Email)
            };

            using (HttpContent httpContent = new FormUrlEncodedContent(keyValues))
            {
                var response = GetJsonObjectFromAPI<StatusResponse>(
                    roParames,
                    R4MEInfrastructureSettings.RouteSharing,
                    HttpMethodType.Post,
                    httpContent,
                    out errorString);

                return response != null && response.Status ? true : false;
            }

            ;
        }

        /// <summary>
        ///     The request parameters for the route custom data updating process
        /// </summary>
        [DataContract]
        private sealed class UpdateRouteCustomDataRequest : GenericParameters
        {
            /// <value>A route ID to be updated</value>
            [HttpQueryMemberAttribute(Name = "route_id", EmitDefaultValue = false)]
            public string RouteId { get; set; }

            /// <value>A route destination ID to be updated</value>
            [HttpQueryMemberAttribute(Name = "route_destination_id", EmitDefaultValue = false)]
            public int? RouteDestinationId { get; set; }

            /// <value>The changed/new custom fields of a route destination</value>
            [System.Runtime.Serialization.DataMember(Name = "custom_fields", EmitDefaultValue = false)]
            public Dictionary<string, string> CustomFields { get; set; }
        }

        /// <summary>
        ///     Updates a route's custom data
        /// </summary>
        /// <param name="routeParameters">
        ///     The RouteParametersQuery object contains parameters:
        ///     <para>RouteId: a route ID to be updated</para>
        ///     <para>RouteDestinationId: the ID of the route destination to be updated</para>
        /// </param>
        /// <param name="customData">The keyvalue pairs of the type Dictionary<string, string></param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>Updated route destination</returns>
        public Address UpdateRouteCustomData(RouteParametersQuery routeParameters,
            Dictionary<string, string> customData, out string errorString)
        {
            if (routeParameters == null)
            {
                errorString = "The route parameters should be specified";
                return null;
            }

            var request = new UpdateRouteCustomDataRequest
            {
                RouteId = routeParameters.RouteId,
                RouteDestinationId = routeParameters.RouteDestinationId,
                CustomFields = customData
            };

            return GetJsonObjectFromAPI<Address>(request, R4MEInfrastructureSettings.GetAddress, HttpMethodType.Put,
                out errorString);
        }

        /// <summary>
        ///     The request parameters for the updating process of a route destination
        /// </summary>
        [DataContract]
        private sealed class UpdateRouteDestinationRequest : Address
        {
            /// <value>A route ID to be updated</value>
            [HttpQueryMemberAttribute(Name = "route_id", EmitDefaultValue = false)]
            public new string RouteId { get; set; }

            /// <value>A optimization ID to be updated</value>
            [HttpQueryMemberAttribute(Name = "optimization_problem_id", EmitDefaultValue = false)]
            public new string OptimizationProblemId { get; set; }

            /// <value>A route destination ID to be updated</value>
            [HttpQueryMemberAttribute(Name = "route_destination_id", EmitDefaultValue = false)]
            public new int? RouteDestinationId { get; set; }

            /*
            /// <value>The route destination alias</value>
            [DataMember(Name = "alias", EmitDefaultValue = false)]
            public string Alias { get; set; }

            /// <value>The first name of a person at the destination</value>
            [DataMember(Name = "first_name", EmitDefaultValue = false)]
            public string FirstName { get; set; }

            /// <value>The first name of a person at the destination</value>
            [DataMember(Name = "last_name", EmitDefaultValue = false)]
            public string LastName { get; set; }

            /// <value>The destination's address</value>
            [DataMember(Name = "address", EmitDefaultValue = false)]
            public string AddressString { get; set; }

            /// <value>The address stop type</value>
            [DataMember(Name = "address_stop_type", EmitDefaultValue = false)]
            public string AddressStopType { get; set; }

            /// <value>If true the destination is a depot</value>
            [DataMember(Name = "is_depot", EmitDefaultValue = false)]
            public bool? IsDepot { get; set; }

            /// <value>the latitude of the address</value>
            [DataMember(Name = "lat", EmitDefaultValue = false)]
            public double Latitude { get; set; }

            /// <value>the longitude of the address</value>
            [DataMember(Name = "lng", EmitDefaultValue = false)]
            public double Longitude { get; set; }

            /// <value>the sequence number of the address</value>
            [DataMember(Name = "sequence_no", EmitDefaultValue = false)]
            public int? SequenceNo { get; set; }

            /// <value>status flag to mark an address as visited (aka check in)</value>
            [DataMember(Name = "is_visited", EmitDefaultValue = false)]
            public bool? IsVisited { get; set; }

            /// <value>status flag to mark an address as departed (aka check out)</value>
            [DataMember(Name = "is_departed", EmitDefaultValue = false)]
            public bool? IsDeparted { get; set; }

            /// <value>the last known visited timestamp of this address</value>
            [DataMember(Name = "timestamp_last_visited", EmitDefaultValue = false)]
            public long? TimestampLastVisited { get; set; }

            /// <value>The last known departed timestamp of this address</value>
            [DataMember(Name = "timestamp_last_departed", EmitDefaultValue = false)]
            public long? TimestampLastDeparted { get; set; }

            /// <value>the address group</value>
            [DataMember(Name = "group", EmitDefaultValue = false)]
            public object Group { get; set; }

            //pass-through data about this route destination
            //the data will be visible on the manifest, website, and mobile apps
            /// <value>The customer PO of the address</value>
            [DataMember(Name = "customer_po", EmitDefaultValue = false)]
            public object CustomerPo { get; set; }

            //pass-through data about this route destination
            //the data will be visible on the manifest, website, and mobile apps
            /// <value>The invoice NO of the address</value>
            [DataMember(Name = "invoice_no", EmitDefaultValue = false)]
            public object InvoiceNo { get; set; }

            //pass-through data about this route destination
            //the data will be visible on the manifest, website, and mobile apps
            /// <value>The reference NO of the address</value>
            [DataMember(Name = "reference_no", EmitDefaultValue = false)]
            public object ReferenceNo { get; set; }

            //pass-through data about this route destination
            //the data will be visible on the manifest, website, and mobile apps
            /// <value>The order NO of the address</value>
            [DataMember(Name = "order_no", EmitDefaultValue = false)]
            public object OrderNo { get; set; }

            /// <value>The order ID of the address</value>
            [DataMember(Name = "order_id", EmitDefaultValue = false)]
            public int? OrderId { get; set; }

            /// <value>The weight of the cargo</value>
            [DataMember(Name = "weight", EmitDefaultValue = false)]
            public object Weight { get; set; }

            /// <value>The cost of the address</value>
            [DataMember(Name = "cost", EmitDefaultValue = false)]
            public object Cost { get; set; }

            /// <value>The revenue from the address</value>
            [DataMember(Name = "revenue", EmitDefaultValue = false)]
            public object Revenue { get; set; }

            //the cubic volume that this destination/order/line-item consumes/contains
            //this is how much space it will take up on a vehicle
            /// <value>The cubic volume of the cargo</value>
            [DataMember(Name = "cube", EmitDefaultValue = false)]
            public object Cube { get; set; }

            //the number of pieces/palllets that this destination/order/line-item consumes/contains on a vehicle
            /// <value>Number of pieces for an address</value>
            [DataMember(Name = "pieces", EmitDefaultValue = false)]
            public object Pieces { get; set; }

            /// <value>The address email</value>
            [DataMember(Name = "email", EmitDefaultValue = false)]
            public string Email { get; set; }

            /// <value>The address phone</value>
            [DataMember(Name = "phone", EmitDefaultValue = false)]
            public string Phone { get; set; }

            /// <value>The time window start</value>
            [DataMember(Name = "time_window_start", EmitDefaultValue = false)]
            public long? TimeWindowStart { get; set; }

            /// <value>The time window end</value>
            [DataMember(Name = "time_window_end", EmitDefaultValue = false)]
            public long? TimeWindowEnd { get; set; }

            // <value>The expected amount of time that will be spent at this address by the driver/user</value>
            [DataMember(Name = "time", EmitDefaultValue = false)]
            public long? Time { get; set; }

            //if present, the priority will sequence addresses in all the optimal routes so that
            //higher priority addresses are general at the beginning of the route sequence
            //1 is the highest priority, 100000 is the lowest
            /// <value>The priority level of an address</value>
            [DataMember(Name = "priority", EmitDefaultValue = false)]
            public int? Priority { get; set; }

            //generate optimal routes and driving directions to this curbside lat
            /// <value>The curbside latitude</value>
            [DataMember(Name = "curbside_lat", EmitDefaultValue = false)]
            public double? CurbsideLatitude { get; set; }

            //generate optimal routes and driving directions to the curbside lang
            /// <value>The curbside longitude</value>
            [DataMember(Name = "curbside_lng", EmitDefaultValue = false)]
            public double? CurbsideLongitude { get; set; }

            /// <value>The time window start 2</value>
            [DataMember(Name = "time_window_start_2", EmitDefaultValue = false)]
            public long? TimeWindowStart2 { get; set; }

            /// <value>The time window end 2</value>
            [DataMember(Name = "time_window_end_2", EmitDefaultValue = false)]
            public long? TimeWindowEnd2 { get; set; }

            /// <value>The custom fields of an address</value>
            [DataMember(Name = "custom_fields", EmitDefaultValue = false)]
            public Dictionary<string, string> CustomFields { get; set; }

            /// <value>The person's contact ID at an address</value>
            [DataMember(Name = "contact_id", EmitDefaultValue = false)]
            public int? ContactId { get; set; }
            */
        }

        /// <summary>
        ///     Updated a route destination
        /// </summary>
        /// <param name="addressParameters">Contains an address object</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>The updated address</returns>
        public Address UpdateRouteDestination(Address addressParameters, out string errorString)
        {
            var request = new UpdateRouteDestinationRequest
            {
                RouteId = addressParameters.RouteId,
                RouteDestinationId = addressParameters.RouteDestinationId
            };

            foreach (var propInfo in typeof(Address).GetProperties())
                propInfo.SetValue(request, propInfo.GetValue(addressParameters));

            return GetJsonObjectFromAPI<Address>(request, R4MEInfrastructureSettings.GetAddress, HttpMethodType.Put,
                out errorString);
        }

        /// <summary>
        ///     Updates an optimization destination
        /// </summary>
        /// <param name="addressParameters">Contains an address object</param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>The updated address</returns>
        public Address UpdateOptimizationDestination(Address addressParameters, out string errorString)
        {
            var request = new UpdateRouteDestinationRequest
            {
                OptimizationProblemId = addressParameters.OptimizationProblemId
            };

            foreach (var propInfo in typeof(Address).GetProperties())
                propInfo.SetValue(request, propInfo.GetValue(addressParameters));

            var dataObject = GetJsonObjectFromAPI<DataObject>(request, R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Put, out errorString);

            return dataObject?.Addresses?.Where(x => x.RouteDestinationId == addressParameters.RouteDestinationId)
                .FirstOrDefault() ?? null;
        }

        /// <summary>
        ///     Get schedule calendar from the user's account.
        /// </summary>
        /// <param name="scheduleCalendarParams">Query parameters</param>
        /// <param name="errorString">Error string</param>
        /// <returns>Schedule calendar of the member</returns>
        public ScheduleCalendarResponse GetScheduleCalendar(ScheduleCalendarQuery scheduleCalendarParams,
            out string errorString)
        {
            var response = GetJsonObjectFromAPI<ScheduleCalendarResponse>(scheduleCalendarParams,
                R4MEInfrastructureSettings.ScheduleCalendar,
                HttpMethodType.Get,
                out errorString);

            return response;
        }

        #endregion

        #region Tracking

        /// <summary>
        ///     Returns a last location of the device on the route
        /// </summary>
        /// <param name="parameters">
        ///     Contains the parameters:
        ///     <para>route_id: the route ID</para>
        ///     <para>device_tracking_history: If 1 device tracking history will be returned</para>
        /// </param>
        /// <param name="errorString">Returned error string in case of the processs failing</param>
        /// <returns>An optimization with the tracking data</returns>
        public DataObjectRoute GetLastLocation(RouteParametersQuery parameters, out string errorString)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute>(parameters,
                R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Get,
                false,
                out errorString);

            return result;
        }

        /// <summary>
        ///     The response from getting the device location history
        /// </summary>
        [DataContract]
        public sealed class GetDeviceLocationHistoryResponse
        {
            /// <value>The array of the TrackingHistory objects </value>
            [System.Runtime.Serialization.DataMember(Name = "data")]
            public TrackingHistory[] Data { get; set; }
        }

        /// <summary>
        ///     Returns device location history from the specified date range.
        /// </summary>
        /// <param name="gpsParameters">Query parameters</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>
        ///     If response contains not null data, returns object of the type GetDeviceLocationHistoryResponse.
        ///     If query was without error, but nothing was found, returns null.
        ///     If query failed, return error string.
        /// </returns>
        public DeviceLocationHistoryResponse GetDeviceLocationHistory(GPSParameters gpsParameters,
            out string errorString)
        {
            var result = GetJsonObjectFromAPI<DeviceLocationHistoryResponse>(gpsParameters,
                R4MEInfrastructureSettings.DeviceLocation,
                HttpMethodType.Get,
                false,
                out errorString);

            //var dataLength = ((DeviceLocationHistoryResponse)result).data.Length;

            return result?.Data == null || result.Data.Length == 0 ? null : result;
        }

        /// <summary>
        ///     Returns device location history as response text without deserializing it.
        /// </summary>
        /// <param name="gpsParameters">
        ///     The route and time filters. Set Format to "json", "xml", "csv", or "txt".
        ///     If Format is omitted, the API chooses its default format.
        /// </param>
        /// <param name="errorString">Error message text, or an empty string on success.</param>
        /// <returns>The response text, including an empty response, or null if the request fails.</returns>
        public string GetDeviceLocationHistoryRaw(GPSParameters gpsParameters, out string errorString)
        {
            return GetStringResponseFromAPI(gpsParameters, R4MEInfrastructureSettings.DeviceLocation,
                HttpMethodType.Get, out errorString);
        }

        /// <summary>Reads a route's tracking history using the published root legacy endpoint.</summary>
        /// <param name="routeId">The unescaped route ID.</param>
        /// <param name="timePeriod">A named period such as 30days, or custom for an explicit date range.</param>
        /// <param name="errorString">An empty string on HTTP success, or a fixed error description.</param>
        /// <param name="startDate">The start time in Unix seconds for a custom period.</param>
        /// <param name="endDate">The end time in Unix seconds for a custom period.</param>
        /// <returns>The complete response text, including an empty response, or null on failure.</returns>
        public string GetRouteTrackingHistory(string routeId, string timePeriod, out string errorString,
            long? startDate = null, long? endDate = null)
        {
            if (string.IsNullOrWhiteSpace(routeId))
            {
                errorString = "A route ID is required.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(timePeriod))
            {
                errorString = "A tracking time period is required.";
                return null;
            }

            var custom = string.Equals(timePeriod, "custom", StringComparison.Ordinal);
            if (custom && (!startDate.HasValue || !endDate.HasValue))
            {
                errorString = "A custom tracking period requires a start date and an end date.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("route_id", routeId);
            query.ParametersCollection.Add("time_period", timePeriod);
            if (custom)
            {
                query.ParametersCollection.Add("start_date", startDate.Value.ToString(CultureInfo.InvariantCulture));
                query.ParametersCollection.Add("end_date", endDate.Value.ToString(CultureInfo.InvariantCulture));
            }

            return CompleteAsyncRequest(() => SubmitLegacyRouteMutationAsync(
                R4MEInfrastructureSettings.MainHost + "/get_device_location.php", query, null,
                "Route tracking history",
                content => content == null ? Task.FromResult(string.Empty) : content.ReadAsStringAsync(),
                HttpMethod.Get), out errorString);
        }

        /// <summary>
        ///     Sets GPS info in the device
        /// </summary>
        /// <param name="gpsParameters">The parameters of the type GPSParameters</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>
        ///     The response containing parameters:
        ///     <para>status: if true GPD info was set successfuly on a device</para>
        ///     <para>tx_id: tracking info ID</para>
        /// </returns>
        public SetGpsResponse SetGPS(GPSParameters gpsParameters, out string errorString)
        {
            var result = GetJsonObjectFromAPI<SetGpsResponse>(gpsParameters,
                R4MEInfrastructureSettings.SetGpsHost,
                HttpMethodType.Get,
                false,
                out errorString);

            return result;
        }

        /// <summary>Records a GPS position using the legacy query-only POST request.</summary>
        /// <param name="parameters">The GPS position and device information. Null fields are omitted.</param>
        /// <param name="errorString">An empty string on success, or an input or request error.</param>
        /// <returns>The complete response text, including any status and tracking ID, or null on failure.</returns>
        public string CreateRouteTracking(RouteTrackingParameters parameters, out string errorString)
        {
            if (parameters == null)
            {
                errorString = "Route tracking parameters are required.";
                return null;
            }

            var request = new GenericParameters();
            var query = request.ParametersCollection;
            if (!string.IsNullOrEmpty(_mApiKey)) query.Add("api_key", _mApiKey);
            query.Add("frm", "JSON");
            if (parameters.MemberId.HasValue)
                query.Add("member_id", parameters.MemberId.Value.ToString(CultureInfo.InvariantCulture));
            if (parameters.RouteId != null) query.Add("route_id", parameters.RouteId);
            if (parameters.Course.HasValue)
                query.Add("course", parameters.Course.Value.ToString(CultureInfo.InvariantCulture));
            if (parameters.Speed.HasValue)
                query.Add("speed", parameters.Speed.Value.ToString("R", CultureInfo.InvariantCulture));
            if (parameters.Latitude.HasValue)
                query.Add("lat", parameters.Latitude.Value.ToString("R", CultureInfo.InvariantCulture));
            if (parameters.Longitude.HasValue)
                query.Add("lng", parameters.Longitude.Value.ToString("R", CultureInfo.InvariantCulture));
            if (parameters.DeviceType != null) query.Add("device_type", parameters.DeviceType);
            if (parameters.DeviceGuid != null) query.Add("device_guid", parameters.DeviceGuid);

            return CompleteAsyncRequest(() => CreateRouteTrackingCoreAsync(request), out errorString);
        }

        private async Task<Tuple<string, string>> CreateRouteTrackingCoreAsync(GenericParameters request)
        {
            try
            {
                var uri = new Uri(R4MEInfrastructureSettings.SetGpsHost + request.Serialize());
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, null)
                    .ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create((string)null, "Route tracking request failed (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                    var answer = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return Tuple.Create(answer, string.Empty);
                }
            }
            catch (Exception)
            {
                return Tuple.Create((string)null, "Route tracking request failed.");
            }
        }

        /// <summary>
        ///     The request parameters for the find asset process.
        /// </summary>
        [DataContract]
        private sealed class FindAssetRequest : GenericParameters
        {
            /// <value>The tracking code</value>
            [HttpQueryMemberAttribute(Name = "tracking", EmitDefaultValue = false)]
            public string Tracking { get; set; }
        }

        /// <summary>
        ///     Searchs for an asset
        /// </summary>
        /// <param name="tracking">The tracking code</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>The object of the type FindAssetResponse</returns>
        public FindAssetResponse FindAsset(string tracking, out string errorString)
        {
            var request = new FindAssetRequest {Tracking = tracking};

            return GetJsonObjectFromAPI<FindAssetResponse>(request, R4MEInfrastructureSettings.AssetTracking,
                HttpMethodType.Get, false, out errorString);
        }

        /// <summary>Looks up a route by an asset query.</summary>
        /// <param name="query">The asset query to look up.</param>
        /// <param name="errorString">An empty string on success or a fixed error description on failure.</param>
        /// <returns>The response text, including an empty response, or null on failure.</returns>
        public string FindAssetRoute(string query, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                errorString = "An asset query is required.";
                return null;
            }

            var request = new LegacyEncodedQueryParameters { ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey };
            request.ParametersCollection.Add("query", query);

            const string requestFailed = "Asset route lookup request failed.";
            try
            {
                var response = GetStringResponseFromAPI(request, R4MEInfrastructureSettings.AssetRouteLookup,
                    HttpMethodType.Get, out var transportError);
                errorString = string.IsNullOrEmpty(transportError) ? string.Empty : requestFailed;
                return errorString.Length == 0 ? response : null;
            }
            catch (UriFormatException)
            {
                errorString = requestFailed;
                return null;
            }
        }

        /// <summary>
        ///     Get user locations
        /// </summary>
        /// <param name="parameters">Query parameters</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An array of the user locations</returns>
        public UserLocation[] GetUserLocations(GenericParameters parameters, out string errorString)
        {
            var userLocations = GetJsonObjectFromAPI<UserLocation[]>(parameters,
                R4MEInfrastructureSettings.UserLocation,
                HttpMethodType.Get,
                false, out errorString);

            return userLocations;
        }

        public UserLocation[] GetUserLocationsAsync(GenericParameters parameters, out string errorString)
        {
            return CompleteAsyncRequest(() => GetJsonObjectFromAPIAsync<UserLocation[]>(parameters,
                R4MEInfrastructureSettings.UserLocation,
                HttpMethodType.Get,
                false), out errorString);
        }

        private const string InvalidUserLocationResponse = "User location response has an invalid JSON structure.";

        /// <summary>Searches the account's user locations by member ID, name or email.</summary>
        /// <param name="query">The search text.</param>
        /// <param name="errorString">An empty string on success or a fixed error description on failure.</param>
        /// <returns>The complete array or member-keyed object, or null on failure or an empty or JSON-null response.</returns>
        public JToken SearchUserLocations(string query, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                errorString = "A user location search query is required.";
                return null;
            }

            return ReadUserLocationResponse(query, out errorString);
        }

        /// <summary>Gets account user locations and selects positions that belong to the specified route.</summary>
        /// <param name="routeId">The route ID to match exactly against the returned positions.</param>
        /// <param name="errorString">An empty string on success or a fixed error description on failure.</param>
        /// <returns>The matching member records with their matching positions, an empty array if none match, or null on failure.</returns>
        /// <remarks>The SDK filters one account response. It keeps all fields on the returned members and positions.</remarks>
        public JObject[] GetUserLocationsForRoute(string routeId, out string errorString)
        {
            if (string.IsNullOrEmpty(routeId))
            {
                errorString = "A route ID is required.";
                return null;
            }

            var response = ReadUserLocationResponse(null, out errorString);
            if (!string.IsNullOrEmpty(errorString)) return null;

            try
            {
                return SelectUserLocationsForRoute(response, routeId);
            }
            catch (JsonException)
            {
                errorString = InvalidUserLocationResponse;
                return null;
            }
        }

        private JToken ReadUserLocationResponse(string query, out string errorString)
        {
            var request = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            if (query != null) request.ParametersCollection.Add("query", query);

            const string requestFailed = "User location request failed.";
            try
            {
                var json = GetStringResponseFromAPI(request, R4MEInfrastructureSettings.UserLocation,
                    HttpMethodType.Get, out var transportError);
                if (!string.IsNullOrEmpty(transportError))
                {
                    errorString = requestFailed;
                    return null;
                }

                errorString = string.Empty;
                if (string.IsNullOrWhiteSpace(json)) return null;

                var response = JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
                if (response == null || response.Type == JTokenType.Null) return null;
                if (response is JObject || response is JArray) return response;
                errorString = InvalidUserLocationResponse;
                return null;
            }
            catch (JsonException)
            {
                errorString = InvalidUserLocationResponse;
                return null;
            }
            catch (UriFormatException)
            {
                errorString = requestFailed;
                return null;
            }
        }

        private static JObject[] SelectUserLocationsForRoute(JToken response, string routeId)
        {
            if (response == null || response.Type == JTokenType.Null) return Array.Empty<JObject>();

            IEnumerable<JToken> records;
            if (response is JArray array) records = array;
            else if (response is JObject keyedMembers)
                records = keyedMembers.Properties().OrderBy(member => member.Name, StringComparer.Ordinal)
                    .Select(member => member.Value);
            else throw new JsonSerializationException("Expected an array or object of user locations.");

            var matches = new List<JObject>();
            foreach (var record in records)
            {
                if (record.Type == JTokenType.Null) continue;
                if (!(record is JObject member))
                    throw new JsonSerializationException("Expected a user location object.");

                var tracking = member["tracking"];
                if (tracking is JArray positions)
                {
                    var selected = positions.Where(position => IsUserLocationOnRoute(position, routeId)).ToArray();
                    if (selected.Length == 0) continue;
                    if (selected.Length != positions.Count) positions.ReplaceAll(selected);
                }
                else if (!IsUserLocationOnRoute(tracking, routeId)) continue;

                matches.Add(member);
            }

            if (matches.Count == 0) return Array.Empty<JObject>();

            // Detach the selected records so their Parent links do not retain excluded account data.
            if (response is JArray memberArray) memberArray.RemoveAll();
            else
                foreach (var member in matches)
                    ((JProperty)member.Parent).Value = JValue.CreateNull();

            return matches.ToArray();
        }

        private static bool IsUserLocationOnRoute(JToken position, string routeId)
        {
            if (position == null || position.Type == JTokenType.Null) return false;
            if (!(position is JObject fields))
                throw new JsonSerializationException("Expected a user location position object.");

            var positionRouteId = fields["route_id"];
            if (positionRouteId == null || positionRouteId.Type == JTokenType.Null) return false;
            if (positionRouteId.Type != JTokenType.String)
                throw new JsonSerializationException("Expected the user location route ID to be a string.");

            return string.Equals(positionRouteId.Value<string>(), routeId, StringComparison.Ordinal);
        }

        #endregion

        #region Drivers

        /// <summary>Gets the legacy driver listing without adding filters or pagination.</summary>
        /// <param name="errorString">An empty string on success; otherwise a description of the failure.</param>
        /// <returns>The complete JSON response, normally an array of driver rows, or null on failure or an empty body.</returns>
        public JToken ViewDrivers(out string errorString)
        {
            var json = GetStringResponseFromAPI(new GenericParameters(), R4MEInfrastructureSettings.ViewDrivers,
                HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Legacy drivers request failed.";
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Legacy drivers response was not valid JSON.";
                return null;
            }
        }

        #endregion

        #region Users

        /// <summary>
        ///     The response for the get users process
        /// </summary>
        [DataContract]
        public sealed class GetUsersResponse
        {
            /// <value>The array of the User objects</value>
            [System.Runtime.Serialization.DataMember(Name = "results")]
            public MemberResponseV4[] Results { get; set; }
        }

        /// <summary>
        ///     Returns the object containing array of the user objects
        /// </summary>
        /// <param name="parameters">Empty GenericParameters object</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>The object of the type GetUsersResponse</returns>
        public GetUsersResponse GetUsers(GenericParameters parameters, out string errorString)
        {
            var result = GetJsonObjectFromAPI<GetUsersResponse>(parameters,
                R4MEInfrastructureSettings.GetUsersHost,
                HttpMethodType.Get,
                out errorString);

            return result;
        }

        /// <summary>Gets users for the account through the legacy member endpoint with server defaults.</summary>
        /// <param name="errorString">An empty string on success, otherwise a description of the failure.</param>
        /// <returns>The complete JSON object containing the results, or null on failure, JSON null or an empty response.</returns>
        public JObject GetMemberUsers(out string errorString)
        {
            var parameters = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            var json = GetStringResponseFromAPI(parameters, R4MEInfrastructureSettings.ViewMemberUsers,
                HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Legacy member users request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Legacy member users response was not a JSON object.";
                return null;
            }
        }

        /// <summary>Lists one page of users for the account through the legacy member endpoint.</summary>
        /// <param name="limit">The maximum number of users requested in the page.</param>
        /// <param name="offset">The offset sent to the server.</param>
        /// <param name="errorString">An empty string on success, otherwise a description of the failure.</param>
        /// <returns>The complete JSON user rows, or null on failure or an empty response body.</returns>
        public JObject[] ListMemberUsers(int limit, int offset, out string errorString)
        {
            var parameters = new GenericParameters();
            parameters.ParametersCollection.Add("limit", limit.ToString(CultureInfo.InvariantCulture));
            parameters.ParametersCollection.Add("offset", offset.ToString(CultureInfo.InvariantCulture));

            var json = GetStringResponseFromAPI(parameters, R4MEInfrastructureSettings.ViewMemberUsers,
                HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Legacy member users request failed.";
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject[]>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Legacy member users response was not a JSON array of users.";
                return null;
            }
        }

        /// <summary>
        ///     Creates new sub-user(member) in the user's account
        /// </summary>
        /// <param name="memParams">An object of the type MemberParametersV4</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An object of the type MemberResponseV4</returns>
        public MemberResponseV4 CreateUser(MemberParametersV4 memParams, out string errorString)
        {
            return GetJsonObjectFromAPI<MemberResponseV4>(memParams, R4MEInfrastructureSettings.GetUsersHost,
                HttpMethodType.Post, out errorString);
        }

        /// <summary>
        ///     Removes a sub-user(member) from the user's account
        /// </summary>
        /// <param name="memParams">An object of the type MemberParametersV4 containg the parameter member_id</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>True if a member was successfuly removed from the user's account</returns>
        public bool UserDelete(MemberParametersV4 memParams, out string errorString)
        {
            var response = GetJsonObjectFromAPI<StatusResponse>(
                memParams,
                R4MEInfrastructureSettings.GetUsersHost,
                HttpMethodType.Delete,
                out errorString);

            return response == null ? false : response.Status ? true : false;
        }

        /// <summary>
        ///     Return a user by the parameter member_id
        /// </summary>
        /// <param name="memParams">An object of the type MemberParametersV4 containg the parameter member_id</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An object of the type MemberResponseV4</returns>
        public MemberResponseV4 GetUserById(MemberParametersV4 memParams, out string errorString)
        {
            return GetJsonObjectFromAPI<MemberResponseV4>(
                memParams,
                R4MEInfrastructureSettings.GetUsersHost,
                HttpMethodType.Get,
                out errorString);
        }

        /// <summary>
        ///     Updates a user
        /// </summary>
        /// <param name="memParams">An object of the type MemberParametersV4</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An object of the type MemberResponseV4</returns>
        public MemberResponseV4 UserUpdate(MemberParametersV4 memParams, out string errorString)
        {
            return GetJsonObjectFromAPI<MemberResponseV4>(memParams, R4MEInfrastructureSettings.GetUsersHost,
                HttpMethodType.Put, out errorString);
        }

        /// <summary>
        ///     Authenticates a user in the Route4Me system
        /// </summary>
        /// <param name="memParams">
        ///     An object of the type MemberParameters containing the parameters:
        ///     <para>StrEmail: user email</para>
        ///     <para>StrPassword: user password</para>
        ///     <para>Format: response format</para>
        /// </param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An object of the type MemberResponse</returns>
        public MemberResponse UserAuthentication(MemberParameters memParams, out string errorString)
        {
            var roParams = new MemberParameters();

            var keyValues = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("strEmail", memParams.StrEmail),
                new KeyValuePair<string, string>("strPassword", memParams.StrPassword),
                new KeyValuePair<string, string>("format", memParams.Format)
            };

            using (HttpContent httpContent = new FormUrlEncodedContent(keyValues))
            {
                return GetJsonObjectFromAPI<MemberResponse>(
                    roParams,
                    R4MEInfrastructureSettings.UserAuthentication,
                    HttpMethodType.Post,
                    httpContent,
                    out errorString);
            }

            ;
        }

        /// <summary>
        ///     Registrates a user in the Route4Me system
        /// </summary>
        /// <param name="memParams">An object of the type MemberParameters</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An object of the type MemberResponse</returns>
        public MemberResponse UserRegistration(MemberParameters memParams, out string errorString)
        {
            var roParams = new MemberParameters
            {
                Plan = memParams.Plan,
                MemberType = memParams.MemberType
            };

            var keyValues = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("strIndustry", memParams.StrIndustry),
                new KeyValuePair<string, string>("strFirstName", memParams.StrFirstName),
                new KeyValuePair<string, string>("strLastName", memParams.StrLastName),
                new KeyValuePair<string, string>("strEmail", memParams.StrEmail),
                new KeyValuePair<string, string>("format", memParams.Format),
                new KeyValuePair<string, string>("chkTerms", memParams.ChkTerms == 1 ? "1" : "0"),
                new KeyValuePair<string, string>("device_type", memParams.DeviceType),
                new KeyValuePair<string, string>("strPassword_1", memParams.StrPassword_1),
                new KeyValuePair<string, string>("strPassword_2", memParams.StrPassword_2)
            };

            using (HttpContent httpContent = new FormUrlEncodedContent(keyValues))
            {
                return GetJsonObjectFromAPI<MemberResponse>(roParams, R4MEInfrastructureSettings.UserRegistration,
                    HttpMethodType.Post, httpContent, out errorString);
            }

            ;
        }

        /// <summary>Submits a member's webinar registration and returns the full response text.</summary>
        /// <param name="parameters">The contact, member and webinar date fields to submit.</param>
        /// <param name="errorString">An empty string on HTTP success, or an input or request error.</param>
        /// <returns>The response text as sent by the API, or null on failure.</returns>
        public string RegisterForWebinar(WebinarRegistrationParameters parameters, out string errorString)
        {
            if (parameters?.EmailAddress == null || parameters.FirstName == null ||
                parameters.LastName == null || parameters.PhoneNumber == null ||
                parameters.CompanyName == null || !parameters.MemberId.HasValue ||
                parameters.WebinarDate == null)
            {
                errorString = "The webinar contact fields, member ID and webinar date are required.";
                return null;
            }

            var fields = new[]
            {
                new KeyValuePair<string, string>("email_address", parameters.EmailAddress),
                new KeyValuePair<string, string>("first_name", parameters.FirstName),
                new KeyValuePair<string, string>("last_name", parameters.LastName),
                new KeyValuePair<string, string>("phone_number", parameters.PhoneNumber),
                new KeyValuePair<string, string>("company_name", parameters.CompanyName),
                new KeyValuePair<string, string>("member_id", parameters.MemberId.Value.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("webinar_date", parameters.WebinarDate)
            };
            return CompleteAsyncRequest(() => RegisterForWebinarCoreAsync(fields), out errorString);
        }

        private async Task<Tuple<string, string>> RegisterForWebinarCoreAsync(
            IEnumerable<KeyValuePair<string, string>> fields)
        {
            try
            {
                var query = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey)) query.ParametersCollection.Add("api_key", _mApiKey);
                var endpoint = new Uri(R4MEInfrastructureSettings.WebinarRegistration + query.Serialize());
                using (var holder = _acquireHttpClientHolder(endpoint.GetLeftPart(UriPartial.Authority)))
                using (var body = new FormUrlEncodedContent(fields))
                using (var response = await holder.HttpClient.PostWithTimeoutAsync(endpoint.PathAndQuery, body)
                    .ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create((string)null, "Webinar registration failed (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                    var answer = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return Tuple.Create(answer, string.Empty);
                }
            }
            catch (Exception)
            {
                return Tuple.Create((string)null, "Webinar registration request failed.");
            }
        }

        /// <summary>
        ///     The request parameters for the session validation process.
        /// </summary>
        [DataContract]
        private sealed class ValidateSessionRequest : GenericParameters
        {
            /// <value>The session ID</value>
            [HttpQueryMemberAttribute(Name = "session_guid", EmitDefaultValue = false)]
            public string SessionGuid { get; set; }

            /// <value>The member ID</value>
            [HttpQueryMemberAttribute(Name = "member_id", EmitDefaultValue = false)]
            public int? MemberId { get; set; }

            /// <value>The response format (json, xml)</value>
            [HttpQueryMemberAttribute(Name = "format", EmitDefaultValue = false)]
            public string Format { get; set; }
        }

        /// <summary>
        ///     Validates user session
        /// </summary>
        /// <param name="memParams">An object of the type MemberParameters</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An object of the type MemberResponse</returns>
        public MemberResponse ValidateSession(MemberParameters memParams, out string errorString)
        {
            var request = new ValidateSessionRequest
            {
                SessionGuid = memParams.SessionGuid,
                MemberId = memParams.MemberId,
                Format = memParams.Format
            };

            return GetJsonObjectFromAPI<MemberResponse>(request, R4MEInfrastructureSettings.ValidateSession,
                HttpMethodType.Get, false, out errorString);
        }

        /// <summary>
        ///     Creates new user's configuration
        /// </summary>
        /// <param name="confParams">
        ///     An object of the type MemberConfigurationParameters containing the parameters:
        ///     <para>config_key: configuration key</para>
        ///     <para>config_value: configuration value</para>
        /// </param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An object of the type MemberConfigurationResponse</returns>
        public MemberConfigurationResponse CreateNewConfigurationKey(MemberConfigurationParameters confParams,
            out string errorString)
        {
            //confParams.PrepareForSerialization();
            return GetJsonObjectFromAPI<MemberConfigurationResponse>(confParams,
                R4MEInfrastructureSettings.UserConfiguration, HttpMethodType.Post, out errorString);
        }

        public MemberConfigurationResponse CreateNewConfigurationKey(MemberConfigurationParameters[] confParams,
            out string errorString)
        {
            var genParams = new GenericParameters();

            using (var httpContent = new StringContent(JSON.ToJSON(confParams), Encoding.UTF8, "application/json"))
            {
                var response = GetJsonObjectFromAPI<MemberConfigurationResponse>
                (genParams, R4MEInfrastructureSettings.UserConfiguration,
                    HttpMethodType.Post, httpContent, out errorString);

                return response;
            }

            ;
        }

        /// <summary>
        ///     Removes a user's configuration key
        /// </summary>
        /// <param name="confParams">An object of the type MemberConfigurationParameters containing the parameter config_key</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An object of the type MemberConfigurationResponse</returns>
        public MemberConfigurationResponse RemoveConfigurationKey(MemberConfigurationParameters confParams,
            out string errorString)
        {
            return GetJsonObjectFromAPI<MemberConfigurationResponse>(confParams,
                R4MEInfrastructureSettings.UserConfiguration, HttpMethodType.Delete, out errorString);
        }

        /// <summary>
        ///     The request parameters for the configuration data request process.
        /// </summary>
        [DataContract]
        private sealed class GetConfigurationDataRequest : GenericParameters
        {
            /// <value>A user's configuration key</value>
            [HttpQueryMemberAttribute(Name = "config_key", EmitDefaultValue = false)]
            public string ConfigKey { get; set; }
        }

        /// <summary>
        ///     Returns configuration data from a user's account.
        /// </summary>
        /// <param name="confParams">
        ///     An object of the type MemberConfigurationParameters (empty or containing the parameter
        ///     config_key)
        /// </param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An object of the type MemberConfigurationResponse</returns>
        public MemberConfigurationDataResponse GetConfigurationData(MemberConfigurationParameters confParams,
            out string errorString)
        {
            var mParams = new GetConfigurationDataRequest();

            if (confParams != null) mParams.ConfigKey = confParams.ConfigKey;

            return GetJsonObjectFromAPI<MemberConfigurationDataResponse>(mParams,
                R4MEInfrastructureSettings.UserConfiguration, HttpMethodType.Get, out errorString);
        }

        /// <summary>
        ///     Updates a configuration key.
        /// </summary>
        /// <param name="confParams">An object of the type MemberConfigurationParameters</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An object of the type MemberConfigurationResponse</returns>
        public MemberConfigurationResponse UpdateConfigurationKey(MemberConfigurationParameters confParams,
            out string errorString)
        {
            return GetJsonObjectFromAPI<MemberConfigurationResponse>(confParams,
                R4MEInfrastructureSettings.UserConfiguration, HttpMethodType.Put, out errorString);
        }

        public MemberCapabilities GetMemberCapabilities(string apiKey, out string errorString)
        {
            var parameters = new GenericParameters();

            parameters.ParametersCollection.Add("ApiKey", apiKey);

            var result = GetJsonObjectFromAPI<MemberCapabilities>(parameters,
                R4MEInfrastructureSettings.MemberCapabilities,
                HttpMethodType.Get,
                out errorString);

            return result;
        }

        /// <summary>
        ///     Check if the member with the actualApiKey has commercial member capability.
        /// </summary>
        /// <param name="actualApiKey">Actual API key</param>
        /// <param name="demoApiKey">Demo API key</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>True, if the member has commercial capability</returns>
        public bool MemberHasCommercialCapability(string actualApiKey, string demoApiKey, out string errorString)
        {
            try
            {
                var memberCapabilities = GetMemberCapabilities(actualApiKey, out errorString);

                if (actualApiKey == demoApiKey || memberCapabilities == null) return false;

                var commercialSubscription = memberCapabilities
                    .GetType()
                    .GetProperties()
                    .Where(x => x.Name == "Commercial")
                    .FirstOrDefault();

                if (commercialSubscription == null) return false;

                if (commercialSubscription.GetValue(memberCapabilities).GetType() != typeof(bool)) return false;

                var isCommercial = (bool) commercialSubscription.GetValue(memberCapabilities);

                if (!isCommercial) return false;

                return true;
            }
            catch (Exception ex)
            {
                errorString = ex.Message;
                return false;
            }
        }

        #endregion

        #region Address Notes

        /// <summary>
        ///     Returns an array of the address notes
        /// </summary>
        /// <param name="noteParameters">
        ///     An object of the type NoteParameters containing the parameters:
        ///     <para>RouteId: a route ID</para>
        ///     <para>AddressId: a route destination ID</para>
        /// </param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An array of the AddressNote type objects </returns>
        public AddressNote[] GetAddressNotes(NoteParameters noteParameters, out string errorString)
        {
            var addressParameters = new AddressParameters
            {
                RouteId = noteParameters.RouteId,
                RouteDestinationId = noteParameters.AddressId,
                Notes = true
            };

            var address = GetAddress(addressParameters, out errorString);

            return address?.Notes ?? null;
        }

        /// <summary>
        ///     The response from the address note adding process.
        /// </summary>
        [DataContract]
        private sealed class AddAddressNoteResponse
        {
            /// <value>If true an address note added successfuly</value>
            [System.Runtime.Serialization.DataMember(Name = "status")]
            public bool Status { get; set; }

            /// <value>The address note ID</value>
            [System.Runtime.Serialization.DataMember(Name = "note_id")]
            public string NoteID { get; set; }

            /// <value>The upload ID</value>
            [System.Runtime.Serialization.DataMember(Name = "upload_id")]
            public string UploadID { get; set; }

            /// <value>The AddressNote type object</value>
            [System.Runtime.Serialization.DataMember(Name = "note")]
            public AddressNote Note { get; set; }
        }

        /// <summary>
        ///     Adds a file as an address note to the route destination.
        /// </summary>
        /// <param name="noteParameters">The NoteParameters type object</param>
        /// <param name="noteContents">The note content text</param>
        /// <param name="attachmentFilePath">An attached file path</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An AddressNote type object</returns>
        public AddressNote AddAddressNote(NoteParameters noteParameters, string noteContents, string attachmentFilePath,
            out string errorString)
        {
            var strUpdateType = "unclassified";

            if (noteParameters.ActivityType != null && noteParameters.ActivityType.Length > 0)
                strUpdateType = noteParameters.ActivityType;

            using (var attachmentFileStream = attachmentFilePath == null ? null : File.OpenRead(attachmentFilePath))
            using (var attachmentStreamContent = attachmentFileStream == null ? null : new StreamContent(attachmentFileStream))
            using (HttpContent httpContent = attachmentFileStream == null
                ? new FormUrlEncodedContent(new List<KeyValuePair<string, string>>
                {
                    new KeyValuePair<string, string>("strUpdateType", strUpdateType),
                    new KeyValuePair<string, string>("strNoteContents", noteContents)
                })
                : (HttpContent)new MultipartFormDataContent())
            {
                if (httpContent is MultipartFormDataContent multipart)
                {
                    multipart.Add(attachmentStreamContent, "strFilename", Path.GetFileName(attachmentFilePath));
                    AddNoteFormField(multipart, "strUpdateType", strUpdateType);
                    AddNoteFormField(multipart, "strNoteContents", noteContents);
                }

                var response = GetJsonObjectFromAPI<AddAddressNoteResponse>(noteParameters,
                    R4MEInfrastructureSettings.AddRouteNotesHost,
                    HttpMethodType.Post,
                    httpContent,
                    out errorString);

                if (response != null && response.Note == null && response.Status == false)
                    errorString = "Note not added";

                return response?.Note ?? null;
            }
        }

        /// <summary>
        ///     The method offers ability to send a complex note at once,
        ///     with text content, uploading file, custom notes.
        /// </summary>
        /// <param name="noteParameters">
        ///     The note parameters of the type NoteParameters
        ///     Note: contains form data elemets too
        /// </param>
        /// <param name="errorString">Error string</param>
        /// <returns>Created address note</returns>
        public AddressNote AddAddressNote(NoteParameters noteParameters, out string errorString)
        {
            using (var attachmentFileStream = noteParameters.StrFileName == null ? null : File.OpenRead(noteParameters.StrFileName))
            using (var attachmentStreamContent = attachmentFileStream == null ? null : new StreamContent(attachmentFileStream))
            using (var multipartFormDataContent = new MultipartFormDataContent())
            {
                if (attachmentStreamContent != null)
                    multipartFormDataContent.Add(attachmentStreamContent, "strFilename",
                        Path.GetFileName(noteParameters.StrFileName));

                AddNoteFormField(multipartFormDataContent, "strUpdateType", noteParameters.ActivityType);
                AddNoteFormField(multipartFormDataContent, "strNoteContents", noteParameters.StrNoteContents);

                if (noteParameters.CustomNoteTypes != null && noteParameters.CustomNoteTypes.Count > 0)
                    foreach (var customNote in noteParameters.CustomNoteTypes)
                        AddNoteFormField(multipartFormDataContent, customNote.Key, customNote.Value);

                var response = GetJsonObjectFromAPI<AddAddressNoteResponse>(noteParameters,
                    R4MEInfrastructureSettings.AddRouteNotesHost,
                    HttpMethodType.Post,
                    multipartFormDataContent,
                    out errorString);

                if (response != null && response.Note == null && response.Status == false)
                    errorString = "Note not added";

                return response?.Note;
            }
        }

        private static void AddNoteFormField(MultipartFormDataContent multipart, string name, string value)
        {
            var content = new StringContent(value ?? string.Empty);
            try
            {
                multipart.Add(content, name);
            }
            catch
            {
                content.Dispose();
                throw;
            }
        }

        /// <summary>
        ///     Adds an address note to the route destination.
        /// </summary>
        /// <param name="noteParameters">The NoteParameters type object</param>
        /// <param name="noteContents">The note content text</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An AddressNote type object</returns>
        public AddressNote AddAddressNote(NoteParameters noteParameters, string noteContents, out string errorString)
        {
            return AddAddressNote(noteParameters, noteContents, null, out errorString);
        }

        /// <summary>
        ///     The request parameters for the custom note type adding process.
        /// </summary>
        [DataContract]
        private sealed class AddCustomNoteTypeRequest : GenericParameters
        {
            /// <value>The custom note type</value>
            [System.Runtime.Serialization.DataMember(Name = "type", EmitDefaultValue = false)]
            public string Type { get; set; }

            /// <value>An array of the custom note values</value>
            [System.Runtime.Serialization.DataMember(Name = "values", EmitDefaultValue = false)]
            public string[] Values { get; set; }
        }

        /// <summary>
        ///     The response from the custom note type adding process.
        /// </summary>
        [DataContract]
        private sealed class AddCustomNoteTypeResponse
        {
            /// <value>Added custom note</value>
            [System.Runtime.Serialization.DataMember(Name = "result")]
            public string Result { get; set; }

            /// <value>How many destination were affected by adding process</value>
            [System.Runtime.Serialization.DataMember(Name = "affected")]
            public int Affected { get; set; }
        }

        /// <summary>
        ///     Adds custom note type to a route destination.
        /// </summary>
        /// <param name="customType">A custom note type</param>
        /// <param name="values">Array of the string type notes</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>If succefful, returns non-negative affected number, otherwise: -1</returns>
        public object AddCustomNoteType(string customType, string[] values, out string errorString)
        {
            var request = new AddCustomNoteTypeRequest
            {
                Type = customType,
                Values = values
            };

            var response = GetJsonObjectFromAPI<AddCustomNoteTypeResponse>(request,
                R4MEInfrastructureSettings.CustomNoteType,
                HttpMethodType.Post,
                out errorString);

            return response != null ? response.Result == "OK" ? response.Affected : -1 : (object) errorString;
        }

        /// <summary>
        ///     The request parameter for the customer removing process.
        /// </summary>
        [DataContract]
        private sealed class RemoveCustomNoteTypeRequest : GenericParameters
        {
            /// <value>A custom note type ID></value>
            [System.Runtime.Serialization.DataMember(Name = "id", EmitDefaultValue = false)]
            public int Id { get; set; }
        }

        /// <summary>
        ///     Removes a custom note type from a user's account.
        /// </summary>
        /// <param name="customNoteId">The custom note type ID</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>if succefful, returns non-negative affected number, otherwise: -1</returns>
        public object RemoveCustomNoteType(int customNoteId, out string errorString)
        {
            var request = new RemoveCustomNoteTypeRequest {Id = customNoteId};

            var response = GetJsonObjectFromAPI<AddCustomNoteTypeResponse>(request,
                R4MEInfrastructureSettings.CustomNoteType,
                HttpMethodType.Delete,
                out errorString);

            return response != null ? response.Result == "OK" ? response.Affected : -1 : (object) errorString;
        }

        /// <summary>
        ///     Returns an array of the custom note types
        /// </summary>
        /// <param name="errorString">Error message text</param>
        /// <returns>An array of the custom note types</returns>
        public object GetAllCustomNoteTypes(out string errorString)
        {
            var request = new GenericParameters();

            var response = GetJsonObjectFromAPI<CustomNoteType[]>(request,
                R4MEInfrastructureSettings.CustomNoteType,
                HttpMethodType.Get,
                out errorString);
            return response ?? (object) errorString;
        }

        /// <summary>
        ///     Adds a custom note to aroute
        /// </summary>
        /// <param name="noteParameters">A NoteParameters type object</param>
        /// <param name="customNotes">The Dictionary<string, string> type object</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>The AddAddressNoteResponse type object</returns>
        public object AddCustomNoteToRoute(NoteParameters noteParameters, Dictionary<string, string> customNotes,
            out string errorString)
        {
            var keyValues = new List<KeyValuePair<string, string>>();

            customNotes.ForEach(kv1 => { keyValues.Add(new KeyValuePair<string, string>(kv1.Key, kv1.Value)); });

            using (HttpContent httpContent = new FormUrlEncodedContent(keyValues))
            {
                var response = GetJsonObjectFromAPI<AddAddressNoteResponse>(noteParameters,
                    R4MEInfrastructureSettings.AddRouteNotesHost,
                    HttpMethodType.Post,
                    httpContent,
                    out errorString);

                return response == null
                    ? errorString
                    : response.GetType() != typeof(AddAddressNoteResponse)
                        ? "Can not add custom note to the route"
                        : response.Status
                            ? (object) response.Note
                            : "Can not add custom note to the route";
            }

            ;
        }

        #endregion

        #region Activities

        /// <summary>
        ///     The response from the activities getting process.
        /// </summary>
        [DataContract]
        private sealed class GetActivitiesResponse
        {
            /// <value>An array of the Activity type objects</value>
            [System.Runtime.Serialization.DataMember(Name = "results")]
            public Activity[] Results { get; set; }

            /// <value>The number of the Activity type objects/value>
            [System.Runtime.Serialization.DataMember(Name = "total")]
            public uint Total { get; set; }
        }

        /// <summary>
        ///     Returns the activity feed
        /// </summary>
        /// <param name="activityParameters"> Input parameters </param>
        /// <param name="errorString">Error message text</param>
        /// <returns> List of the Activity type objects </returns>
        public Activity[] GetActivityFeed(ActivityParameters activityParameters, out string errorString)
        {
            var response = GetJsonObjectFromAPI<GetActivitiesResponse>(activityParameters,
                R4MEInfrastructureSettings.ActivityFeedHost,
                HttpMethodType.Get,
                out errorString);

            return response?.Results ?? null;
        }

        /// <summary>Gets an event from the Route4Me OA activity feed.</summary>
        /// <param name="eventId">The event ID, supplied without URL encoding.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete event response with data and metadata, or null on failure or an empty response.</returns>
        public JObject GetOaActivityFeedEvent(string eventId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(eventId) || eventId == "." || eventId == "..")
            {
                errorString = "An OA activity feed event ID other than a dot segment is required.";
                return null;
            }

            return ReadOaActivityFeed("/event/" + Uri.EscapeDataString(eventId),
                CreateOaActivityFeedRequest(), out errorString);
        }

        /// <summary>Requests that an OA activity feed event be hidden or shown.</summary>
        /// <param name="eventId">The event ID, supplied without URL encoding.</param>
        /// <param name="hidden">True to hide the event, or false to show it.</param>
        /// <param name="errorString">An empty string on HTTP success or a fixed error description.</param>
        /// <returns>The response text, including an empty response, or null on failure.</returns>
        /// <remarks>A successful response acknowledges the request. This method makes no follow-up read.</remarks>
        public string SetOaActivityFeedEventHidden(string eventId, bool hidden, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(eventId) || eventId == "." || eventId == "..")
            {
                errorString = "An OA activity feed event ID other than a dot segment is required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var request = CreateOaActivityFeedRequest();
            request.ParametersCollection.Add("hide", hidden ? "true" : "false");
            return CompleteAsyncRequest(() => SendOaActivityVisibilityRequestAsync(eventId, request), out errorString);
        }

        private async Task<Tuple<string, string>> SendOaActivityVisibilityRequestAsync(string eventId,
            LegacyEncodedQueryParameters request)
        {
            try
            {
                var endpoint = OaHost + OaActivityFeedPath + "/event/" + Uri.EscapeDataString(eventId) +
                    request.Serialize();
                var client = _oaClientOverride ?? OaActivityVisibilityClient.Value;

                // OA applies the visibility change on GET. Use a client with redirects disabled.
                using (var response = await client.GetAsync(endpoint).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create<string, string>(null, "OA activity visibility request failed (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                    var body = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return Tuple.Create(body, string.Empty);
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<string, string>(null, "OA activity visibility request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<string, string>(null, "OA activity visibility request failed.");
            }
        }

        /// <summary>Gets the Route4Me OA activity feed with optional filters and pagination.</summary>
        /// <param name="parameters">The filters to send, or null to use the API defaults.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete feed response with data and metadata, or null on failure or an empty response.</returns>
        public JObject GetOaActivityFeed(OaActivityFeedParameters parameters, out string errorString)
        {
            var request = CreateOaActivityFeedRequest();
            if (parameters?.FromTimestamp != null)
                request.ParametersCollection.Add("from_ts", parameters.FromTimestamp.Value.ToString(CultureInfo.InvariantCulture));
            if (parameters?.TrimTimestamp != null)
                request.ParametersCollection.Add("trim_ts", parameters.TrimTimestamp.Value.ToString(CultureInfo.InvariantCulture));
            if (parameters?.Offset != null)
                request.ParametersCollection.Add("offset", parameters.Offset.Value.ToString(CultureInfo.InvariantCulture));
            if (parameters?.Limit != null)
                request.ParametersCollection.Add("limit", parameters.Limit.Value.ToString(CultureInfo.InvariantCulture));
            if (parameters?.ActivityType != null)
                request.ParametersCollection.Add("type", parameters.ActivityType);
            if (parameters?.Hidden != null)
                request.ParametersCollection.Add("hidden", parameters.Hidden.Value ? "true" : "false");

            return ReadOaActivityFeed("/all", request, out errorString);
        }

        private LegacyEncodedQueryParameters CreateOaActivityFeedRequest()
        {
            return new LegacyEncodedQueryParameters { ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey };
        }

        private JObject ReadOaActivityFeed(string path, LegacyEncodedQueryParameters request, out string errorString)
        {
            var endpoint = OaHost + OaActivityFeedPath + path;
            var json = GetStringResponseFromAPI(request, endpoint, HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "OA activity feed request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "OA activity feed response was not a JSON object.";
                return null;
            }
        }

        /// <summary>
        ///     Get all the activities limited by query parameters.
        /// </summary>
        /// <param name="activityParameters">Query parameters</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An array of the activities.</returns>
        public Activity[] GetActivities(ActivityParameters activityParameters, out string errorString)
        {
            var response = GetJsonObjectFromAPI<GetActivitiesResponse>(activityParameters,
                R4MEInfrastructureSettings.GetActivitiesHost,
                HttpMethodType.Get,
                out errorString);

            return response?.Results;
        }

        /// <summary>
        ///     Creates a user's activity by sending a custom message to the activity stream.
        /// </summary>
        /// <param name="activity"> The Activity type object to add </param>
        /// <param name="errorString"> Error message text </param>
        /// <returns> True if a custom message logged successfuly </returns>
        public bool LogCustomActivity(Activity activity, out string errorString)
        {
            activity.PrepareForSerialization();

            var response = GetJsonObjectFromAPI<StatusResponse>(activity,
                R4MEInfrastructureSettings.ActivityFeedHost,
                HttpMethodType.Post,
                out errorString);

            return response != null && response.Status ? true : false;
        }

        /// <summary>
        ///     Returns the array of the Activity type objects as a response.
        /// </summary>
        /// <param name="activityParameters">The ActivityParameters type objects as an input parameters</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>An array of the Activity type objects</returns>
        public Activity[] GetAnalytics(ActivityParameters activityParameters, out string errorString)
        {
            var response = GetJsonObjectFromAPI<GetActivitiesResponse>(activityParameters,
                R4MEInfrastructureSettings.ActivityFeedHost,
                HttpMethodType.Get,
                out errorString);

            return response?.Results ?? null;
        }

        #endregion

        #region Destinations

        /// <summary>
        ///     Returns an Address type object as the response
        /// </summary>
        /// <param name="addressParameters">An AddressParameters type object containing the route ID as the input parameter.</param>
        /// <param name="errorString">Error message text</param>
        /// <returns>The Address type object</returns>
        public Address GetAddress(AddressParameters addressParameters, out string errorString)
        {
            return GetJsonObjectFromAPI<Address>(addressParameters,
                R4MEInfrastructureSettings.GetAddress,
                HttpMethodType.Get,
                out errorString);
        }

        /// <summary>
        ///     The request parameters for the route destination adding process.
        /// </summary>
        [DataContract]
        private sealed class AddRouteDestinationRequest : GenericParameters
        {
            /// <value>The route ID</value>
            [HttpQueryMemberAttribute(Name = "route_id", EmitDefaultValue = false)]
            public string RouteId { get; set; }

            /// <value>The optimization ID</value>
            [HttpQueryMemberAttribute(Name = "optimization_problem_id", EmitDefaultValue = false)]
            public string OptimizationProblemId { get; set; }

            /// <value>The array of the Address type objects</value>
            [System.Runtime.Serialization.DataMember(Name = "addresses", EmitDefaultValue = false)]
            public Address[] Addresses { get; set; }

            /// <value>If true, an address will be inserted at optimal position of a route</value>
            [System.Runtime.Serialization.DataMember(Name = "optimal_position", EmitDefaultValue = true)]
            public bool OptimalPosition { get; set; }
        }

        /// <summary>
        ///     Adds address(es) into a route.
        /// </summary>
        /// <param name="routeId"> The route ID </param>
        /// <param name="addresses"> Valid array of the Address type objects. </param>
        /// <param name="optimalPosition"> If true, an address will be inserted at optimal position of a route </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> An array of the IDs of added addresses </returns>
        public int[] AddRouteDestinations(string routeId, Address[] addresses, bool optimalPosition,
            out string errorString)
        {
            var request = new AddRouteDestinationRequest
            {
                RouteId = routeId,
                Addresses = addresses,
                OptimalPosition = optimalPosition
            };

            var response = GetJsonObjectFromAPI<DataObject>(request,
                R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Put,
                out errorString);

            var arrDestinationIds = new List<int>();

            if (response != null && response.Addresses != null)
                addresses.ForEach(addressNew =>
                {
                    response.Addresses.Where(addressResp => addressResp.AddressString == addressNew.AddressString &&
                                                            Math.Abs(addressResp.Latitude - addressNew.Latitude) <
                                                            0.0001 &&
                                                            Math.Abs(addressResp.Longitude - addressNew.Longitude) <
                                                            0.0001 &&
                                                            addressResp.RouteDestinationId != null).ForEach(addrResp =>
                    {
                        arrDestinationIds.Add((int) addrResp.RouteDestinationId);
                    });
                });

            return arrDestinationIds.ToArray();
        }

        /// <summary>
        ///     Adds the address(es) into a route.
        /// </summary>
        /// <param name="routeId"> The route ID </param>
        /// <param name="addresses"> Valid array of the Address type objects. </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns>An array of the IDs of added addresses </returns>
        public int[] AddRouteDestinations(string routeId, Address[] addresses, out string errorString)
        {
            return AddRouteDestinations(routeId, addresses, true, out errorString);
        }

        /// <summary>
        ///     Add specified destinations to an optimization
        /// </summary>
        /// <param name="optimizationId">Optimization ID</param>
        /// <param name="addresses">An array of the addresses</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An array of the added address IDs</returns>
        public int?[] AddOptimizationDestinations(string optimizationId, Address[] addresses, out string errorString)
        {
            var request = new AddRouteDestinationRequest
            {
                OptimizationProblemId = optimizationId,
                Addresses = addresses
            };

            var addressesList = addresses.Select(x => x.AddressString).ToList();

            var dataObject = GetJsonObjectFromAPI<DataObject>(request, R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Put, out errorString);

            return dataObject?.Addresses?.Where(x => addressesList.Contains(x.AddressString))
                ?.Select(y => y.RouteDestinationId).ToArray() ?? null;
        }

        /// <summary>
        ///     The request parameters for a route destination removing process.
        /// </summary>
        [DataContract]
        private sealed class RemoveRouteDestinationRequest : GenericParameters
        {
            /// <value>The route ID</value>
            [HttpQueryMemberAttribute(Name = "route_id", EmitDefaultValue = false)]
            public string RouteId { get; set; }

            /// <value>The route destination ID</value>
            [HttpQueryMemberAttribute(Name = "route_destination_id", EmitDefaultValue = false)]
            public int RouteDestinationId { get; set; }
        }

        /// <summary>
        ///     The response object from a route destination removing process.
        /// </summary>
        [DataContract]
        private sealed class RemoveRouteDestinationResponse
        {
            /// <value>If true the destination was removed successfully</value>
            [System.Runtime.Serialization.DataMember(Name = "deleted")]
            public bool Deleted { get; set; }

            /// <value>Removed route destination ID</value>
            [System.Runtime.Serialization.DataMember(Name = "route_destination_id")]
            public int RouteDestinationId { get; set; }
        }

        /// <summary>
        ///     Removes a route dstination from a route
        /// </summary>
        /// <param name="routeId">The route ID</param>
        /// <param name="destinationId">The route destination ID</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>True if a destination removing finished successfully</returns>
        public bool RemoveRouteDestination(string routeId, int destinationId, out string errorString)
        {
            var request = new RemoveRouteDestinationRequest
            {
                RouteId = routeId,
                RouteDestinationId = destinationId
            };

            var response = GetJsonObjectFromAPI<RemoveRouteDestinationResponse>(request,
                R4MEInfrastructureSettings.GetAddress,
                HttpMethodType.Delete,
                out errorString);

            return response != null && response.Deleted ? true : false;
        }

        /// <summary>Deletes route destinations using the legacy bulk action.</summary>
        /// <param name="routeDestinationIds">A nonempty array of numeric IDs. Order and duplicates are preserved.</param>
        /// <param name="errorString">An empty string when no input, request or parsing error occurred.</param>
        /// <returns>The complete JSON response without interpreting its fields. Empty responses return null.</returns>
        public JToken DeleteRouteDestinations(long[] routeDestinationIds, out string errorString)
        {
            if (routeDestinationIds == null || routeDestinationIds.Length == 0)
            {
                errorString = "At least one route destination ID is required.";
                return null;
            }

            var ids = string.Join(",", routeDestinationIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
            var response = Task.Run(() => DeleteRouteDestinationsCore(ids)).GetAwaiter().GetResult();
            errorString = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<JToken, string>> DeleteRouteDestinationsCore(string ids)
        {
            try
            {
                var parameters = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey))
                    parameters.ParametersCollection.Add("api_key", _mApiKey);
                parameters.ParametersCollection.Add("format", "json");
                var uri = new Uri(R4MEInfrastructureSettings.DeleteRouteDestinations + parameters.Serialize());
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var body = new MultipartFormDataContent())
                using (var field = new StringContent(ids, Encoding.UTF8))
                {
                    body.Add(field, "route_destination_ids");
                    using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, body)
                        .ConfigureAwait(false))
                    using (response.RequestMessage)
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<JToken, string>(null, "Route destination deletion request failed.");

                        var json = response.Content == null ? null :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (string.IsNullOrWhiteSpace(json))
                            return Tuple.Create<JToken, string>(null, string.Empty);

                        var result = JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(result, string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JToken, string>(null, "Route destination deletion response was not valid JSON.");
            }
            catch (Exception)
            {
                return Tuple.Create<JToken, string>(null, "Route destination deletion request failed.");
            }
        }

        /// <summary>
        ///     The response object from a route destination moving process.
        /// </summary>
        [DataContract]
        private sealed class MoveDestinationToRouteResponse
        {
            /// <value>If true the destination was removed successfully</value>
            [System.Runtime.Serialization.DataMember(Name = "success")]
            public bool Success { get; set; }

            /// <value>The error string</value>
            [System.Runtime.Serialization.DataMember(Name = "error")]
            public string Error { get; set; }
        }

        /// <summary>
        ///     Moves a route destination to other route.
        /// </summary>
        /// <param name="toRouteId">The destination route id</param>
        /// <param name="routeDestinationId">The route destiantion ID to be moved</param>
        /// <param name="afterDestinationId">The route destination ID after which will be inserted the moved destination </param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>Ture if a destination was moved uccessfully</returns>
        public bool MoveDestinationToRoute(string toRouteId, int routeDestinationId, int afterDestinationId,
            out string errorString)
        {
            var keyValues = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("to_route_id", toRouteId),
                new KeyValuePair<string, string>("route_destination_id", Convert.ToString(routeDestinationId)),
                new KeyValuePair<string, string>("after_destination_id", Convert.ToString(afterDestinationId))
            };

            using (HttpContent httpContent = new FormUrlEncodedContent(keyValues))
            {
                var response = GetJsonObjectFromAPI<MoveDestinationToRouteResponse>(new GenericParameters(),
                    R4MEInfrastructureSettings.MoveRouteDestination,
                    HttpMethodType.Post,
                    httpContent,
                    out errorString);

                if (response?.Error != null) errorString = response.Error;

                return response != null ? response.Success : false;
            }

            ;
        }

        /// <summary>
        ///     The request parameters for a address marking as the departed process.
        /// </summary>
        [DataContract]
        private sealed class MarkAddressDepartedRequest : GenericParameters
        {
            /// <value>The route ID</value>
            [HttpQueryMemberAttribute(Name = "route_id", EmitDefaultValue = false)]
            public string RouteId { get; set; }

            /// <value>The route destination ID</value>
            [HttpQueryMemberAttribute(Name = "address_id", EmitDefaultValue = false)]
            public int? AddressId { get; set; }

            /// <value>If true an addres will be marked as departed</value>
            [IgnoreDataMember]
            [HttpQueryMemberAttribute(Name = "is_departed", EmitDefaultValue = false)]
            public bool IsDeparted { get; set; }

            /// <value>If true an addres will be marked as visited</value>
            [IgnoreDataMember]
            [HttpQueryMemberAttribute(Name = "is_visited", EmitDefaultValue = false)]
            public bool IsVisited { get; set; }

            /// <value>The member ID</value>
            [HttpQueryMemberAttribute(Name = "member_id", EmitDefaultValue = false)]
            public int? MemberId { get; set; }
        }

        /// <summary>
        ///     Marks an address as visited
        /// </summary>
        /// <param name="aParams">
        ///     An AddressParameters type object containing the route ID and route_destination_id as the input
        ///     parameters
        /// </param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>Number of the marked addresses</returns>
        public int MarkAddressVisited(AddressParameters aParams, out string errorString)
        {
            var request = new MarkAddressDepartedRequest
            {
                RouteId = aParams.RouteId,
                AddressId = aParams.AddressId,
                IsVisited = aParams.IsVisited,
                MemberId = 1
            };

            var response = GetJsonObjectFromAPI<string>(request, R4MEInfrastructureSettings.MarkAddressVisited,
                HttpMethodType.Get, out errorString);

            return int.TryParse(response, out var _) ? Convert.ToInt32(response) : 0;
        }

        /// <summary>
        ///     The response from an address marking process as departed.
        /// </summary>
        [DataContract]
        private sealed class MarkAddressDepartedResponse
        {
            /// <value>If true marking process finished successfully</value>
            [System.Runtime.Serialization.DataMember(Name = "status")]
            public bool Status { get; set; }

            /// <value>The error string</value>
            [System.Runtime.Serialization.DataMember(Name = "error")]
            public string Error { get; set; }
        }

        /// <summary>
        ///     Marks an address as departed.
        /// </summary>
        /// <param name="aParams">An AddressParameters type object as the input parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>Number of the marked addresses</returns>
        public int MarkAddressDeparted(AddressParameters aParams, out string errorString)
        {
            var request = new MarkAddressDepartedRequest
            {
                RouteId = aParams.RouteId,
                AddressId = aParams.AddressId,
                IsDeparted = aParams.IsDeparted
            };

            var response = GetJsonObjectFromAPI<MarkAddressDepartedResponse>(
                request,
                R4MEInfrastructureSettings.MarkAddressDeparted,
                HttpMethodType.Get, out errorString);

            return response != null ? response.Status ? 1 : 0 : 0;
        }

        /// <summary>Marks or clears a route address as departed using the legacy PUT operation.</summary>
        /// <param name="routeId">The ID of the route that contains the address.</param>
        /// <param name="addressId">The route destination's address ID.</param>
        /// <param name="memberId">The ID of the member whose departure is being recorded.</param>
        /// <param name="isDeparted">True to mark the address as departed or false to clear the mark.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <returns>The complete JSON response, including status, or null when unavailable.</returns>
        public JObject MarkAddressDepartedViaPut(string routeId, long addressId, long memberId, bool isDeparted,
            out string errorString)
        {
            return MarkAddressViaPut(routeId, addressId, memberId, isDeparted, R4MEInfrastructureSettings.MarkAddressDeparted,
                "is_departed", "departure", out errorString);
        }

        /// <summary>Marks or clears a route address as visited using the legacy PUT operation.</summary>
        /// <param name="routeId">The ID of the route that contains the address.</param>
        /// <param name="addressId">The route destination's address ID.</param>
        /// <param name="memberId">The ID of the member whose visit is being recorded.</param>
        /// <param name="isVisited">True to mark the address as visited or false to clear the mark.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <returns>The complete JSON response, including status, or null when unavailable.</returns>
        public JObject MarkAddressVisitedViaPut(string routeId, long addressId, long memberId, bool isVisited,
            out string errorString)
        {
            return MarkAddressViaPut(routeId, addressId, memberId, isVisited, R4MEInfrastructureSettings.MarkAddressVisited,
                "is_visited", "visit", out errorString);
        }

        private JObject MarkAddressViaPut(string routeId, long addressId, long memberId, bool isMarked, string endpoint,
            string flag, string operation, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(routeId) || addressId <= 0 || memberId <= 0)
            {
                errorString = "A route ID and positive address and member IDs are required.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return CompleteAsyncRequest(() => MarkAddressViaPutAsync(routeId, addressId, memberId, isMarked, endpoint,
                flag, operation), out errorString);
        }

        private async Task<Tuple<JObject, string>> MarkAddressViaPutAsync(string routeId, long addressId, long memberId,
            bool isMarked, string endpoint, string flag, string operation)
        {
            try
            {
                var query = new GenericParameters();
                query.ParametersCollection.Add("api_key", _mApiKey);
                query.ParametersCollection.Add("route_id", routeId);
                query.ParametersCollection.Add("address_id", addressId.ToString(CultureInfo.InvariantCulture));
                query.ParametersCollection.Add("member_id", memberId.ToString(CultureInfo.InvariantCulture));
                query.ParametersCollection.Add(flag, isMarked ? "1" : "0");
                var uri = new Uri(endpoint + query.Serialize());

                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var request = new HttpRequestMessage(HttpMethod.Put, uri.PathAndQuery))
                using (var response = await holder.HttpClient.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create((JObject)null, "Address " + operation + " request failed (HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                    var json = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var result = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                    return Tuple.Create(result, string.Empty);
                }
            }
            catch (JsonException)
            {
                return Tuple.Create((JObject)null, "Address " + operation + " response was not a JSON object.");
            }
            catch (Exception)
            {
                return Tuple.Create((JObject)null, "Address " + operation + " request failed.");
            }
        }

        /// <summary>
        ///     The request parameters for an adress marking process as marked as departed.
        /// </summary>
        [DataContract]
        private sealed class MarkAddressAsMarkedAsDepartedRequest : GenericParameters
        {
            /// <value>The route ID</value>
            [HttpQueryMemberAttribute(Name = "route_id", EmitDefaultValue = false)]
            public string RouteId { get; set; }

            /// <value>The route destination ID</value>
            [HttpQueryMemberAttribute(Name = "route_destination_id", EmitDefaultValue = false)]
            public int? RouteDestinationId { get; set; }

            /// <value>If true an address will be marked as marked as departed</value>
            [IgnoreDataMember]
            [System.Runtime.Serialization.DataMember(Name = "is_departed")]
            public bool IsDeparted { get; set; }

            /// <value>If true an address will be marked as marked as visited</value>
            [IgnoreDataMember]
            [System.Runtime.Serialization.DataMember(Name = "is_visited")]
            public bool IsVisited { get; set; }
        }

        /// <summary>
        ///     Marks an address as marked as visited.
        /// </summary>
        /// <param name="aParams">An AddressParameters type object as the input parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>An Address type object</returns>
        public Address MarkAddressAsMarkedAsVisited(AddressParameters aParams, out string errorString)
        {
            var request = new MarkAddressAsMarkedAsDepartedRequest
            {
                RouteId = aParams.RouteId,
                RouteDestinationId = aParams.RouteDestinationId,
                IsVisited = aParams.IsVisited
            };

            return GetJsonObjectFromAPI<Address>(
                request,
                R4MEInfrastructureSettings.GetAddress,
                HttpMethodType.Put,
                out errorString);
        }

        /// <summary>
        ///     Marks an address as marked as departed.
        /// </summary>
        /// <param name="aParams">An AddressParameters type object as the input parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>An Address type object</returns>
        public Address MarkAddressAsMarkedAsDeparted(AddressParameters aParams, out string errorString)
        {
            var request = new MarkAddressAsMarkedAsDepartedRequest
            {
                RouteId = aParams.RouteId,
                RouteDestinationId = aParams.RouteDestinationId,
                IsDeparted = aParams.IsDeparted
            };

            return GetJsonObjectFromAPI<Address>(
                request,
                R4MEInfrastructureSettings.GetAddress,
                HttpMethodType.Put,
                out errorString);
        }

        #endregion

        #region Address Book

        /// <summary>
        ///     The response from the getting process of the address book contacts
        /// </summary>
        [DataContract]
        public sealed class GetAddressBookContactsResponse : GenericParameters
        {
            /// <value>Array of the AddressBookContact type objects</value>
            [System.Runtime.Serialization.DataMember(Name = "results", IsRequired = false)]
            public AddressBookContact[] Results { get; set; }

            /// <value>Number of the returned address book contacts</value>
            [System.Runtime.Serialization.DataMember(Name = "total", IsRequired = false)]
            public uint Total { get; set; }
        }

        /// <summary>
        ///     Returns address book contacts
        /// </summary>
        /// <param name="addressBookParameters">
        ///     >An AddressParameters type object as the input parameters containg the parameters:
        ///     Offset, Limit
        /// </param>
        /// <param name="total">out: Number of the returned contacts</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>The array of the address book contacts</returns>
        public AddressBookContact[] GetAddressBookContacts(AddressBookParameters addressBookParameters, out uint total,
            out string errorString)
        {
            var response = GetJsonObjectFromAPI<GetAddressBookContactsResponse>(addressBookParameters,
                R4MEInfrastructureSettings.AddressBook,
                HttpMethodType.Get,
                out errorString);

            total = response?.Total ?? 0;

            return response?.Results ?? null;
        }

        /// <summary>
        ///     Returns an address book contact
        /// </summary>
        /// <param name="addressBookParameters">
        ///     An AddressParameters type object as the input parameter
        ///     containing the parameter AddressId (comma-delimited list of the address IDs)
        /// </param>
        /// <param name="total">out: Number of the returned contacts</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>The array of the address book contacts</returns>
        public AddressBookContact[] GetAddressBookLocation(AddressBookParameters addressBookParameters, out uint total,
            out string errorString)
        {
            _parseWithNewtonJson = true;

            if (addressBookParameters.AddressId != null && !addressBookParameters.AddressId.Contains(","))
                addressBookParameters.AddressId += "," + addressBookParameters.AddressId;

            var response = GetJsonObjectFromAPI<GetAddressBookContactsResponse>(addressBookParameters,
                R4MEInfrastructureSettings.AddressBook,
                HttpMethodType.Get,
                out errorString);

            total = response?.Total ?? 0;

            return response?.Results ?? null;
        }

        /// <summary>
        ///     The request parameters for the address book locations searching process.
        /// </summary>
        [DataContract]
        private sealed class SearchAddressBookLocationRequest : GenericParameters
        {
            /// <value>Comma-delimited list of the contact IDs</value>
            [HttpQueryMemberAttribute(Name = "address_id", EmitDefaultValue = false)]
            public string AddressId { get; set; }

            /// <value>The query text</value>
            [HttpQueryMemberAttribute(Name = "query", EmitDefaultValue = false)]
            public string Query { get; set; }

            /// <value>The comma-delimited list of the fields</value>
            [HttpQueryMemberAttribute(Name = "fields", EmitDefaultValue = false)]
            public string Fields { get; set; }

            /// <value>Search starting position</value>
            [HttpQueryMemberAttribute(Name = "offset", EmitDefaultValue = false)]
            public int? Offset { get; set; }

            /// <value>The number of records to return</value>
            [HttpQueryMemberAttribute(Name = "limit", EmitDefaultValue = false)]
            public int? Limit { get; set; }
        }

        /// <summary>
        ///     The response from the address book locations searching process.
        /// </summary>
        [DataContract]
        public sealed class SearchAddressBookLocationResponse
        {
            /// <value>The list of the selected fields values</value>
            [System.Runtime.Serialization.DataMember(Name = "results")]
            public List<object[]> Results { get; set; }

            /// <value>Number of the returned address book contacts</value>
            [System.Runtime.Serialization.DataMember(Name = "total")]
            public uint Total { get; set; }

            /// <value>Array of the selected fields</value>
            [System.Runtime.Serialization.DataMember(Name = "fields")]
            public string[] Fields { get; set; }
        }

        /// <summary>
        ///     Searches for the address book locations
        /// </summary>
        /// <param name="addressBookParameters">An AddressParameters type object as the input parameter</param>
        /// <param name="total">out: Number of the returned contacts</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>List of the selected fields values</returns>
        public SearchAddressBookLocationResponse SearchAddressBookLocation(AddressBookParameters addressBookParameters,
            out List<AddressBookContact> contactsFromObjects, out string errorString)
        {
            if (addressBookParameters.Fields == null)
            {
                errorString = "Fields property should be specified.";
                contactsFromObjects = null;
                return null;
            }

            var request = new SearchAddressBookLocationRequest();

            if (addressBookParameters.AddressId != null) request.AddressId = addressBookParameters.AddressId;
            if (addressBookParameters.Query != null) request.Query = addressBookParameters.Query;
            request.Fields = addressBookParameters.Fields;
            if (addressBookParameters.Offset != null)
                request.Offset = addressBookParameters.Offset >= 0 ? (int) addressBookParameters.Offset : 0;
            if (addressBookParameters.Limit != null)
                request.Limit = addressBookParameters.Limit >= 0 ? (int) addressBookParameters.Limit : 0;

            _parseWithNewtonJson = true;
            var response = GetJsonObjectFromAPI<SearchAddressBookLocationResponse>(request,
                R4MEInfrastructureSettings.AddressBook, HttpMethodType.Get, out var errorString0);

            if (response != null && response.Total > 0)
                contactsFromObjects = MapAddressBookSearchContacts(response, out errorString);
            else
            {
                contactsFromObjects = new List<AddressBookContact>();
                errorString = errorString0;
            }

            return response;
        }

        private sealed class LegacyEncodedQueryParameters : GenericParameters
        {
            [HttpQueryMemberAttribute(Name = "api_key", EmitDefaultValue = false)]
            public string ApiKey { get; set; }
        }

        /// <summary>Searches selected legacy address-book fields with an explicit routing display filter.</summary>
        /// <param name="parameters">The fields and display filter, with optional search text, offset and limit.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description on failure.</param>
        /// <returns>The complete response object, or null on failure or an empty or JSON-null response.</returns>
        public JObject SearchAddressBookLocationsByDisplay(AddressBookParameters parameters, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(parameters?.Fields))
            {
                errorString = "Address book search fields are required.";
                return null;
            }

            var display = parameters.Display;
            if (display != "all" && display != "routed" && display != "unrouted")
            {
                errorString = "Address book display must be all, routed or unrouted.";
                return null;
            }

            var request = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            request.ParametersCollection.Add("fields", parameters.Fields);
            request.ParametersCollection.Add("display", display);
            if (parameters.Query != null)
                request.ParametersCollection.Add("query", parameters.Query);
            if (parameters.Offset.HasValue)
                request.ParametersCollection.Add("offset", parameters.Offset.Value.ToString(CultureInfo.InvariantCulture));
            if (parameters.Limit.HasValue)
                request.ParametersCollection.Add("limit", parameters.Limit.Value.ToString(CultureInfo.InvariantCulture));

            var json = GetStringResponseFromAPI(request, R4MEInfrastructureSettings.AddressBook,
                HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Address book search request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Address book search response was not a JSON object.";
                return null;
            }
        }

        /// <summary>Searches legacy address book groups using the supplied JSON filters and fields.</summary>
        /// <param name="options">The query body. The service validates the individual fields.</param>
        /// <param name="errorString">An empty string on success or a fixed error description on failure.</param>
        /// <param name="appVersion">The optional app_version query value. Null omits it.</param>
        /// <returns>The complete result object, or null for a failure or empty or JSON-null response.</returns>
        public JObject SearchAddressBookGroups(JObject options, out string errorString, string appVersion = null)
        {
            if (options == null)
            {
                errorString = "Address book group search options are required.";
                return null;
            }

            var request = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            if (appVersion != null)
                request.ParametersCollection.Add("app_version", appVersion);

            string json;
            string transportError;
            using (var content = new StringContent(options.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(request, R4MEInfrastructureSettings.AddressBook,
                    HttpMethodType.Post, content, true, out transportError);
            }

            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Address book group search request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Address book group search response was not a JSON object.";
                return null;
            }
        }

        internal static List<AddressBookContact> MapAddressBookSearchContacts(
            SearchAddressBookLocationResponse response, out string errorString)
        {
            var columns = new Dictionary<PropertyInfo, int>();
            foreach (var property in typeof(AddressBookContact).GetProperties())
            {
                var wireName = property.GetCustomAttribute<System.Runtime.Serialization.DataMemberAttribute>()?.Name;
                var index = Array.FindIndex(response.Fields,
                    field => field != null && (field == wireName || field == property.Name));
                if (index >= 0) columns.Add(property, index);
            }

            errorString = columns.Count == response.Fields.Length ? "" : "Some of the properties have the wrong name";
            var contacts = new List<AddressBookContact>();
            foreach (var contactObjects in response.Results)
            {
                var contactFromObject = new AddressBookContact();
                foreach (var column in columns)
                {
                    if (column.Value >= contactObjects.Length)
                    {
                        if (errorString.Length == 0) errorString = "Address book search row has fewer values than fields";
                        continue;
                    }

                    var propInfo = column.Key;
                    var value = contactObjects[column.Value];

                    switch (propInfo.Name)
                    {
                        case nameof(AddressBookContact.AddressCustomData):
                            var customData =
                                R4MeUtils.ToObject<Dictionary<string, string>>(value, out var errorString1);
                            if (errorString1 == "")
                                propInfo.SetValue(contactFromObject, customData);
                            else
                                propInfo.SetValue(contactFromObject,
                                    new Dictionary<string, string> {{"<WRONG DATA>", "<WRONG DATA>"}});
                            break;
                        case nameof(AddressBookContact.Schedule):
                            var schedules = R4MeUtils.ToObject<Schedule[]>(value, out var errorString2);
                            if (errorString2 == "")
                                propInfo.SetValue(contactFromObject, schedules);
                            else
                                propInfo.SetValue(contactFromObject, null);
                            break;
                        case nameof(AddressBookContact.ScheduleBlacklist):
                            var scheduleBlackList = R4MeUtils.ToObject<string[]>(value, out var errorString3);
                            if (errorString3 == "")
                                propInfo.SetValue(contactFromObject, scheduleBlackList);
                            else
                                propInfo.SetValue(contactFromObject, new[] {"<WRONG DATA>"});
                            break;
                        default:
                            var convertedValue = value != null
                                ? R4MeUtils.ConvertObjectToPropertyType(value, propInfo)
                                : value;
                            propInfo.SetValue(contactFromObject, convertedValue);
                            break;
                    }
                }

                contacts.Add(contactFromObject);
            }

            return contacts;
        }

        /// <summary>
        ///     Adds an address book contact to a user's account.
        /// </summary>
        /// <param name="contact">The AddressBookContact type object as input parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>The AddressBookContact type object</returns>
        public AddressBookContact AddAddressBookContact(AddressBookContact contact, out string errorString)
        {
            _parseWithNewtonJson = true;

            contact.PrepareForSerialization();
            return GetJsonObjectFromAPI<AddressBookContact>(contact,
                R4MEInfrastructureSettings.AddressBook,
                HttpMethodType.Post,
                out errorString);
        }

        /// <summary>
        ///     Updates an address book contact.
        /// </summary>
        /// <param name="contact">The AddressBookContact type object as input parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>The AddressBookContact type object</returns>
        public AddressBookContact UpdateAddressBookContact(AddressBookContact contact, out string errorString)
        {
            contact.PrepareForSerialization();
            return GetJsonObjectFromAPI<AddressBookContact>(contact,
                R4MEInfrastructureSettings.AddressBook,
                HttpMethodType.Put,
                out errorString);
        }

        /// <summary>
        ///     Updates an address book contact.
        ///     Used in case fo sending specified, limited number of the Contact parameters.
        /// </summary>
        /// <param name="contact">Address Book Contact</param>
        /// <param name="updatableProperties">
        ///     List of the properties which should be updated -
        ///     despite are they null or not
        /// </param>
        /// <param name="errorString">Error strings</param>
        /// <returns>Address book contact</returns>
        public AddressBookContact UpdateAddressBookContact(AddressBookContact contact, List<string> updatableProperties,
            out string errorString)
        {
            if (contact == null)
            {
                errorString = "The contact should not be null";
                return null;
            }

            _parseWithNewtonJson = true;

            var myDynamicClass = new Route4MeDynamicClass();
            myDynamicClass.CopyPropertiesFromClass(contact, updatableProperties, out var errorString0);
            myDynamicClass.DynamicProperties["address_id"] = contact.AddressId;

            var jsonString = JSON.ToJSON(myDynamicClass.DynamicProperties);

            var genParams = new GenericParameters();

            var content = new StringContent(jsonString, Encoding.UTF8, "application/json");

            var response = GetJsonObjectFromAPI<AddressBookContact>
            (genParams, R4MEInfrastructureSettings.AddressBook,
                HttpMethodType.Put, content, out errorString);

            return response;
        }

        /// <summary>
        ///     Updates a contact by comparing initial and modified contact objects and
        ///     by updating only modified proeprties of a contact.
        /// </summary>
        /// <param name="contact">A address book contact object as input (modified or created virtual contact)</param>
        /// <param name="initialContact">An initial address book contact</param>
        /// <param name="errorString">Error string</param>
        /// <returns>Updated address book contact</returns>
        public AddressBookContact UpdateAddressBookContact(AddressBookContact contact,
            AddressBookContact initialContact, out string errorString)
        {
            errorString = "";

            if (initialContact == null || contact == null)
            {
                errorString = "The initial and modified contacts should not be null";
                return null;
            }

            _parseWithNewtonJson = true;
            var updatableContactProperties = R4MeUtils
                .GetPropertiesWithDifferentValues(contact, initialContact, out errorString);

            updatableContactProperties.Add("AddressId");

            if (updatableContactProperties != null && updatableContactProperties.Count > 0)
            {
                var dynamicContactProperties = new Route4MeDynamicClass();

                dynamicContactProperties.CopyPropertiesFromClass(contact, updatableContactProperties,
                    out var errorString0);

                var contactParamsJsonString =
                    R4MeUtils.SerializeObjectToJson(dynamicContactProperties.DynamicProperties, true);

                var genParams = new GenericParameters();

                var content = new StringContent(contactParamsJsonString, Encoding.UTF8, "application/json");

                var response = GetJsonObjectFromAPI<AddressBookContact>
                (genParams, R4MEInfrastructureSettings.AddressBook,
                    HttpMethodType.Put, content, out errorString);

                return response;
            }

            return null;
        }

        /// <summary>
        ///     The request parameter for the address book contacts removing process.
        /// </summary>
        [DataContract]
        private sealed class RemoveAddressBookContactsRequest : GenericParameters
        {
            /// <value>The array of the address IDs</value>
            [System.Runtime.Serialization.DataMember(Name = "address_ids", EmitDefaultValue = false)]
            public string[] AddressIds { get; set; }
        }

        /// <summary>
        ///     Remove the address book contacts.
        /// </summary>
        /// <param name="addressIds">The array of the address IDs</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>If true the contacts were removed successfully</returns>
        public bool RemoveAddressBookContacts(string[] addressIds, out string errorString)
        {
            var request = new RemoveAddressBookContactsRequest
            {
                AddressIds = addressIds
            };

            var response = GetJsonObjectFromAPI<StatusResponse>(request,
                R4MEInfrastructureSettings.AddressBook,
                HttpMethodType.Delete,
                out errorString);

            return response != null && response.Status ? true : false;
        }

        #endregion

        #region Address Book Group

        /// <summary>
        ///     Get the address book groups
        /// </summary>
        /// <param name="addressBookGroupParameters">Query parameters</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An array of the address book contacts</returns>
        public AddressBookGroup[] GetAddressBookGroups(AddressBookGroupParameters addressBookGroupParameters,
            out string errorString)
        {
            var response = GetJsonObjectFromAPI<AddressBookGroup[]>(addressBookGroupParameters,
                R4MEInfrastructureSettings.AddressBookGroup,
                HttpMethodType.Get,
                out errorString);

            return response;
        }

        /// <summary>
        ///     Get a specified address book group
        /// </summary>
        /// <param name="addressBookGroupParameters">Query parameters</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An address book group</returns>
        public AddressBookGroup GetAddressBookGroup(AddressBookGroupParameters addressBookGroupParameters,
            out string errorString)
        {
            addressBookGroupParameters.PrepareForSerialization();
            var response = GetJsonObjectFromAPI<AddressBookGroup>(addressBookGroupParameters,
                R4MEInfrastructureSettings.AddressBookGroup,
                HttpMethodType.Get,
                out errorString);

            return response;
        }

        /// <summary>
        ///     Get address book contacts by specified group
        /// </summary>
        /// <param name="addressBookGroupParameters">Query parameters</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An address book group</returns>
        public AddressBookSearchResponse GetAddressBookContactsByGroup(
            AddressBookGroupParameters addressBookGroupParameters, out string errorString)
        {
            addressBookGroupParameters.PrepareForSerialization();
            var response = GetJsonObjectFromAPI<AddressBookSearchResponse>(addressBookGroupParameters,
                R4MEInfrastructureSettings.AddressBookGroupSearch,
                HttpMethodType.Post,
                out errorString);

            return response;
        }

        /// <summary>
        ///     Get response containing contact IDs by sending custom field and its value array.
        /// </summary>
        /// <param name="customField">Custom field name</param>
        /// <param name="customFieldValues">An array of the custom field values</param>
        /// <param name="errorString">Error string</param>
        /// <returns>Response containing an array of the Contact IDs</returns>
        public long[] GetAddressBookContactsByCustomField(string customField, string[] customFieldValues,
            out string errorString)
        {
            var addressBookGroupRules = new List<AddressBookGroupRule>();

            if ((customField?.Length ?? 0) < 1 || (customFieldValues?.Length ?? 0) < 1)
            {
                errorString = "Empty custom field value(s)";
                return null;
            }

            foreach (var customFieldValue in customFieldValues)
            {
                var addressBookGroupRule = new AddressBookGroupRule
                {
                    ID = "custom_data." + customField,
                    Field = "custom_data." + customField,
                    Operator = "contains",
                    Value = customFieldValue
                };

                addressBookGroupRules.Add(addressBookGroupRule);
            }

            var addressBookGroupFilter = new AddressBookGroupFilter
            {
                Condition = "OR",
                Rules = addressBookGroupRules.ToArray()
            };

            var addressBookGroupParameters = new AddressBookGroup
            {
                GroupName = "Custom Fied Contains",
                GroupColor = "92e1c0",
                Filter = addressBookGroupFilter
            };

            var addressBookGroup = AddAddressBookGroup(addressBookGroupParameters,
                out errorString);

            if (addressBookGroup == null || addressBookGroup.GetType() != typeof(AddressBookGroup)) return null;

            var temporaryGroupId = addressBookGroup.GroupId;
            if (string.IsNullOrWhiteSpace(temporaryGroupId))
            {
                if (string.IsNullOrEmpty(errorString))
                    errorString = "The created address book group did not include an ID.";
                return null;
            }

            try
            {
                var addressBookGroupParams = new AddressBookGroupParameters
                {
                    groupID = temporaryGroupId,
                    Fields = new[] {"address_id"}
                };

                var response = GetAddressBookContactsByGroup(
                    addressBookGroupParams,
                    out errorString);

                if ((response?.Results?.Length ?? 0) < 1) return null;

                var contactIDs = new List<long>();

                foreach (object[] oContId in response.Results)
                    if (long.TryParse(oContId[0].ToString(), out var __))
                        contactIDs.Add(Convert.ToInt64(oContId[0]));

                return contactIDs.Count > 0 ? contactIDs.ToArray() : null;
            }
            finally
            {
                // Only remove the group created by this invocation. Preserve a
                // search error instead of overwriting it with cleanup's result.
                var removeGroupParams = new AddressBookGroupParameters {groupID = temporaryGroupId};
                RemoveAddressBookGroup(removeGroupParams, out var cleanupError);
                if (string.IsNullOrEmpty(errorString)) errorString = cleanupError;
            }
        }

        /// <summary>
        ///     Search the address book groups by specified filter.
        /// </summary>
        /// <param name="addressBookGroupParameters">Query parameters</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An AddressBookContactsResponse type object</returns>
        public AddressBookContactsResponse SearchAddressBookContactsByFilter(
            AddressBookGroupParameters addressBookGroupParameters, out string errorString)
        {
            addressBookGroupParameters.PrepareForSerialization();
            var response = GetJsonObjectFromAPI<AddressBookContactsResponse>(addressBookGroupParameters,
                R4MEInfrastructureSettings.AddressBook,
                HttpMethodType.Post,
                out errorString);

            return response;
        }

        /// <summary>
        ///     Create an address book group
        /// </summary>
        /// <param name="group">An address book group</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An address book group</returns>
        public AddressBookGroup AddAddressBookGroup(AddressBookGroup group, out string errorString)
        {
            group.PrepareForSerialization();
            var result = GetJsonObjectFromAPI<AddressBookGroup>(group,
                R4MEInfrastructureSettings.AddressBookGroup,
                HttpMethodType.Post,
                out errorString);

            return result;
        }

        /// <summary>
        ///     Update an address book group
        /// </summary>
        /// <param name="group">An address book group</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An address book group</returns>
        public AddressBookGroup UpdateAddressBookGroup(AddressBookGroup group, out string errorString)
        {
            group.PrepareForSerialization();

            var result = GetJsonObjectFromAPI<AddressBookGroup>(
                group,
                R4MEInfrastructureSettings.AddressBookGroup,
                HttpMethodType.Put,
                out errorString);

            return result;
        }

        /// <summary>
        ///     Remove an address book group
        /// </summary>
        /// <param name="groupID">A group ID</param>
        /// <param name="errorString">Error string</param>
        /// <returns>Group creating status</returns>
        public StatusResponse RemoveAddressBookGroup(AddressBookGroupParameters groupID, out string errorString)
        {
            groupID.PrepareForSerialization();
            var result = GetJsonObjectFromAPI<StatusResponse>(groupID,
                R4MEInfrastructureSettings.AddressBookGroup,
                HttpMethodType.Delete,
                out errorString);

            return result;
        }

        #endregion

        #region Avoidance Zones

        /// <summary>
        ///     Create avoidance zone
        /// </summary>
        /// <param name="avoidanceZoneParameters"> Parameters for request </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> Avoidance zone Object </returns>
        public AvoidanceZone AddAvoidanceZone(AvoidanceZoneParameters avoidanceZoneParameters, out string errorString)
        {
            var avoidanceZone = GetJsonObjectFromAPI<AvoidanceZone>(avoidanceZoneParameters,
                R4MEInfrastructureSettings.Avoidance,
                HttpMethodType.Post,
                out errorString);
            return avoidanceZone;
        }

        /// <summary>
        ///     Get avoidance zones
        /// </summary>
        /// <param name="avoidanceZoneQuery"> Parameters for request </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> Avoidance zone Object list </returns>
        public AvoidanceZone[] GetAvoidanceZones(AvoidanceZoneQuery avoidanceZoneQuery, out string errorString)
        {
            var avoidanceZones = GetJsonObjectFromAPI<AvoidanceZone[]>(avoidanceZoneQuery,
                R4MEInfrastructureSettings.Avoidance,
                HttpMethodType.Get,
                out errorString);
            return avoidanceZones;
        }

        /// <summary>
        ///     Get avoidance zone by parameters (territory id, device id)
        /// </summary>
        /// <param name="avoidanceZoneQuery"> Parameters for request </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> Avoidance zone Object </returns>
        public AvoidanceZone GetAvoidanceZone(AvoidanceZoneQuery avoidanceZoneQuery, out string errorString)
        {
            var avoidanceZone = GetJsonObjectFromAPI<AvoidanceZone>(avoidanceZoneQuery,
                R4MEInfrastructureSettings.Avoidance,
                HttpMethodType.Get,
                out errorString);
            return avoidanceZone;
        }

        /// <summary>
        ///     Update avoidance zone (by territory id, device id)
        /// </summary>
        /// <param name="avoidanceZoneParameters"> Parameters for request </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> Avoidance zone Object </returns>
        public AvoidanceZone UpdateAvoidanceZone(AvoidanceZoneParameters avoidanceZoneParameters,
            out string errorString)
        {
            var avoidanceZone = GetJsonObjectFromAPI<AvoidanceZone>(avoidanceZoneParameters,
                R4MEInfrastructureSettings.Avoidance,
                HttpMethodType.Put,
                out errorString);
            return avoidanceZone;
        }

        /// <summary>
        ///     Delete avoidance zone (by territory id, device id)
        /// </summary>
        /// <param name="avoidanceZoneQuery"> Parameters for request </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> Result status true/false </returns>
        public bool DeleteAvoidanceZone(AvoidanceZoneQuery avoidanceZoneQuery, out string errorString)
        {
            var result = GetJsonObjectFromAPI<StatusResponse>(avoidanceZoneQuery,
                R4MEInfrastructureSettings.Avoidance,
                HttpMethodType.Delete,
                out errorString);

            return result?.Status ?? false;
        }

        #endregion

        #region Orders

        /// <summary>Gets order updates after the supplied last-known Unix timestamp.</summary>
        /// <param name="lastKnownTimestamp">The last known timestamp in seconds, sent unchanged for API validation.</param>
        /// <param name="errorString">The error message, or an empty string on success.</param>
        /// <returns>The complete updates JSON object, or null on failure, JSON null or an empty response.</returns>
        public JObject GetOrdersUpdates(long lastKnownTimestamp, out string errorString)
        {
            var parameters = new GenericParameters();
            parameters.ParametersCollection.Add("last_known_ts", lastKnownTimestamp.ToString(CultureInfo.InvariantCulture));
            var json = GetStringResponseFromAPI(parameters, R4MEInfrastructureSettings.OrdersUpdates,
                HttpMethodType.Get, out errorString);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                errorString = exception.Message;
                return null;
            }
        }

        /// <summary>
        ///     The response for the orders getting process.
        /// </summary>
        [DataContract]
        public sealed class GetOrdersResponse
        {
            /// <value>
            ///     An arrary of the objects
            ///     Available types of the array item: Order (default),
            ///     object[] (search by fields)
            /// </value>
            [System.Runtime.Serialization.DataMember(Name = "results")]
            public Order[] Results { get; set; }

            /// <value>Number of the returned orders</value>
            [System.Runtime.Serialization.DataMember(Name = "total")]
            public uint Total { get; set; }

            [System.Runtime.Serialization.DataMember(Name = "fields", EmitDefaultValue = false)]
            public string[] Fields { get; set; }
        }

        /// <summary>
        ///     The response from the orders searching process (contains specified fields).
        /// </summary>
        [DataContract]
        public sealed class SearchOrdersResponse
        {
            /// <value>
            ///     An arrary of the objects
            ///     Available types of the array item: Order (default),
            ///     object[] (search by fields)
            /// </value>
            [System.Runtime.Serialization.DataMember(Name = "results")]
            public IList<object[]> Results { get; set; }

            /// <value>Number of the returned orders</value>
            [System.Runtime.Serialization.DataMember(Name = "total")]
            public uint Total { get; set; }

            [System.Runtime.Serialization.DataMember(Name = "fields", EmitDefaultValue = false)]
            public string[] Fields { get; set; }
        }

        /// <summary>
        ///     Gets the Orders
        /// </summary>
        /// <param name="ordersQuery"> The query parameters for the orders request process </param>
        /// <param name="total"> out: Total number of the orders </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> List of the Order type objects </returns>
        public Order[] GetOrders(OrderParameters ordersQuery, out uint total, out string errorString)
        {
            var response = GetJsonObjectFromAPI<GetOrdersResponse>(ordersQuery,
                R4MEInfrastructureSettings.Order,
                HttpMethodType.Get,
                out errorString);

            total = response?.Total ?? 0;

            return response?.Results ?? null;
        }

        /// <summary>
        ///     Gets an array of the Order type objects by list of the order IDs.
        /// </summary>
        /// <param name="orderQuery">
        ///     The OrderParameters type object as the input parameters containing coma-delimited list of the
        ///     order IDs.
        /// </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns>List of the Order type objects</returns>
        public Order GetOrderByID(OrderParameters orderQuery, out string errorString)
        {
            //string[] ids = orderQuery.order_id.Split(',');
            //if (ids.Length == 1) orderQuery.order_id = orderQuery.order_id + "," + orderQuery.order_id;

            var response = GetJsonObjectFromAPI<Order>(orderQuery,
                R4MEInfrastructureSettings.Order, HttpMethodType.Get, out errorString);

            return response;
        }

        /// <summary>
        ///     Searches for the orders.
        /// </summary>
        /// <param name="orderQuery">The OrderParameters type object as the query parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>List of the Order type objects</returns>
        public object SearchOrders(OrderParameters orderQuery, out string errorString)
        {
            var showFields = (orderQuery?.Fields?.Length ?? 0) < 1
                ? false
                : true;

            if (showFields)
                return GetJsonObjectFromAPI<SearchOrdersResponse>(orderQuery,
                    R4MEInfrastructureSettings.Order, HttpMethodType.Get, out errorString);
            return GetJsonObjectFromAPI<GetOrdersResponse>(orderQuery,
                R4MEInfrastructureSettings.Order, HttpMethodType.Get, out errorString);
        }

        /// <summary>
        ///     Filter for the orders filtering
        /// </summary>
        /// <param name="orderFilter">The OrderFilterParameters object as a HTTP request payload</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>Array of the Order type objects</returns>
        public Order[] FilterOrders(OrderFilterParameters orderFilter, out string errorString)
        {
            var response = GetJsonObjectFromAPI<GetOrdersResponse>(orderFilter,
                R4MEInfrastructureSettings.Order, HttpMethodType.Post, out errorString);

            return response?.Results;
        }

        /// <summary>
        ///     Creates an order
        /// </summary>
        /// <param name="order"> The Order type object as the request payload </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> Order object </returns>
        public Order AddOrder(Order order, out string errorString)
        {
            order.PrepareForSerialization();

            return GetJsonObjectFromAPI<Order>(order, R4MEInfrastructureSettings.Order,
                HttpMethodType.Post,
                out errorString);
        }

        /// <summary>
        ///     Updates an order
        /// </summary>
        /// <param name="order"> The Order type object as the request payload </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> An Order type object </returns>
        public Order UpdateOrder(Order order, out string errorString)
        {
            order.PrepareForSerialization();

            return GetJsonObjectFromAPI<Order>(order, R4MEInfrastructureSettings.Order,
                HttpMethodType.Put,
                out errorString);
        }

        /// <summary>
        ///     The request parameter containing the array of the order IDs.
        /// </summary>
        [DataContract]
        private sealed class RemoveOrdersRequest : GenericParameters
        {
            /// <value>The array of the order IDs</value>
            [System.Runtime.Serialization.DataMember(Name = "order_ids", EmitDefaultValue = false)]
            public string[] OrderIds { get; set; }
        }

        /// <summary>
        ///     Removes the orders
        /// </summary>
        /// <param name="orderIds"> The array of the order IDs </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> Result status: true/false </returns>
        public bool RemoveOrders(string[] orderIds, out string errorString)
        {
            var request = new RemoveOrdersRequest
            {
                OrderIds = orderIds
            };

            var response = GetJsonObjectFromAPI<StatusResponse>(request,
                R4MEInfrastructureSettings.Order,
                HttpMethodType.Delete,
                out errorString);

            return response != null && response.Status ? true : false;
        }

        /// <summary>
        ///     The request parameters for the process of adding the orders to a route.
        /// </summary>
        [DataContract]
        private sealed class AddOrdersToRouteRequest : GenericParameters
        {
            /// <value>The route ID</value>
            [HttpQueryMemberAttribute(Name = "route_id", EmitDefaultValue = false)]
            public string RouteId { get; set; }

            /// <value>If equal to 1, it will be redirected</value>
            [HttpQueryMemberAttribute(Name = "redirect", EmitDefaultValue = false)]
            public int? Redirect { get; set; }

            /// <value>The array of the addresses</value>
            [System.Runtime.Serialization.DataMember(Name = "addresses", EmitDefaultValue = false)]
            public Address[] Addresses { get; set; }

            /// <value>The route parameters</value>
            [System.Runtime.Serialization.DataMember(Name = "parameters", EmitDefaultValue = false)]
            public RouteParameters Parameters { get; set; }
        }

        /// <summary>
        ///     Adds the orders to a route.
        /// </summary>
        /// <param name="rQueryParams">The RouteParametersQuery type objects as the query parameters</param>
        /// <param name="addresses">An array of the addresses</param>
        /// <param name="rParams">The route parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>The RouteResponse type object</returns>
        public RouteResponse AddOrdersToRoute(RouteParametersQuery rQueryParams, Address[] addresses,
            RouteParameters rParams, out string errorString)
        {
            var request = new AddOrdersToRouteRequest
            {
                RouteId = rQueryParams.RouteId,
                Redirect = rQueryParams.Redirect == true ? 1 : 0,
                Addresses = addresses,
                Parameters = rParams
            };

            return GetJsonObjectFromAPI<RouteResponse>(request, R4MEInfrastructureSettings.RouteHost,
                HttpMethodType.Put, false, out errorString);
        }

        /// <summary>
        ///     The request parameters for the orders adding process to an optimization.
        /// </summary>
        [DataContract]
        private sealed class AddOrdersToOptimizationRequest : GenericParameters
        {
            /// <value>The optimization problem ID</value>
            [HttpQueryMemberAttribute(Name = "optimization_problem_id", EmitDefaultValue = false)]
            public string OptimizationProblemId { get; set; }

            /// <value>If equal to 1, it will be redirected</value>
            [HttpQueryMemberAttribute(Name = "redirect", EmitDefaultValue = false)]
            public int? Redirect { get; set; }

            /// <value>The array of the addresses</value>
            [System.Runtime.Serialization.DataMember(Name = "addresses", EmitDefaultValue = false)]
            public Address[] Addresses { get; set; }

            /// <value>The route parameters</value>
            [System.Runtime.Serialization.DataMember(Name = "parameters", EmitDefaultValue = false)]
            public RouteParameters Parameters { get; set; }
        }

        /// <summary>
        ///     Adds the orders to an optimization.
        /// </summary>
        /// <param name="rQueryParams"> The RouteParametersQuery type objects as the query parameters </param>
        /// <param name="addresses">An array of the addresses</param>
        /// <param name="rParams">The route parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>An optimization problem object</returns>
        public DataObject AddOrdersToOptimization(OptimizationParameters rQueryParams, Address[] addresses,
            RouteParameters rParams, out string errorString)
        {
            var request = new AddOrdersToOptimizationRequest
            {
                OptimizationProblemId = rQueryParams.OptimizationProblemID,
                Redirect = rQueryParams.Redirect == true ? 1 : 0,
                Addresses = addresses,
                Parameters = rParams
            };

            return GetJsonObjectFromAPI<DataObject>(request, R4MEInfrastructureSettings.ApiHost, HttpMethodType.Put,
                false, out errorString);
        }

        #endregion

        #region Order Custom User Field

        /// <summary>
        ///     Get the order's custom user fields.
        /// </summary>
        /// <param name="errorString">Error string</param>
        /// <returns>An array of the order's custom user fieds</returns>
        public OrderCustomField[] GetOrderCustomUserFields(out string errorString)
        {
            var genParams = new GenericParameters();

            var response = GetJsonObjectFromAPI<OrderCustomField[]>(genParams,
                R4MEInfrastructureSettings.OrderCustomField,
                HttpMethodType.Get,
                out errorString);

            return response;
        }

        /// <summary>
        ///     Create an order's custom user field.
        /// </summary>
        /// <param name="orderCustomUserField">An order's custom user field</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An OrderCustomFieldCreateResponse type object</returns>
        public OrderCustomFieldCreateResponse CreateOrderCustomUserField(
            OrderCustomFieldParameters orderCustomUserField, out string errorString)
        {
            return GetJsonObjectFromAPI<OrderCustomFieldCreateResponse>
            (orderCustomUserField, R4MEInfrastructureSettings.OrderCustomField,
                HttpMethodType.Post, false, out errorString);
        }

        /// <summary>
        ///     Remove an order's custom user field.
        /// </summary>
        /// <param name="orderCustomUserField">An order's custom user field.</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An OrderCustomFieldCreateResponse type object</returns>
        public OrderCustomFieldCreateResponse RemoveOrderCustomUserField(
            OrderCustomFieldParameters orderCustomUserField, out string errorString)
        {
            return GetJsonObjectFromAPI<OrderCustomFieldCreateResponse>
            (orderCustomUserField, R4MEInfrastructureSettings.OrderCustomField,
                HttpMethodType.Delete, false, out errorString);
        }

        /// <summary>
        ///     Update the order's custom user fields.
        /// </summary>
        /// <param name="orderCustomUserFieldParams">The order's custom user fields</param>
        /// <param name="errorString">Error string</param>
        /// <returns>An OrderCustomFieldCreateResponse type object</returns>
        public OrderCustomFieldCreateResponse UpdateOrderCustomUserField(
            OrderCustomFieldParameters orderCustomUserFieldParams, out string errorString)
        {
            orderCustomUserFieldParams.PrepareForSerialization();

            var orderCustomField = GetJsonObjectFromAPI<OrderCustomFieldCreateResponse>
            (orderCustomUserFieldParams, R4MEInfrastructureSettings.OrderCustomField,
                HttpMethodType.Put, false, out errorString);

            return orderCustomField;
        }

        #endregion

        #region File Upload

        /// <summary>Uploads file bytes through the legacy upload endpoint without reading a local file.</summary>
        /// <param name="contents">The file bytes. The array is not copied or modified; keep it unchanged until this call returns.</param>
        /// <param name="fileName">The file name without a directory path, quotes or line breaks.</param>
        /// <param name="errorString">An empty string on success, otherwise a fixed description of the failure.</param>
        /// <returns>The complete upload response object, or null on failure, JSON null or an empty response.</returns>
        public JObject UploadFile(byte[] contents, string fileName, out string errorString)
        {
            if (contents == null || contents.Length == 0)
            {
                errorString = "File contents are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(fileName) || fileName == "." || fileName == ".." ||
                fileName.IndexOf('/') >= 0 || fileName.IndexOf('\\') >= 0 ||
                fileName.IndexOf('"') >= 0 || fileName.IndexOf('\r') >= 0 || fileName.IndexOf('\n') >= 0)
            {
                errorString = "A file name without a path, quotes or line breaks is required.";
                return null;
            }

            var response = Task.Run(() => UploadFileCore(contents, fileName)).GetAwaiter().GetResult();
            errorString = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<JObject, string>> UploadFileCore(byte[] contents, string fileName)
        {
            try
            {
                var parameters = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey))
                    parameters.ParametersCollection.Add("api_key", _mApiKey);
                parameters.ParametersCollection.Add("format", "json");
                var uri = new Uri(R4MEInfrastructureSettings.FileUpload + parameters.Serialize());
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var body = new MultipartFormDataContent())
                using (var file = new ByteArrayContent(contents))
                {
                    file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    body.Add(file, "strFilename", fileName);
                    using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, body)
                        .ConfigureAwait(false))
                    using (response.RequestMessage)
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<JObject, string>(null, "File upload request failed.");

                        var json = response.Content == null ? null :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (string.IsNullOrWhiteSpace(json))
                            return Tuple.Create<JObject, string>(null, string.Empty);

                        var upload = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(upload, string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, string>(null, "File upload response was not a JSON object.");
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, string>(null, "File upload request failed.");
            }
        }

        #endregion

        #region Uploaded File Preview

        /// <summary>Gets the JSON preview of an already uploaded CSV or XLS file.</summary>
        /// <param name="uploadId">The upload ID returned by the legacy file upload endpoint.</param>
        /// <param name="errorString">An empty string on success, otherwise a fixed description of the failure.</param>
        /// <returns>The complete preview object, or null on failure, JSON null or an empty response.</returns>
        public JObject GetFilePreview(string uploadId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(uploadId))
            {
                errorString = "An upload ID is required.";
                return null;
            }

            var parameters = new GenericParameters();
            parameters.ParametersCollection.Add("strUploadID", uploadId);
            parameters.ParametersCollection.Add("format", "json");
            var json = GetStringResponseFromAPI(parameters, R4MEInfrastructureSettings.FilePreview,
                HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Uploaded file preview request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Uploaded file preview response was not a JSON object.";
                return null;
            }
        }

        #endregion

        #region Uploaded File Geocoding

        /// <summary>Submits an already uploaded CSV or XLS file for geocoding using its upload ID.</summary>
        /// <param name="uploadId">The ID returned by the legacy file upload endpoint.</param>
        /// <param name="errorString">An empty string on success, otherwise a fixed description of the failure.</param>
        /// <returns>The complete JSON object, or null on failure, JSON null or an empty response.</returns>
        public JObject GeocodeUploadedFile(string uploadId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(uploadId))
            {
                errorString = "An upload ID is required.";
                return null;
            }

            var response = Task.Run(() => GeocodeUploadedFileCoreAsync(uploadId)).GetAwaiter().GetResult();
            errorString = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<JObject, string>> GeocodeUploadedFileCoreAsync(string uploadId)
        {
            try
            {
                var parameters = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey))
                    parameters.ParametersCollection.Add("api_key", _mApiKey);
                parameters.ParametersCollection.Add("strUploadID", uploadId);
                var uri = new Uri(R4MEInfrastructureSettings.UploadedFileGeocoding + parameters.Serialize());
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var empty = new ByteArrayContent(Array.Empty<byte>()))
                using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, empty)
                    .ConfigureAwait(false))
                {
                    if (response.StatusCode != HttpStatusCode.OK || response.Content == null)
                        return Tuple.Create<JObject, string>(null, "Uploaded file geocoding request failed.");

                    string json;
                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        json = stream.ReadString();
                    try
                    {
                        var result = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(result, string.Empty);
                    }
                    catch (JsonException)
                    {
                        return Tuple.Create<JObject, string>(null,
                            "Uploaded file geocoding response was not a JSON object.");
                    }
                }
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, string>(null, "Uploaded file geocoding request failed.");
            }
        }

        #endregion

        #region Geocoding

        /// <summary>Geocodes one address using the detailed JSON lookup.</summary>
        /// <param name="address">The address text, sent as one encoded query value.</param>
        /// <param name="errorString">An empty string on success or a fixed error description on failure.</param>
        /// <returns>The complete result array, or null for a failure or empty or JSON-null response.</returns>
        public JArray GeocodeAddressDetailed(string address, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                errorString = "An address is required.";
                return null;
            }
            var request = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            request.ParametersCollection.Add("address", address);
            request.ParametersCollection.Add("format", "json");
            request.ParametersCollection.Add("detailed", "true");
            var json = GetStringResponseFromAPI(request, R4MEInfrastructureSettings.SingleAddressGeocoder,
                HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Single-address geocoding request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JArray>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Single-address geocoding response was not a JSON array.";
                return null;
            }
        }

        /// <summary>
        ///     Retrieves autocomplete suggestions for the supplied address text.
        /// </summary>
        /// <param name="address">The address text to complete.</param>
        /// <param name="errorString">Error message text, or an empty string on success.</param>
        /// <param name="includeAddressBook">Whether to include address book matches; null leaves the API default.</param>
        /// <param name="includeOrders">Whether to include order matches; null leaves the API default.</param>
        /// <returns>The suggestion JSON objects, preserving all returned fields, or null on failure.</returns>
        public JObject[] AutocompleteAddress(string address, out string errorString,
            bool? includeAddressBook = null, bool? includeOrders = null)
        {
            var request = new GenericParameters();
            request.ParametersCollection.Add("address", address);
            if (includeAddressBook.HasValue)
                request.ParametersCollection.Add("include_ab", includeAddressBook.Value ? "true" : "false");
            if (includeOrders.HasValue)
                request.ParametersCollection.Add("include_orders", includeOrders.Value ? "true" : "false");

            var json = GetStringResponseFromAPI(request, R4MEInfrastructureSettings.AddressAutocomplete,
                HttpMethodType.Get, out errorString);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject[]>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None
                });
            }
            catch (JsonException exception)
            {
                errorString = exception.Message;
                return null;
            }
        }

        /// <summary>
        ///     The request parameters for the geocoding process.
        /// </summary>
        [DataContract]
        private sealed class GeocodingRequest : GenericParameters
        {
            /// <value>The list of the addresses delimited by the symbol '|'</value>
            [HttpQueryMemberAttribute(Name = "addresses", EmitDefaultValue = false)]
            public string Addresses { get; set; }

            /// <value>The response format (son, xml)</value>
            [HttpQueryMemberAttribute(Name = "format", EmitDefaultValue = false)]
            public string Format { get; set; }
        }

        /// <summary>
        ///     The response for the rapid street data request
        /// </summary>
        [DataContract]
        private sealed class RapidStreetResponse
        {
            /// <value>The zip code</value>
            [System.Runtime.Serialization.DataMember(Name = "zipcode")]
            public string Zipcode { get; set; }

            /// <value>The street name</value>
            [System.Runtime.Serialization.DataMember(Name = "street_name")]
            public string StreetName { get; set; }
        }

        /// <summary>
        ///     Geocoding of the addresses
        /// </summary>
        /// <param name="geoParams">The GeocodingParameters type object as the request parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>The geocoded addresses</returns>
        public string Geocoding(GeocodingParameters geoParams, out string errorString)
        {
            return Geocoding(geoParams, _acquireHttpClientHolder, out errorString);
        }

        internal string Geocoding(GeocodingParameters geoParams, Func<string, HttpClientHolder> acquireClient,
            out string errorString)
        {
            var request = new GeocodingRequest
            {
                Addresses = geoParams.Addresses,
                Format = geoParams.ExportFormat
            };

            var uri = new Uri(R4MEInfrastructureSettings.Geocoder + request.Serialize(_mApiKey));
            errorString = string.Empty;
            try
            {
                using (var holder = acquireClient(uri.GetLeftPart(UriPartial.Authority)))
                {
                    using (var response = Task.Run(() => holder.HttpClient.GetStreamAsync(uri.PathAndQuery))
                        .GetAwaiter().GetResult())
                    {
                        return response.ReadString();
                    }
                }
            }
            catch (HttpListenerException e)
            {
                errorString = e.Message + " --- ";
            }
            catch (Exception e)
            {
                errorString = e is AggregateException ? e.InnerException.Message : e.Message;
            }

            return errorString;
        }

        /// <summary>
        ///     Batch geocoding of the addresses
        /// </summary>
        /// <param name="geoParams">The GeocodingParameters type object as the request parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>The geocoded addresses</returns>
        public string BatchGeocoding(GeocodingParameters geoParams, out string errorString)
        {
            var request = new GeocodingRequest();

            var keyValues = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("strExportFormat", geoParams.ExportFormat),
                new KeyValuePair<string, string>("addresses", geoParams.Addresses)
            };

            using (HttpContent httpContent = new FormUrlEncodedContent(keyValues))
            {
                return GetJsonObjectFromAPI<string>(request, R4MEInfrastructureSettings.Geocoder, HttpMethodType.Post,
                    httpContent, true, out errorString);
            }

            ;
        }

        /// <summary>
        ///     The response from the addresses uploading process to temporary storage.
        /// </summary>
        [DataContract]
        public sealed class UploadAddressesToTemporaryStorageResponse : GenericParameters
        {
            /// <value>The optimization problem ID</value>
            [System.Runtime.Serialization.DataMember(Name = "optimization_problem_id", IsRequired = false)]
            public string OptimizationProblemId { get; set; }

            /// <value>The temporary addresses storage ID</value>
            [System.Runtime.Serialization.DataMember(Name = "temporary_addresses_storage_id", IsRequired = false)]
            public string TemporaryAddressesStorageId { get; set; }

            /// <value>Number of the uploaded addresses</value>
            [System.Runtime.Serialization.DataMember(Name = "address_count", IsRequired = false)]
            public uint AddressCount { get; set; }

            /// <value>Status of the process: true, false</value>
            [System.Runtime.Serialization.DataMember(Name = "status", IsRequired = false)]
            public bool Status { get; set; }
        }

        /// <summary>
        ///     Uploads the addresses to temporary storage.
        /// </summary>
        /// <param name="jsonAddresses">The addresses, JSON formatted</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>The uploadAddressesToTemporaryStorageResponse type object</returns>
        public UploadAddressesToTemporaryStorageResponse UploadAddressesToTemporaryStorage(string jsonAddresses,
            out string errorString)
        {
            var request = new GeocodingRequest();

            using (HttpContent content = new StringContent(jsonAddresses))
            {
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

                return CompleteAsyncRequest(() => GetJsonObjectFromAPIAsync<UploadAddressesToTemporaryStorageResponse>(request,
                    R4MEInfrastructureSettings.FastGeocoder,
                    HttpMethodType.Post,
                    content, false), out errorString);
            }

            ;
        }

        /// <summary>
        ///     Asynchronous bath geocoding of the addresses.
        /// </summary>
        /// <param name="geoParams">The GeocodingParameters type object as the request parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>The geocoded addresses</returns>
        public string BatchGeocodingAsync(GeocodingParameters geoParams, out string errorString)
        {
            var request = new GeocodingRequest();

            var keyValues = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("strExportFormat", geoParams.ExportFormat),
                new KeyValuePair<string, string>("addresses", geoParams.Addresses)
            };

            using (HttpContent httpContent = new FormUrlEncodedContent(keyValues))
            {
                return CompleteAsyncRequest(() => GetJsonObjectFromAPIAsync<string>(request,
                    R4MEInfrastructureSettings.Geocoder,
                    HttpMethodType.Post,
                    httpContent, true), out errorString);
            }

            ;
        }

        /// <summary>Gets a single Rapid Street record by its positive numeric ID.</summary>
        /// <param name="streetId">The ID of the street record.</param>
        /// <param name="errorString">An empty string on success, or a fixed request or parsing error.</param>
        /// <returns>The complete street record, or null on failure, JSON null or an empty response.</returns>
        public JObject GetRapidStreetAddress(long streetId, out string errorString)
        {
            if (streetId <= 0)
            {
                errorString = "A positive Rapid Street record ID is required.";
                return null;
            }

            var parameters = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            var endpoint = R4MEInfrastructureSettings.RapidStreetData + "/" +
                streetId.ToString(CultureInfo.InvariantCulture) + "/";
            var json = GetStringResponseFromAPI(parameters, endpoint, HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Rapid Street record request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Rapid Street record response was not a JSON object.";
                return null;
            }
        }

        /// <summary>
        ///     Returns rapid street data
        /// </summary>
        /// <param name="geoParams">The GeocodingParameters type object as the request parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>An array of the street data</returns>
        public ArrayList RapidStreetData(GeocodingParameters geoParams, out string errorString)
        {
            var request = new GeocodingRequest
            {
                Addresses = geoParams.Addresses,
                Format = geoParams.ExportFormat
            };

            var url = R4MEInfrastructureSettings.RapidStreetData;

            var result = new ArrayList();

            if (geoParams.Pk > 0)
            {
                url = url + "/" + geoParams.Pk + "/";

                var response = GetJsonObjectFromAPI<RapidStreetResponse>(request, url, HttpMethodType.Get, null, false,
                    out errorString);

                var dresult = new Dictionary<string, string>();

                if (response != null)
                {
                    dresult["zipcode"] = response.Zipcode;
                    dresult["street_name"] = response.StreetName;
                    result.Add(dresult);
                }
            }
            else
            {
                if ((geoParams.Offset > 0) | (geoParams.Limit > 0))
                    url = url + "/" + geoParams.Offset + "/" + geoParams.Limit + "/";

                var response = GetJsonObjectFromAPI<RapidStreetResponse[]>(request, url, HttpMethodType.Get, null,
                    false, out errorString);

                if (response != null)
                    foreach (var resp1 in response)
                    {
                        var dresult = new Dictionary<string, string>
                        {
                            {"zipcode", resp1.Zipcode},
                            {"street_name", resp1.StreetName}
                        };

                        result.Add(dresult);
                    }
            }

            return result;
        }

        /// <summary>Lists the complete Rapid Street records from the general listing.</summary>
        /// <param name="errorString">An empty string on success, or a fixed request or parsing error.</param>
        /// <returns>The complete JSON array, or null on failure, JSON null or an empty response.</returns>
        public JArray GetRapidStreets(out string errorString)
        {
            return ReadRapidStreetArray(R4MEInfrastructureSettings.RapidStreetData, null, null,
                "Rapid Street listing", out errorString);
        }

        /// <summary>Lists one explicit page of complete Rapid Street records.</summary>
        /// <param name="offset">A positive offset. The published endpoint requires a nonzero offset.</param>
        /// <param name="limit">The positive maximum number of records to request.</param>
        /// <param name="errorString">An empty string on success, or a fixed input, request or parsing error.</param>
        /// <returns>The complete JSON array, or null on failure, JSON null or an empty response.</returns>
        public JArray GetRapidStreets(int offset, int limit, out string errorString)
        {
            if (offset <= 0 || limit <= 0)
            {
                errorString = "A positive Rapid Street offset and limit are required.";
                return null;
            }

            return ReadRapidStreetArray(R4MEInfrastructureSettings.RapidStreetData,
                offset.ToString(CultureInfo.InvariantCulture), limit.ToString(CultureInfo.InvariantCulture),
                "Rapid Street listing", out errorString);
        }

        /// <summary>Lists Rapid Street records for a ZIP code.</summary>
        /// <param name="zipCode">The ZIP code as text, including any leading zeros.</param>
        /// <param name="errorString">An empty string on success, or a fixed input, request or parsing error.</param>
        /// <returns>The complete JSON array, or null on failure, JSON null or an empty response.</returns>
        public JArray GetRapidStreetsByZipcode(string zipCode, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(zipCode) || zipCode == "." || zipCode == "..")
            {
                errorString = "A Rapid Street ZIP code other than a dot segment is required.";
                return null;
            }

            return ReadRapidStreetArray(R4MEInfrastructureSettings.RapidStreetZipcode, zipCode, null,
                "Rapid Street ZIP", out errorString);
        }

        /// <summary>Lists Rapid Street records matching a ZIP code and house number.</summary>
        /// <param name="zipCode">The unescaped ZIP code, including any leading zeros.</param>
        /// <param name="houseNumber">The unescaped house number, including any leading zeros.</param>
        /// <param name="errorString">An empty string on success, or a fixed input, request or parsing error.</param>
        /// <returns>The complete JSON array, or null on failure, JSON null or an empty response.</returns>
        public JArray GetRapidStreetsByZipcodeAndHouseNumber(string zipCode, string houseNumber, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(zipCode) || zipCode == "." || zipCode == "..")
            {
                errorString = "A Rapid Street ZIP code other than a dot segment is required.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(houseNumber) || houseNumber == "." || houseNumber == "..")
            {
                errorString = "A Rapid Street house number other than a dot segment is required.";
                return null;
            }

            return ReadRapidStreetArray(R4MEInfrastructureSettings.RapidStreetService, zipCode, houseNumber,
                "Rapid Street house lookup", out errorString);
        }

        private JArray ReadRapidStreetArray(string baseEndpoint, string firstPathSegment, string secondPathSegment,
            string operation, out string errorString)
        {
            var parameters = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            string json;
            try
            {
                var endpoint = baseEndpoint + "/";
                if (firstPathSegment != null) endpoint += Uri.EscapeDataString(firstPathSegment) + "/";
                if (secondPathSegment != null) endpoint += Uri.EscapeDataString(secondPathSegment) + "/";
                json = GetStringResponseFromAPI(parameters, endpoint, HttpMethodType.Get, out var transportError);
                errorString = string.IsNullOrEmpty(transportError) ? string.Empty : operation + " request failed.";
                if (json == null || errorString.Length != 0) return null;
            }
            catch (UriFormatException)
            {
                errorString = operation + " request failed.";
                return null;
            }

            try
            {
                return JsonConvert.DeserializeObject<JArray>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = operation + " response was not a JSON array.";
                return null;
            }
        }

        /// <summary>
        ///     Return the rapid street zip codes
        /// </summary>
        /// <param name="geoParams">The GeocodingParameters type object as the request parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>An array of the street zipcodes</returns>
        public ArrayList RapidStreetZipcode(GeocodingParameters geoParams, out string errorString)
        {
            var request = new GeocodingRequest
            {
                Addresses = geoParams.Addresses,
                Format = geoParams.ExportFormat
            };

            var url = R4MEInfrastructureSettings.RapidStreetZipcode;

            var result = new ArrayList();

            if (geoParams.Zipcode != null)
            {
                url = url + "/" + geoParams.Zipcode + "/";
            }
            else
            {
                errorString = "Zipcode is not defined!...";
                return result;
            }

            if ((geoParams.Offset > 0) | (geoParams.Limit > 0))
                url = url + geoParams.Offset + "/" + geoParams.Limit + "/";

            var response = GetJsonObjectFromAPI<RapidStreetResponse[]>(request, url,
                HttpMethodType.Get, null, false, out errorString);

            if (response != null)
                foreach (var resp1 in response)
                {
                    var dresult = new Dictionary<string, string>
                    {
                        {"zipcode", resp1.Zipcode},
                        {"street_name", resp1.StreetName}
                    };

                    result.Add(dresult);
                }

            return result;
        }

        /// <summary>
        ///     Return the array of rapid street services
        /// </summary>
        /// <param name="geoParams">The GeocodingParameters type object as the request parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>An array of the street services</returns>
        public ArrayList RapidStreetService(GeocodingParameters geoParams, out string errorString)
        {
            var request = new GeocodingRequest
            {
                Addresses = geoParams.Addresses,
                Format = geoParams.ExportFormat
            };

            var url = R4MEInfrastructureSettings.RapidStreetService;

            var result = new ArrayList();

            if (geoParams.Zipcode != null)
            {
                url = url + "/" + geoParams.Zipcode + "/";
            }
            else
            {
                errorString = "Zipcode is not defined!...";
                return result;
            }

            if (geoParams.Housenumber != null)
            {
                url = url + geoParams.Housenumber + "/";
            }
            else
            {
                errorString = "Housenumber is not defined!...";
                return result;
            }

            if ((geoParams.Offset > 0) | (geoParams.Limit > 0))
                url = url + geoParams.Offset + "/" + geoParams.Limit + "/";

            var response = GetJsonObjectFromAPI<RapidStreetResponse[]>(request, url,
                HttpMethodType.Get, null, false, out errorString);

            if (response != null)
                foreach (var resp1 in response)
                {
                    var dresult = new Dictionary<string, string>
                    {
                        {"zipcode", resp1.Zipcode},
                        {"street_name", resp1.StreetName}
                    };

                    result.Add(dresult);
                }

            return result;
        }

        /// <summary>
        ///     Save addresses from temporary storage to database
        /// </summary>
        /// <param name="tempOptimizationProblemID">Temporary optimization problem ID with addresses</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>If true, the addresses saved to the database</returns>
        public bool SaveGeocodedAddressesToDatabase(string tempOptimizationProblemID, out string errorString)
        {
            var request = new GeocodingRequest();

            var json = Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                optimization_problem_id = tempOptimizationProblemID
            });
            HttpContent content = new StringContent(json);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

            var result =
                CompleteAsyncRequest(() => GetJsonObjectFromAPIAsync<UploadAddressesToTemporaryStorageResponse>(
                    request,
                    R4MEInfrastructureSettings.SaveGeocodedAddresses,
                    HttpMethodType.Post,
                    content,
                    false), out errorString);

            return result?.Status ?? false;
        }

        #endregion

        #region Multipart File Geocoding

        /// <summary>Sends file bytes and an upload ID through the legacy multipart geocoding endpoint.</summary>
        /// <param name="uploadId">The existing upload ID, sent without trimming or pre-encoding.</param>
        /// <param name="contents">The file bytes. Keep the array unchanged until the call returns.</param>
        /// <param name="fileName">The file basename without directory separators, quotes or line breaks.</param>
        /// <param name="statusCode">The HTTP status of the returned response, or null if no response was obtained.
        /// The existing client redirect behavior applies.</param>
        /// <param name="errorString">An empty string for a successful HTTP response; otherwise a fixed error description.</param>
        /// <returns>The complete response bytes, including non-success HTTP bodies. Empty bodies remain empty arrays.
        /// Returns null for invalid input or a transport failure. The body is not parsed or decoded.</returns>
        public byte[] UploadFileForGeocoding(string uploadId, byte[] contents, string fileName,
            out HttpStatusCode? statusCode, out string errorString)
        {
            statusCode = null;
            if (string.IsNullOrWhiteSpace(uploadId))
            {
                errorString = "An upload ID is required.";
                return null;
            }
            if (contents == null || contents.Length == 0)
            {
                errorString = "File contents are required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(fileName) || fileName == "." || fileName == ".." ||
                fileName.IndexOf('/') >= 0 || fileName.IndexOf('\\') >= 0 ||
                fileName.IndexOf('"') >= 0 || fileName.IndexOf('\r') >= 0 || fileName.IndexOf('\n') >= 0)
            {
                errorString = "A file name without a path, quotes or line breaks is required.";
                return null;
            }

            var result = Task.Run(() => UploadFileForGeocodingCore(uploadId, contents, fileName))
                .GetAwaiter().GetResult();
            statusCode = result.Item2;
            errorString = result.Item3;
            return result.Item1;
        }

        private async Task<Tuple<byte[], HttpStatusCode?, string>> UploadFileForGeocodingCore(
            string uploadId, byte[] contents, string fileName)
        {
            HttpStatusCode? statusCode = null;
            try
            {
                var parameters = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey))
                    parameters.ParametersCollection.Add("api_key", _mApiKey);
                parameters.ParametersCollection.Add("strUploadID", uploadId);
                var uri = new Uri(R4MEInfrastructureSettings.MainHost + "/actions/upload/csv-xls-geocode.php" +
                    parameters.Serialize());
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var body = new MultipartFormDataContent())
                using (var file = new ByteArrayContent(contents))
                {
                    file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    body.Add(file, "strFilename", fileName);
                    using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, body)
                        .ConfigureAwait(false))
                    using (response.RequestMessage)
                    {
                        statusCode = response.StatusCode;
                        var bytes = response.Content == null ? Array.Empty<byte>() :
                            await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        return Tuple.Create(bytes, statusCode, response.IsSuccessStatusCode
                            ? string.Empty : "File geocoding request failed.");
                    }
                }
            }
            catch (Exception)
            {
                return Tuple.Create<byte[], HttpStatusCode?, string>(null, statusCode,
                    "File geocoding request failed.");
            }
        }

        #endregion

        #region Stop Detection

        /// <summary>Detects stops in a trace using the Route4Me OA API.</summary>
        /// <param name="options">The JSON trace and any supplied detection settings.</param>
        /// <param name="errorString">An empty string on success or a fixed error description on failure.</param>
        /// <returns>The complete response, or null for a failure or an empty or JSON-null response.</returns>
        public JObject DetectStops(JObject options, out string errorString)
        {
            if (options == null)
            {
                errorString = "Stop detection options are required.";
                return null;
            }

            var request = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            string json;
            string transportError;
            using (var content = new StringContent(options.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(request, "https://oa.route4me.com/api/v1/stops/detect",
                    HttpMethodType.Post, content, true, out transportError);
            }

            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Stop detection request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Stop detection response was not a JSON object.";
                return null;
            }
        }

        #endregion

        #region Vehicles

        /// <summary>
        ///     Creates a vehicle
        /// </summary>
        /// <param name="vehicle">The VehicleV4Parameters type object as the request payload </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns>A created vehicle </returns>
        public VehicleV4CreateResponse CreateVehicle(VehicleV4Parameters vehicle, out string errorString)
        {
            return GetJsonObjectFromAPI<VehicleV4CreateResponse>(vehicle,
                R4MEInfrastructureSettings.Vehicle_V4_API,
                HttpMethodType.Post,
                out errorString);
        }

        /// <summary>
        ///     Returns the VehiclesPaginated type object containing an array of the vehicles
        /// </summary>
        /// <param name="vehParams"> The VehicleParameters type object as the query parameters </param>
        /// <param name="total"> out: Total number of the vehicles </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> The VehiclesPaginated type object containing an array of the vehicles</returns>
        public Vehicle[] GetVehicles(VehicleParameters vehParams, out string errorString)
        {
            return GetJsonObjectFromAPI<Vehicle[]>(vehParams, R4MEInfrastructureSettings.Vehicle_V4,
                HttpMethodType.Get,
                out errorString);
        }

        /// <summary>Reads one page from the legacy modules vehicles endpoint.</summary>
        /// <param name="page">The requested page, or null to use the server default.</param>
        /// <param name="perPage">The requested page size, or null to use the server default.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete page object, including the vehicles and pagination metadata, or null on failure.</returns>
        /// <example><code>var page = manager.GetPaginatedVehicles(1, 25, out var error);</code></example>
        public JObject GetPaginatedVehicles(long? page, long? perPage, out string errorString)
        {
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("with_pagination", "true");
            if (page.HasValue) query.ParametersCollection.Add("page", page.Value.ToString(CultureInfo.InvariantCulture));
            if (perPage.HasValue)
                query.ParametersCollection.Add("perPage", perPage.Value.ToString(CultureInfo.InvariantCulture));

            var json = GetJsonObjectFromAPI<string>(query, R4MEInfrastructureSettings.Vehicle_V4, HttpMethodType.Get,
                true, out errorString);
            if (!string.IsNullOrEmpty(errorString))
            {
                errorString = "Legacy vehicle page request failed.";
                return null;
            }

            try
            {
                var result = json == null ? null : JsonConvert.DeserializeObject<JObject>(json,
                    new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                if (result == null) errorString = "Legacy vehicle page response was not a JSON object.";
                return result;
            }
            catch (JsonException)
            {
                errorString = "Legacy vehicle page response was not a JSON object.";
                return null;
            }
        }

        /// <summary>
        ///     Returns a vehicle
        /// </summary>
        /// <param name="vehParams"> The VehicleParameters type object as the query parameters </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> A vehicle </returns>
        public VehicleV4Response GetVehicle(VehicleParameters vehParams, out string errorString)
        {
            if ((vehParams?.VehicleId?.Length ?? 0) != 32)
            {
                errorString = "The vehicle ID is not specified";
                return null;
            }

            return GetJsonObjectFromAPI<VehicleV4Response>(vehParams,
                R4MEInfrastructureSettings.Vehicle_V4 + @"/" + vehParams.VehicleId,
                HttpMethodType.Get,
                out errorString);
        }

        /// <summary>
        ///     Updates a vehicle
        /// </summary>
        /// <param name="vehParams">The VehicleV4Parameters type object as the request payload</param>
        /// <param name="vehicleId">Vehicle ID</param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns>The updated vehicle</returns>
        public VehicleV4Response UpdateVehicle(VehicleV4Parameters vehParams, string vehicleId, out string errorString)
        {
            if ((vehicleId?.Length ?? 0) != 32)
            {
                errorString = "The vehicle ID is not specified";
                return null;
            }

            return GetJsonObjectFromAPI<VehicleV4Response>(vehParams,
                R4MEInfrastructureSettings.Vehicle_V4 + @"/" + vehicleId,
                HttpMethodType.Put,
                out errorString);
        }

        /// <summary>
        ///     Removes a vehicle from a user's account
        /// </summary>
        /// <param name="vehParams"> The VehicleParameters type object as the query parameters containing parameter VehicleId </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns>The removed vehicle</returns>
        public VehicleV4Response DeleteVehicle(VehicleV4Parameters vehParams, out string errorString)
        {
            if ((vehParams?.VehicleId?.Length ?? 0) != 32)
            {
                errorString = "The vehicle ID is not specified";
                return null;
            }

            return GetJsonObjectFromAPI<VehicleV4Response>(vehParams,
                R4MEInfrastructureSettings.Vehicle_V4 + "/" + vehParams.VehicleId,
                HttpMethodType.Delete,
                out errorString);
        }

        /// <summary>
        ///     Removes a vehicle from a user's account
        /// </summary>
        /// <param name="vehParams">The VehicleParameters type object as the query parameters containing parameter VehicleId</param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns>The removed vehicle</returns>
        public VehicleV4Response DeleteVehicle(VehicleParameters vehParams, out string errorString)
        {
            if ((vehParams?.VehicleId?.Length ?? 0) != 32)
            {
                errorString = "The vehicle ID is not specified";
                return null;
            }

            return GetJsonObjectFromAPI<VehicleV4Response>(vehParams,
                R4MEInfrastructureSettings.Vehicle_V4 + "/" + vehParams.VehicleId,
                HttpMethodType.Delete,
                out errorString);
        }

        #endregion

        #region Territories

        /// <summary>
        ///     Creates a territory
        /// </summary>
        /// <param name="avoidanceZoneParameters"> The AvoidanceZoneParameters type object as the request payload </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> The Territory type object </returns>
        public TerritoryZone CreateTerritory(AvoidanceZoneParameters avoidanceZoneParameters, out string errorString)
        {
            return GetJsonObjectFromAPI<TerritoryZone>(avoidanceZoneParameters,
                R4MEInfrastructureSettings.Territory,
                HttpMethodType.Post,
                out errorString);
        }

        /// <summary>
        ///     Gets the territories by parameters
        /// </summary>
        /// <param name="avoidanceZoneQuery"> >The AvoidanceZoneQuery type object as the query parameters </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> The teritories </returns>
        public AvoidanceZone[] GetTerritories(AvoidanceZoneQuery avoidanceZoneQuery, out string errorString)
        {
            return GetJsonObjectFromAPI<AvoidanceZone[]>(avoidanceZoneQuery,
                R4MEInfrastructureSettings.Territory,
                HttpMethodType.Get,
                out errorString);
        }

        /// <summary>
        ///     Gets a territory by query parameters (TerritoryId)
        /// </summary>
        /// <param name="territoryQuery"> The TerritoryQuery type object as query parmaeters </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> A TerritoryZone type object </returns>
        public TerritoryZone GetTerritory(TerritoryQuery territoryQuery, out string errorString)
        {
            return GetJsonObjectFromAPI<TerritoryZone>(territoryQuery,
                R4MEInfrastructureSettings.Territory,
                HttpMethodType.Get,
                out errorString);
        }

        /// <summary>
        ///     Removes a trritory (by TerritoryId)
        /// </summary>
        /// <param name="territoryQuery"> The AvoidanceZoneQuery type object as query parmaeters (TerritoryId) </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> Result status: true/false </returns>
        public bool RemoveTerritory(AvoidanceZoneQuery territoryQuery, out string errorString)
        {
            var result = GetJsonObjectFromAPI<StatusResponse>(territoryQuery, R4MEInfrastructureSettings.Territory,
                HttpMethodType.Delete, out errorString);

            return result.Status;
        }

        /// <summary>
        ///     Updates a territory
        /// </summary>
        /// <param name="tereritoryParameters"> The AvoidanceZoneParameters type object as the request payload </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns> Territory Object </returns>
        public AvoidanceZone UpdateTerritory(AvoidanceZoneParameters tereritoryParameters, out string errorString)
        {
            return GetJsonObjectFromAPI<AvoidanceZone>(tereritoryParameters,
                R4MEInfrastructureSettings.Territory,
                HttpMethodType.Put,
                out errorString);
        }

        #endregion

        #region Telematics Vendors

        /// <summary>
        ///     Returns the telematics vendors
        /// </summary>
        /// <param name="vendorParams"> The TelematicsVendorParameters type object as query parameters </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns>The telematics vendors</returns>
        public TelematicsVendorsResponse GetAllTelematicsVendors(TelematicsVendorParameters vendorParams,
            out string errorString)
        {
            var result = GetJsonObjectFromAPI<TelematicsVendorsResponse>(vendorParams,
                R4MEInfrastructureSettings.TelematicsVendorsHost,
                HttpMethodType.Get,
                out errorString);

            return result;
        }

        /// <summary>
        ///     Returns a telematics vendor
        /// </summary>
        /// <param name="vendorParams"> The TelematicsVendorParameters type object as query parameters (vendorID) </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns>A telematics vendor</returns>
        public TelematicsVendorResponse GetTelematicsVendor(TelematicsVendorParameters vendorParams,
            out string errorString)
        {
            return GetJsonObjectFromAPI<TelematicsVendorResponse>(vendorParams,
                R4MEInfrastructureSettings.TelematicsVendorsHost,
                HttpMethodType.Get,
                out errorString);
        }

        /// <summary>
        ///     Searches for the telematics vendors
        /// </summary>
        /// <param name="vendorParams"> The TelematicsVendorParameters type object as query parameters </param>
        /// <param name="errorString"> out: Error as string </param>
        /// <returns>The TelematicsVendorsSearchResponse type object containing found telematics vendors</returns>
        public TelematicsVendorsResponse SearchTelematicsVendors(TelematicsVendorParameters vendorParams,
            out string errorString)
        {
            return GetJsonObjectFromAPI<TelematicsVendorsResponse>(vendorParams,
                R4MEInfrastructureSettings.TelematicsVendorsHost,
                HttpMethodType.Get,
                out errorString);
        }

        /// <summary>
        ///     Register telematics member
        /// </summary>
        /// <param name="vendorParams">Parameters containing API key and member ID</param>
        /// <param name="errorString"> out: Error as string</param>
        /// <returns>Response with a member's API token</returns>
        public TelematicsRegisterMemberResponse RegisterTelematicsMember(TelematicsVendorParameters vendorParams,
            out string errorString)
        {
            vendorParams.PrepareForSerialization();

            return GetJsonObjectFromAPI<TelematicsRegisterMemberResponse>(vendorParams,
                R4MEInfrastructureSettings.TelematicsRegisterHost,
                HttpMethodType.Get,
                out errorString);
        }

        /// <summary>Lists vendor information for a member's telematics account.</summary>
        /// <param name="apiToken">The member's telematics API token.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <returns>The complete vendor array, or null on failure or an empty or JSON-null response.</returns>
        /// <remarks>The response can contain credential settings and defaults. Avoid logging those values.</remarks>
        public JArray GetTelematicsAccountVendors(string apiToken, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(apiToken))
            {
                errorString = "A telematics account API token is required.";
                return null;
            }

            return GetTelematicsTokenJson<JArray>(
                () => new Uri(R4MEInfrastructureSettings.TelematicsVendorsInfo +
                    "?api_token=" + Uri.EscapeDataString(apiToken)),
                "Telematics account vendors", "application/json", HttpStatusCode.OK,
                "Telematics account vendors returned invalid JSON.", out errorString);
        }

        /// <summary>Gets one vehicle's information from the legacy telematics gateway.</summary>
        /// <param name="apiToken">The gateway API token, separate from the manager's Route4Me API key.</param>
        /// <param name="vehicleId">The vehicle ID, encoded as a single path segment.</param>
        /// <param name="errorString">An empty string on success; otherwise a credential-free error description.</param>
        /// <returns>The complete vehicle JSON object, including custom data and VIN information.</returns>
        public JObject GetTelematicsGatewayVehicleInfo(string apiToken, string vehicleId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(apiToken))
            {
                errorString = "A telematics gateway API token is required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(vehicleId) || vehicleId == "." || vehicleId == "..")
            {
                errorString = "A telematics vehicle ID other than a dot segment is required.";
                return null;
            }

            return GetTelematicsGatewayJson<JObject>(
                () => new Uri(R4MEInfrastructureSettings.TelematicsGatewayVehicleInfo + "/" +
                    Uri.EscapeDataString(vehicleId) + "?api_token=" + Uri.EscapeDataString(apiToken)),
                "Legacy telematics gateway returned invalid vehicle information JSON.", out errorString);
        }

        /// <summary>Gets a vehicle's tracking points from the legacy telematics gateway.</summary>
        /// <param name="apiToken">The gateway API token, separate from the manager's Route4Me API key.</param>
        /// <param name="vehicleId">The vehicle ID, encoded as a single path segment.</param>
        /// <param name="errorString">An empty string on success; otherwise a credential-free error description.</param>
        /// <returns>The complete tracking rows, including timestamps, coordinates, speed and additional fields.</returns>
        public JObject[] GetTelematicsGatewayVehicleTrack(string apiToken, string vehicleId, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(apiToken))
            {
                errorString = "A telematics gateway API token is required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(vehicleId) || vehicleId == "." || vehicleId == "..")
            {
                errorString = "A telematics vehicle ID other than a dot segment is required.";
                return null;
            }

            return GetTelematicsGatewayJson<JObject[]>(
                () => new Uri(R4MEInfrastructureSettings.TelematicsGatewayVehicleInfo + "/" +
                    Uri.EscapeDataString(vehicleId) + "/track?api_token=" + Uri.EscapeDataString(apiToken)),
                "Legacy telematics gateway returned invalid vehicle tracking JSON.", out errorString);
        }

        /// <summary>Gets vehicle locations for a connection from the legacy telematics gateway.</summary>
        /// <param name="apiToken">The gateway API token, separate from the manager's Route4Me API key.</param>
        /// <param name="connectionToken">The connection token, encoded as a single path segment.</param>
        /// <param name="errorString">An empty string on success; otherwise a credential-free error description.</param>
        /// <returns>The complete location rows, preserving the gateway's mixed field names and nested data.</returns>
        public JObject[] GetTelematicsGatewayVehicleLocations(string apiToken, string connectionToken,
            out string errorString)
        {
            if (string.IsNullOrWhiteSpace(apiToken))
            {
                errorString = "A telematics gateway API token is required.";
                return null;
            }
            if (string.IsNullOrWhiteSpace(connectionToken) || connectionToken == "." || connectionToken == "..")
            {
                errorString = "A telematics connection token other than a dot segment is required.";
                return null;
            }

            return GetTelematicsGatewayJson<JObject[]>(
                () => new Uri(R4MEInfrastructureSettings.TelematicsGatewayConnections + "/" +
                    Uri.EscapeDataString(connectionToken) + "/vehicles/locations?api_token=" +
                    Uri.EscapeDataString(apiToken)),
                "Legacy telematics gateway returned invalid location JSON.", out errorString);
        }

        /// <summary>Lists connection accounts from the legacy telematics gateway.</summary>
        /// <param name="apiToken">The gateway API token, separate from the manager's Route4Me API key.</param>
        /// <param name="errorString">An empty string on success; otherwise a credential-free error description.</param>
        /// <returns>The complete connection rows, including nullable attributes and additional metadata.</returns>
        public JObject[] ListTelematicsGatewayConnections(string apiToken, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(apiToken))
            {
                errorString = "A telematics gateway API token is required.";
                return null;
            }

            return GetTelematicsGatewayJson<JObject[]>(
                () => new Uri(R4MEInfrastructureSettings.TelematicsGatewayConnections +
                    "?api_token=" + Uri.EscapeDataString(apiToken)),
                "Legacy telematics gateway returned invalid connection inventory JSON.", out errorString);
        }

        /// <summary>Reads connection errors from the legacy telematics gateway.</summary>
        /// <param name="apiToken">The gateway API token, separate from the manager's Route4Me API key.</param>
        /// <param name="page">The requested page, or null to use the gateway default.</param>
        /// <param name="limit">The requested number of rows per page, or null to use the gateway default.</param>
        /// <param name="errorString">An empty string on success; otherwise a credential-free error description.</param>
        /// <returns>The complete errors collection, including pagination and diagnostic fields.</returns>
        public JObject GetTelematicsGatewayErrors(string apiToken, int? page, int? limit, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(apiToken))
            {
                errorString = "A telematics gateway API token is required.";
                return null;
            }

            return GetTelematicsGatewayJson<JObject>(() =>
            {
                var url = R4MEInfrastructureSettings.TelematicsGatewayErrors + "?api_token=" +
                    Uri.EscapeDataString(apiToken);
                if (page.HasValue) url += "&page=" + page.Value.ToString(CultureInfo.InvariantCulture);
                if (limit.HasValue) url += "&limit=" + limit.Value.ToString(CultureInfo.InvariantCulture);
                return new Uri(url);
            }, "Legacy telematics gateway returned invalid error collection JSON.", out errorString);
        }

        private T GetTelematicsGatewayJson<T>(Func<Uri> createUri, string invalidJsonError, out string errorString)
            where T : class
        {
            return GetTelematicsTokenJson<T>(createUri, "Legacy telematics gateway", "text/html", null,
                invalidJsonError, out errorString);
        }

        private T GetTelematicsTokenJson<T>(Func<Uri> createUri, string errorContext, string acceptMediaType,
            HttpStatusCode? expectedStatusCode, string invalidJsonError, out string errorString,
            Func<HttpClient> getClient = null) where T : class
        {
            var response = Task.Run(() => GetTelematicsTokenJsonCore<T>(createUri, errorContext, acceptMediaType,
                expectedStatusCode, invalidJsonError, getClient)).GetAwaiter().GetResult();
            errorString = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<T, string>> GetTelematicsTokenJsonCore<T>(Func<Uri> createUri, string errorContext,
            string acceptMediaType, HttpStatusCode? expectedStatusCode, string invalidJsonError,
            Func<HttpClient> getClient) where T : class
        {
            try
            {
                // These endpoints use the token supplied by their callers.
                var uri = createUri();
                var requestUri = getClient == null ? new Uri(uri.PathAndQuery, UriKind.Relative) : uri;
                using (var holder = getClient == null ? _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)) : null)
                using (var request = new HttpRequestMessage(HttpMethod.Get, requestUri))
                {
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(acceptMediaType));
                    var client = getClient == null ? holder.HttpClient : getClient();
                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        var isSuccess = expectedStatusCode.HasValue
                            ? response.StatusCode == expectedStatusCode.Value
                            : response.IsSuccessStatusCode;
                        if (!isSuccess)
                            return Tuple.Create<T, string>(null,
                                errorContext + " request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                        var json = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var result = JsonConvert.DeserializeObject<T>(json, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(result, string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<T, string>(null, invalidJsonError);
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<T, string>(null, errorContext + " request was canceled or timed out.");
            }
            catch (Exception)
            {
                // Exception messages and response bodies may contain either credential or the request URI.
                return Tuple.Create<T, string>(null, errorContext + " request failed.");
            }
        }

        /// <summary>Lists vehicle information from the legacy telematics gateway.</summary>
        /// <param name="apiToken">The gateway API token, separate from the manager's Route4Me API key.</param>
        /// <param name="errorString">An empty string on success; otherwise a credential-free error description.</param>
        /// <returns>The complete vehicle rows, preserving their field names, value types and additional data.</returns>
        public JObject[] ListTelematicsGatewayVehicles(string apiToken, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(apiToken))
            {
                errorString = "A telematics gateway API token is required.";
                return null;
            }

            return GetTelematicsGatewayJson<JObject[]>(
                () => new Uri(R4MEInfrastructureSettings.TelematicsGatewayVehicles +
                    "?api_token=" + Uri.EscapeDataString(apiToken)),
                "Legacy telematics gateway returned invalid vehicle inventory JSON.", out errorString);
        }

        /// <summary>
        ///     Get all telematics connections.
        /// </summary>
        /// <param name="vendorParams">Parameters containing API token</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>An array of the telematics connections</returns>
        public TelematicsConnection[] GetTelematicsConnections(TelematicsVendorParameters vendorParams,
            out string errorString)
        {
            var result = GetJsonObjectFromAPI<TelematicsConnection[]>(vendorParams,
                R4MEInfrastructureSettings.TelematicsConnection,
                HttpMethodType.Get,
                out errorString);

            return result;
        }

        /// <summary>
        ///     Create a telematics connection.
        /// </summary>
        /// <param name="apiToken">API token</param>
        /// <param name="connectionParams">Telematics connection parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>Created telematics connection</returns>
        public TelematicsConnection CreateTelematicsConnection(string apiToken,
            TelematicsConnectionParameters connectionParams,
            out string errorString
        )
        {
            var roParames = new GenericParameters();
            roParames.ParametersCollection.Add("api_token", apiToken);

            var keyValues = new List<KeyValuePair<string, string>>();

            if (connectionParams.AccountId != null)
                keyValues.Add(new KeyValuePair<string, string>("account_id", connectionParams.AccountId));
            if (connectionParams.UserName != null)
                keyValues.Add(new KeyValuePair<string, string>("username", connectionParams.UserName));
            if (connectionParams.Password != null)
                keyValues.Add(new KeyValuePair<string, string>("password", connectionParams.Password));
            if (connectionParams.Host != null)
                keyValues.Add(new KeyValuePair<string, string>("host", connectionParams.Host));
            if (connectionParams.VendorID != null)
                keyValues.Add(new KeyValuePair<string, string>("vendor_id", connectionParams.VendorID.ToString()));
            if (connectionParams.Name != null)
                keyValues.Add(new KeyValuePair<string, string>("name", connectionParams.Name));
            if (connectionParams.VehiclePositionRefreshRate != null)
                keyValues.Add(new KeyValuePair<string, string>("vehicle_position_refresh_rate",
                    connectionParams.VehiclePositionRefreshRate.ToString()));
            if (connectionParams.UserId != null)
                keyValues.Add(new KeyValuePair<string, string>("user_id", connectionParams.UserId.ToString()));
            if (connectionParams.ID != null)
                keyValues.Add(new KeyValuePair<string, string>("id", connectionParams.ID.ToString()));
            if (connectionParams.Vendor != null)
                keyValues.Add(new KeyValuePair<string, string>("vendor", connectionParams.Vendor));

            using (HttpContent httpContent = new FormUrlEncodedContent(keyValues))
            {
                var response = GetJsonObjectFromAPI<TelematicsConnection>
                (roParames, R4MEInfrastructureSettings.TelematicsConnection,
                    HttpMethodType.Post, httpContent, out errorString);

                return response;
            }

            ;
        }

        /// <summary>
        ///     Delete a telematics connection
        /// </summary>
        /// <param name="apiToken">API token</param>
        /// <param name="connectionToken">Connection token</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>Deleted telematics connection</returns>
        public TelematicsConnection DeleteTelematicsConnection(string apiToken,
            string connectionToken,
            out string errorString)
        {
            var roParames = new GenericParameters();
            roParames.ParametersCollection.Add("api_token", apiToken);
            roParames.ParametersCollection.Add("connection_token", connectionToken);

            var result = GetJsonObjectFromAPI<TelematicsConnection>(roParames,
                R4MEInfrastructureSettings.TelematicsConnection,
                HttpMethodType.Delete,
                out errorString);

            return result;
        }

        /// <summary>
        ///     Update telematics connection
        /// </summary>
        /// <param name="apiToken">API token</param>
        /// <param name="connectionToken">Connection token</param>
        /// <param name="connectionParams">Telematics connection parameters</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>Updated telematics connection</returns>
        public TelematicsConnection UpdateTelematicsConnection(string apiToken,
            string connectionToken,
            TelematicsConnectionParameters connectionParams,
            out string errorString)
        {
            if (connectionParams == null)
            {
                errorString = "The connection parameters should be specified";
                return null;
            }

            var roParames = new GenericParameters();
            roParames.ParametersCollection.Add("api_token", apiToken);
            roParames.ParametersCollection.Add("connection_token", connectionToken);

            var keyValues = new List<KeyValuePair<string, string>>();

            if (connectionParams.AccountId != null)
                keyValues.Add(new KeyValuePair<string, string>("account_id", connectionParams.AccountId));
            if (connectionParams.UserName != null)
                keyValues.Add(new KeyValuePair<string, string>("username", connectionParams.UserName));
            if (connectionParams.Password != null)
                keyValues.Add(new KeyValuePair<string, string>("password", connectionParams.Password));
            if (connectionParams.Host != null)
                keyValues.Add(new KeyValuePair<string, string>("host", connectionParams.Host));
            if (connectionParams.VendorID != null)
                keyValues.Add(new KeyValuePair<string, string>("vendor_id", connectionParams.VendorID.ToString()));
            if (connectionParams.Name != null)
                keyValues.Add(new KeyValuePair<string, string>("name", connectionParams.Name));
            if (connectionParams.VehiclePositionRefreshRate != null)
                keyValues.Add(new KeyValuePair<string, string>("vehicle_position_refresh_rate",
                    connectionParams.VehiclePositionRefreshRate.ToString()));
            if (connectionParams.UserId != null)
                keyValues.Add(new KeyValuePair<string, string>("user_id", connectionParams.UserId.ToString()));
            if (connectionParams.Vendor != null)
                keyValues.Add(new KeyValuePair<string, string>("vendor", connectionParams.Vendor));

            using (HttpContent httpContent = new FormUrlEncodedContent(keyValues))
            {
                var response = GetJsonObjectFromAPI<TelematicsConnection>
                (roParames, R4MEInfrastructureSettings.TelematicsConnection,
                    HttpMethodType.Put, httpContent, out errorString);

                return response;
            }

            ;
        }

        /// <summary>
        ///     Get a telematics connection
        /// </summary>
        /// <param name="apiToken">API token</param>
        /// <param name="connectionToken">Connection token</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>Telematics connection</returns>
        public TelematicsConnection GetTelematicsConnection(string apiToken,
            string connectionToken,
            out string errorString)
        {
            var roParames = new GenericParameters();
            roParames.ParametersCollection.Add("api_token", apiToken);
            roParames.ParametersCollection.Add("connection_token", connectionToken);

            var result = GetJsonObjectFromAPI<TelematicsConnection>(roParames,
                R4MEInfrastructureSettings.TelematicsConnection,
                HttpMethodType.Get,
                out errorString);

            return result;
        }

        #endregion

        #endregion

        #region OA System Algorithms, Vendors, Depots and Detected Routes

        /// <summary>Lists the system algorithms available in Route4Me Operational Assessment.</summary>
        /// <param name="errorString">An empty string on success or an error description on failure.</param>
        /// <returns>The complete JSON response containing the algorithm list, or null when unavailable.</returns>
        public JObject GetOaSystemAlgorithms(out string errorString)
        {
            return GetOaDirectoryResponse("https://oa.route4me.com/api/v1/algos/", "OA system algorithms", out errorString);
        }

        /// <summary>Lists vendors in Route4Me Operational Assessment using the manager's API key.</summary>
        /// <param name="errorString">An empty string on success or an error description on failure.</param>
        /// <returns>The complete JSON object containing the vendor array in data, or null when unavailable.</returns>
        public JObject GetOaVendors(out string errorString)
        {
            return GetOaDirectoryResponse("https://oa.route4me.com/api/v1/vendors", "OA vendors", out errorString);
        }

        /// <summary>Reads one depot from Route4Me Operational Assessment.</summary>
        /// <param name="depotId">The depot ID, encoded as a single path segment.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The complete JSON response, including its data and metadata, or null when unavailable.</returns>
        public JObject GetOaDepot(string depotId, out string errorString)
        {
            if (string.IsNullOrEmpty(depotId) || depotId == "." || depotId == "..")
            {
                errorString = "An OA depot ID other than a dot segment is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            return ReadOaJsonResponse(() => OaDepotPath + Uri.EscapeDataString(depotId), query,
                "OA depot", out errorString);
        }

        /// <summary>Lists depots for a member in Route4Me Operational Assessment.</summary>
        /// <param name="memberId">The member ID, including any leading zeros.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <param name="algorithmId">The optional algorithm ID. Null omits the filter.</param>
        /// <returns>The complete JSON response containing the depots, or null when unavailable.</returns>
        public JObject GetOaDepots(string memberId, out string errorString, string algorithmId = null)
        {
            if (string.IsNullOrEmpty(memberId))
            {
                errorString = "An OA depot member ID is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("member_id", memberId);
            if (algorithmId != null) query.ParametersCollection.Add("algo_id", algorithmId);

            return ReadOaJsonResponse(() => OaDepotPath, query, "OA depot", out errorString);
        }

        /// <summary>Lists detected routes for an Operational Assessment member within the supplied bounds.</summary>
        /// <param name="memberId">The member's numeric Route4Me ID.</param>
        /// <param name="timestampFrom">The start timestamp, including zero when specified.</param>
        /// <param name="timestampTo">The end timestamp, including zero when specified.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <returns>The complete JSON response with detected routes in data, or null when unavailable.</returns>
        public JObject ListOaDetectedRoutes(BigInteger memberId, BigInteger timestampFrom, BigInteger timestampTo,
            out string errorString)
        {
            return ReadOaDetectedRoutes(memberId, null, timestampFrom, timestampTo, out errorString);
        }

        /// <summary>Gets the detected-route data for a member and an internal route ID.</summary>
        /// <param name="memberId">The member's numeric Route4Me ID.</param>
        /// <param name="internalRouteId">The opaque internal route ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success or a credential-free error description.</param>
        /// <param name="timestampFrom">The optional start timestamp.</param>
        /// <param name="timestampTo">The optional end timestamp.</param>
        /// <returns>The complete JSON response, including the data array, or null when unavailable.</returns>
        public JObject GetOaDetectedRoute(BigInteger memberId, string internalRouteId, out string errorString,
            BigInteger? timestampFrom = null, BigInteger? timestampTo = null)
        {
            if (string.IsNullOrEmpty(internalRouteId) || internalRouteId == "." || internalRouteId == "..")
            {
                errorString = "An internal route ID other than a dot segment is required.";
                return null;
            }

            return ReadOaDetectedRoutes(memberId, internalRouteId, timestampFrom, timestampTo, out errorString);
        }

        private JObject ReadOaDetectedRoutes(BigInteger memberId, string internalRouteId, BigInteger? timestampFrom,
            BigInteger? timestampTo, out string errorString)
        {
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "An Operational Assessment API key is required.";
                return null;
            }

            var path = "/api/v1/audit/members/" + memberId.ToString(CultureInfo.InvariantCulture) + "/detected-routes";
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            if (timestampFrom.HasValue)
                query.ParametersCollection.Add("timestamp_from", timestampFrom.Value.ToString(CultureInfo.InvariantCulture));
            if (timestampTo.HasValue)
                query.ParametersCollection.Add("timestamp_to", timestampTo.Value.ToString(CultureInfo.InvariantCulture));

            return ReadOaJsonResponse(
                () => internalRouteId == null ? path : path + "/" + Uri.EscapeDataString(internalRouteId),
                query, "OA detected routes", out errorString);
        }

        private JObject ReadOaJsonResponse(Func<string> path, LegacyEncodedQueryParameters query, string operation,
            out string errorString, HttpMethod method = null, JObject requestBody = null,
            Func<HttpContent> createContent = null)
        {
            if (string.IsNullOrEmpty(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            return CompleteAsyncRequest(() => ReadOaJsonResponseAsync(path, query, operation, method,
                requestBody, createContent), out errorString);
        }

        private async Task<Tuple<JObject, string>> ReadOaJsonResponseAsync(Func<string> path,
            LegacyEncodedQueryParameters query, string operation, HttpMethod method, JObject requestBody,
            Func<HttpContent> createContent)
        {
            try
            {
                var client = _oaClientOverride ?? OaJsonReadClient.Value;
                using (var request = new HttpRequestMessage(method ?? HttpMethod.Get, OaHost + path() + query.Serialize()))
                {
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    if (requestBody != null)
                    {
                        request.Content = new StringContent(requestBody.ToString(Formatting.None), Encoding.UTF8);
                        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    }
                    else if (createContent != null)
                    {
                        request.Content = createContent();
                    }

                    using (var deadline = request.Method == HttpMethod.Post
                        ? new CancellationTokenSource(TimeSpan.FromMinutes(5))
                        : null)
                    using (var response = await client.SendAsync(request, deadline?.Token ?? CancellationToken.None)
                        .ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<JObject, string>(null, operation + " request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                        var body = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var result = JsonConvert.DeserializeObject<JObject>(body, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(result, string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, string>(null, operation + " response was not a JSON object.");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, string>(null, operation + " request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, string>(null, operation + " request failed.");
            }
        }

        private JObject GetOaDirectoryResponse(string endpoint, string operation, out string errorString)
        {
            var request = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            var json = GetStringResponseFromAPI(request, endpoint, HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : operation + " request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = operation + " response was not a JSON object.";
                return null;
            }
        }

        #endregion

        #region OA Report Settings

        private const string OaReportSettingsPath = "/api/v1/report/settings";
        private static readonly Lazy<HttpClient> OaReportSettingsClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(OaHost, allowAutoRedirect: false, useCookies: false));

        /// <summary>Reads the report settings for one Route4Me Operational Assessment user.</summary>
        /// <param name="userId">The user's unescaped OA ID.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The HTTP success status and complete response text, or null on failure.</returns>
        public OaReportSettingsResponse GetOaReportSettings(string userId, out string errorString)
        {
            return SendOaReportSettings(HttpMethod.Get, userId, null, out errorString);
        }

        /// <summary>Creates report settings in Route4Me Operational Assessment.</summary>
        /// <param name="userId">The OA user ID to send in the JSON body. Null omits the field.</param>
        /// <param name="description">The description. Null omits the field.</param>
        /// <param name="settings">The settings object. Null omits the field and an empty object sends {}.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The HTTP success status and complete response text, or null on failure.</returns>
        public OaReportSettingsResponse CreateOaReportSettings(string userId, string description, JObject settings,
            out string errorString)
        {
            var body = new JObject();
            if (userId != null) body.Add("user_id", userId);
            if (description != null) body.Add("description", description);
            if (settings != null) body.Add("settings", settings.DeepClone());

            return SendOaReportSettings(HttpMethod.Post, null, body, out errorString);
        }

        /// <summary>Deletes the report settings for one Route4Me Operational Assessment user.</summary>
        /// <param name="userId">The user's unescaped OA ID.</param>
        /// <param name="errorString">An empty string on success, or a fixed error description.</param>
        /// <returns>The HTTP success status and complete acknowledgment text, or null on failure.</returns>
        public OaReportSettingsResponse DeleteOaReportSettings(string userId, out string errorString)
        {
            return SendOaReportSettings(HttpMethod.Delete, userId, null, out errorString);
        }

        private OaReportSettingsResponse SendOaReportSettings(HttpMethod method, string userId, JObject body,
            out string errorString)
        {
            if (string.IsNullOrEmpty(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            if (body == null && string.IsNullOrEmpty(userId))
            {
                errorString = "An OA report user ID is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            if (body == null) query.ParametersCollection.Add("user_id", userId);

            return CompleteAsyncRequest(() => SendOaReportSettingsAsync(method, query, body), out errorString);
        }

        private async Task<Tuple<OaReportSettingsResponse, string>> SendOaReportSettingsAsync(HttpMethod method,
            LegacyEncodedQueryParameters query, JObject body)
        {
            try
            {
                var client = _oaClientOverride ?? OaReportSettingsClient.Value;
                using (var request = new HttpRequestMessage(method, OaHost + OaReportSettingsPath + query.Serialize()))
                {
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    if (body != null)
                    {
                        request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8);
                        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    }

                    using (var deadline = method == HttpMethod.Post
                        ? new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(5))
                        : null)
                    using (var response = await client.SendAsync(request,
                        deadline?.Token ?? System.Threading.CancellationToken.None).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<OaReportSettingsResponse, string>(null, "OA report settings request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");

                        var rawBody = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return Tuple.Create(new OaReportSettingsResponse(response.StatusCode, rawBody), string.Empty);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<OaReportSettingsResponse, string>(null, "OA report settings request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<OaReportSettingsResponse, string>(null, "OA report settings request failed.");
            }
        }

        #endregion

        #region OA Route Data Proxy

        /// <summary>Gets a route through the Operational Assessment route data proxy.</summary>
        /// <param name="routeId">The route ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success, or a credential-free error description.</param>
        /// <returns>The complete route JSON object, or null when unavailable.</returns>
        public JObject GetOaRouteData(string routeId, out string errorString)
        {
            return ReadOaRouteData(string.Empty, routeId, out errorString);
        }

        /// <summary>Gets baseline telemetry and route information for an analyzed route.</summary>
        /// <param name="analyzedRouteId">The analyzed route ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success, or a credential-free error description.</param>
        /// <returns>The complete actual-route object, including raw track and vehicle fields, or null when unavailable.</returns>
        public JObject GetOaActualRouteData(string analyzedRouteId, out string errorString)
        {
            return ReadOaRouteData("actual/", analyzedRouteId, out errorString);
        }

        /// <summary>Gets combined route analysis information for an analyzed route.</summary>
        /// <param name="analyzedRouteId">The analyzed route ID, encoded as one path segment.</param>
        /// <param name="errorString">An empty string on success, or a credential-free error description.</param>
        /// <returns>The complete combined-route object, including data and metadata, or null when unavailable.</returns>
        public JObject GetOaCombinedRouteData(string analyzedRouteId, out string errorString)
        {
            return ReadOaRouteData("combined/", analyzedRouteId, out errorString);
        }

        private JObject ReadOaRouteData(string resource, string id, out string errorString)
        {
            if (string.IsNullOrEmpty(id) || id == "." || id == "..")
            {
                errorString = "An OA route-data ID other than a dot segment is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            return ReadOaJsonResponse(() => "/api/v1/route-data-proxy/" + resource + Uri.EscapeDataString(id),
                query, "OA route data proxy", out errorString);
        }

        #endregion

        #region Grouped Statistics

        /// <summary>Gets grouped event counts from the Route4Me OA statistics API.</summary>
        /// <param name="statistic">The event to count.</param>
        /// <param name="fromTimestamp">The from_ts Unix timestamp in seconds.</param>
        /// <param name="trimTimestamp">The trim_ts Unix timestamp in seconds.</param>
        /// <param name="errorString">An empty string on success or a fixed error description on failure.</param>
        /// <returns>The complete response with data rows, or null on failure or an empty or JSON-null response.</returns>
        public JObject GetGroupedStatistics(GroupedStatistic statistic, long fromTimestamp, long trimTimestamp,
            out string errorString)
        {
            string operation;
            switch (statistic)
            {
                case GroupedStatistic.GpsTracksReceived: operation = "gps-track/received"; break;
                case GroupedStatistic.AnalysisSessionsCreated: operation = "analysis-session/created"; break;
                case GroupedStatistic.DepotsDetected: operation = "depot/detected"; break;
                case GroupedStatistic.RoutesCreated: operation = "route/created"; break;
                case GroupedStatistic.RouteDestinationsCreated: operation = "route-destination/created"; break;
                case GroupedStatistic.StopsDetected: operation = "stop/detected"; break;
                case GroupedStatistic.TelematicsConnectionsCreated: operation = "telematic-connection/created"; break;
                default:
                    errorString = "A supported grouped statistic is required.";
                    return null;
            }

            var request = new LegacyEncodedQueryParameters
            {
                ApiKey = string.IsNullOrEmpty(_mApiKey) ? null : _mApiKey
            };
            request.ParametersCollection.Add("from_ts", fromTimestamp.ToString(CultureInfo.InvariantCulture));
            request.ParametersCollection.Add("trim_ts", trimTimestamp.ToString(CultureInfo.InvariantCulture));
            var endpoint = "https://oa.route4me.com/api/v1/statistics/" + operation + "/count-grouped";

            var json = GetStringResponseFromAPI(request, endpoint, HttpMethodType.Get, out var transportError);
            errorString = string.IsNullOrEmpty(transportError) ? string.Empty : "Grouped statistics request failed.";
            if (json == null || errorString.Length != 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException)
            {
                errorString = "Grouped statistics response was not a JSON object.";
                return null;
            }
        }

        #endregion

        #region Generic Methods

        public string GetStringResponseFromAPI(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            out string errorMessage)
        {
            var result = GetJsonObjectFromAPI<string>(optimizationParameters,
                url,
                httpMethod,
                true,
                out errorMessage);

            return result;
        }

        public T GetJsonObjectFromAPI<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            out string errorMessage)
            where T : class
        {
            var result = GetJsonObjectFromAPI<T>(optimizationParameters,
                url,
                httpMethod,
                false,
                out errorMessage);

            return result;
        }

        public T GetJsonObjectFromAPI<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            HttpContent httpContent,
            out string errorMessage)
            where T : class
        {
            var result = GetJsonObjectFromAPI<T>(optimizationParameters,
                url,
                httpMethod,
                httpContent,
                false,
                out errorMessage);

            return result;
        }

        private T GetJsonObjectFromAPI<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            bool isString,
            out string errorMessage)
            where T : class
        {
            var result = GetJsonObjectFromAPI<T>(optimizationParameters,
                url,
                httpMethod,
                null,
                isString,
                out errorMessage);

            return result;
        }

        private static T CompleteAsyncRequest<T>(Func<Task<Tuple<T, string>>> request, out string errorMessage)
            where T : class
        {
            try
            {
                // The public API is synchronous. Start the asynchronous work away
                // from a UI/ASP.NET context that this caller must block.
                var response = Task.Run(request).GetAwaiter().GetResult();
                errorMessage = response.Item2;
                return response.Item1;
            }
            catch (Exception exception)
            {
                errorMessage = exception.Message;
                return default;
            }
        }

        private Task<Tuple<T, string>> GetJsonObjectFromAPIAsync<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            bool isString)
            where T : class
        {
            var result = GetJsonObjectFromAPIAsync<T>(optimizationParameters,
                url,
                httpMethod,
                null,
                isString);
            return result;
        }

        private async Task<Tuple<T, string>> GetJsonObjectFromAPIAsync<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            HttpContent httpContent,
            bool isString)
            where T : class
        {
            //out string errorMessage return this parameter in the tuple

            T result = default;
            var errorMessage = string.Empty;

            var parametersURI = optimizationParameters.Serialize(_mApiKey);
            var uri = new Uri($"{url}{parametersURI}");

            try
            {
                using (var httpClientHolder =
                    _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                {
                    switch (httpMethod)
                    {
                        case HttpMethodType.Get:
                        {
                            using (var response = await httpClientHolder.HttpClient.GetStreamAsync(uri.PathAndQuery).ConfigureAwait(false))
                            {
                                result = isString ? response.ReadString() as T : response.ReadObject<T>();
                            }

                            break;
                        }
                        case HttpMethodType.Post:
                        case HttpMethodType.Put:
                        case HttpMethodType.Delete:
                        {
                            var isPut = httpMethod == HttpMethodType.Put;
                            var isDelete = httpMethod == HttpMethodType.Delete;
                            HttpContent content = null;
                            if (httpContent != null)
                            {
                                content = httpContent;
                            }
                            else
                            {
                                var jsonString = R4MeUtils.SerializeObjectToJson(optimizationParameters);
                                content = new StringContent(jsonString);
                                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                            }

                            HttpResponseMessage response = null;

                            if (isPut)
                            {
                                response = await httpClientHolder.HttpClient.PutAsync(uri.PathAndQuery, content).ConfigureAwait(false);
                            }
                            else if (isDelete)
                            {
                                var request = new HttpRequestMessage
                                {
                                    Content = content,
                                    Method = HttpMethod.Delete,
                                    RequestUri = new Uri(uri.PathAndQuery, UriKind.Relative)
                                };
                                response = await httpClientHolder.HttpClient.SendAsync(request).ConfigureAwait(false);
                            }
                            else
                            {
                                //var request = new HttpRequestMessage();
                                response = await httpClientHolder.HttpClient.PostAsync(uri.PathAndQuery, content)
                                    .ConfigureAwait(false);
                            }

                            // Check if successful
                            //if (response.Content is StreamContent)
                            if (response.IsSuccessStatusCode && response.StatusCode == HttpStatusCode.OK ||
                                response.StatusCode == HttpStatusCode.RedirectMethod)
                            {
                                var streamTask = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);

                                result = isString ? streamTask.ReadString() as T : streamTask.ReadObject<T>();
                            }
                            else
                            {
                                using (var streamTask = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                                {
                                    ErrorResponse errorResponse = null;

                                    try
                                    {
                                        errorResponse = streamTask.ReadObject<ErrorResponse>();
                                    }
                                    catch (Exception)
                                    {
                                        if ((response?.ReasonPhrase ?? null) != null)
                                        {
                                            errorResponse = new ErrorResponse();
                                            errorResponse.Errors = new List<string> {response.ReasonPhrase};

                                            var requestContent = response.RequestMessage?.Content;
                                            var reqMessage = requestContent == null
                                                ? ""
                                                : await requestContent.ReadAsStringAsync().ConfigureAwait(false);

                                            if (reqMessage != "")
                                                errorResponse.Errors.Add(
                                                    $"Request content: {Environment.NewLine} {reqMessage}");
                                        }
                                        else
                                        {
                                            errorResponse = default;
                                        }
                                    }

                                    if (errorResponse != null && errorResponse.Errors != null &&
                                        errorResponse.Errors.Count > 0)
                                    {
                                        foreach (var error in errorResponse.Errors)
                                        {
                                            if (errorMessage.Length > 0)
                                                errorMessage += "; ";
                                            errorMessage += error;
                                        }
                                    }
                                    else
                                    {
                                        var responseStream = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                                        var responseString = responseStream;
                                        if (responseString != null)
                                            errorMessage = "Response: " + responseString;
                                    }
                                }

                                ;
                            }

                            response.Dispose();
                            break;
                        }
                    }
                }
            }
            catch (HttpListenerException e)
            {
                errorMessage = e.Message + " --- " + errorMessage;
                result = null;
            }
            catch (Exception e)
            {
                errorMessage = e is AggregateException ? e.InnerException.Message : e.Message;
                result = default;
            }

            return new Tuple<T, string>(result, errorMessage);
        }


        private T GetJsonObjectFromAPI<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            HttpContent httpContent,
            bool isString,
            out string errorMessage)
            where T : class
        {
            var response = Task.Run(() =>
            {
                var value = GetJsonObjectFromAPICore<T>(optimizationParameters, url, httpMethod,
                    httpContent, isString, out var error);
                return Tuple.Create(value, error);
            }).GetAwaiter().GetResult();
            errorMessage = response.Item2;
            return response.Item1;
        }

        private T GetJsonObjectFromAPICore<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            HttpContent httpContent,
            bool isString,
            out string errorMessage)
            where T : class
        {
            T result = default;
            errorMessage = string.Empty;

            // Get the parameters
            var hasApiKey = (optimizationParameters
                .GetType()
                .GetProperties()
                .Where(x => x.Name == "ApiKey" || x.Name == "api_key")
                .FirstOrDefault()
                ?.GetValue(optimizationParameters) ?? null) != null;
            var parametersURI = hasApiKey
                ? optimizationParameters.Serialize(string.Empty)
                : optimizationParameters.Serialize(_mApiKey);
            parametersURI = parametersURI.Replace("?&", "?");
            var uri = new Uri($"{url}{parametersURI}");

            try
            {
                using (var acquireHttpClientHolder =
                    _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                {
                    switch (httpMethod)
                    {
                        case HttpMethodType.Get:
                        {
                            var response = acquireHttpClientHolder.HttpClient.GetStreamAsync(uri.PathAndQuery);
                            response.Wait();

                            if (response.IsCompleted)
                            {
                                using (var stream = response.Result)
                                {
                                    result = isString ? stream.ReadString() as T : stream.ReadObject<T>();
                                }
                            }

                            break;
                        }
                        case HttpMethodType.Post:
                        case HttpMethodType.Put:
                        case HttpMethodType.Delete:
                        {
                            var isPut = httpMethod == HttpMethodType.Put;
                            var isDelete = httpMethod == HttpMethodType.Delete;
                            HttpContent content = null;
                            if (httpContent != null)
                            {
                                content = httpContent;
                            }
                            else
                            {
                                var jsonString = R4MeUtils.SerializeObjectToJson(optimizationParameters);
                                content = new StringContent(jsonString);
                                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                            }

                            Task<HttpResponseMessage> response = null;

                            if (isPut)
                            {
                                response = acquireHttpClientHolder.HttpClient.PutAsync(uri.PathAndQuery, content);
                            }
                            else if (isDelete)
                            {
                                var request = new HttpRequestMessage
                                {
                                    Content = content,
                                    Method = HttpMethod.Delete,
                                    RequestUri = new Uri(uri.PathAndQuery, UriKind.Relative)
                                };
                                response = acquireHttpClientHolder.HttpClient.SendAsync(request);
                            }
                            else
                            {
                                response = acquireHttpClientHolder.HttpClient.PostWithTimeoutAsync(
                                    uri.PathAndQuery, content);
                            }

                            // Wait for response
                            response.Wait();

                            // Check if successful
                            if (response.IsCompleted &&
                                response.Result.IsSuccessStatusCode &&
                                response.Result.StatusCode == HttpStatusCode.OK)
                            {
                                //var streamTask = ((StreamContent)response.Result.Content).ReadAsStreamAsync();
                                var streamTask = response.Result.Content.ReadAsStreamAsync();
                                streamTask.Wait();

                                if (streamTask.IsCompleted)
                                {
                                    if (isString)
                                    {
                                        result = streamTask.Result.ReadString() as T;
                                    }
                                    else
                                    {
                                        result = _parseWithNewtonJson
                                            ? streamTask.Result.ReadObjectNew<T>()
                                            : streamTask.Result.ReadObject<T>();

                                        _parseWithNewtonJson = false;
                                    }
                                }
                            }
                            else
                            {
                                ErrorResponse errorResponse = null;

                                try
                                {
                                    var streamTask = response.Result.Content.ReadAsStreamAsync();
                                    streamTask.Wait();

                                    errorResponse = streamTask.Result.ReadObject<ErrorResponse>();
                                }
                                catch (Exception) // If cannot read ErrorResponse from the stream, try another way
                                {
                                    if ((response?.Result?.ReasonPhrase ?? null) != null)
                                    {
                                        errorResponse = new ErrorResponse();
                                        errorResponse.Errors = new List<string> {response.Result.ReasonPhrase};

                                        var reqMessage = response?.Result?.RequestMessage?.Content?.ReadAsStringAsync()
                                            .Result ?? "";

                                        if (reqMessage != "")
                                            errorResponse.Errors.Add(
                                                $"Request content: {Environment.NewLine} {reqMessage}");
                                    }
                                    else
                                    {
                                        errorResponse = default;
                                    }
                                }

                                if (errorResponse != null && errorResponse.Errors != null &&
                                    errorResponse.Errors.Count > 0)
                                {
                                    foreach (var error in errorResponse.Errors)
                                    {
                                        if (errorMessage.Length > 0)
                                            errorMessage += "; ";
                                        errorMessage += error;
                                    }
                                }
                                else
                                {
                                    var responseStream = response.Result.Content.ReadAsStringAsync();
                                    responseStream.Wait();
                                    var responseString = responseStream.Result;
                                    if (responseString != null)
                                        errorMessage = "Response: " + responseString;
                                }
                            }

                            break;
                        }
                    }
                }
            }
            catch (HttpListenerException e)
            {
                errorMessage = e.Message + " --- " + errorMessage;
                result = null;
            }
            catch (Exception e)
            {
                errorMessage = e is AggregateException ? e.InnerException.Message : e.Message;
                result = default;
            }

            return result;
        }

        #endregion

        #endregion
    }
}
