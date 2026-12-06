using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.DataTypes.V5.TelematicsPlatform;
using Route4MeSDK.QueryTypes;
using Route4MeSDK.QueryTypes.V5;
using Route4MeSDKLibrary;
using AddressBookParameters = Route4MeSDK.QueryTypes.V5.AddressBookParameters;
using OptimizationParameters = Route4MeSDK.QueryTypes.V5.OptimizationParameters;
using RouteParametersQuery = Route4MeSDK.QueryTypes.V5.RouteParametersQuery;
using VehicleParameters = Route4MeSDK.QueryTypes.V5.VehicleParameters;

namespace Route4MeSDK
{
    /// <summary>
    ///     This class encapsulates the Route4Me REST API 5
    ///     1. Create an instance of Route4MeManager with the api_key
    ///     1. Shortcut methods: Use shortcuts methods (for example Route4MeManager.GetOptimization()) to access the most
    ///     popular functionality.
    ///     See examples Route4MeExamples.GetOptimization(), Route4MeExamples.SingleDriverRoundTrip()
    ///     2. Generic methods: Use generic methods (for example Route4MeManager.GetJsonObjectFromAPI() or
    ///     Route4MeManager.GetStringResponseFromAPI())
    ///     to access any availaible functionality.
    ///     See examples Route4MeExamples.GenericExample(), Route4MeExamples.SingleDriverRoundTripGeneric()
    /// </summary>
    public sealed class Route4MeManagerV5
    {
        #region Constructors

        public Route4MeManagerV5(string apiKey)
            : this(apiKey, HttpClientHolderManager.AcquireHttpClientHolder)
        {
        }

        internal Route4MeManagerV5(string apiKey, Func<string, HttpClientHolder> acquireHttpClientHolder)
            : this(apiKey, acquireHttpClientHolder, null)
        {
        }

        internal Route4MeManagerV5(string apiKey, Func<string, HttpClientHolder> acquireHttpClientHolder,
            HttpClient addressBookJobStatusClient, HttpClient routeExportClient = null,
            HttpClient automaticTerritoriesCreateClient = null)
        {
            _mApiKey = apiKey;
            _acquireHttpClientHolder = acquireHttpClientHolder ?? throw new ArgumentNullException(nameof(acquireHttpClientHolder));
            _jobTrackerReadClient = addressBookJobStatusClient;
            _routeExportClient = routeExportClient;
            _automaticTerritoriesCreateClient = automaticTerritoriesCreateClient;
        }

        #endregion

        #region Fields

        private readonly string _mApiKey;
        private readonly Func<string, HttpClientHolder> _acquireHttpClientHolder;
        private readonly HttpClient _jobTrackerReadClient;
        private readonly HttpClient _routeExportClient;
        private readonly HttpClient _automaticTerritoriesCreateClient;

        private static readonly Lazy<HttpClient> JobTrackerReadClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(
                new Uri(R4MEInfrastructureSettingsV5.MainHost).GetLeftPart(UriPartial.Authority),
                allowAutoRedirect: false));

        private static readonly Lazy<HttpClient> RouteExportClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(
                new Uri(R4MEInfrastructureSettingsV5.MainHost).GetLeftPart(UriPartial.Authority),
                allowAutoRedirect: false, useCookies: false));

        private static readonly Lazy<HttpClient> AutomaticTerritoriesCreateClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(
                new Uri(R4MEInfrastructureSettingsV5.MainHost).GetLeftPart(UriPartial.Authority),
                allowAutoRedirect: false, useCookies: false));

        #endregion

        #region Address Book Contacts

        /// <summary>
        /// The request parameter for the address book contacts removing process.
        /// </summary>
        //[DataContract]
        //      private sealed class RemoveAddressBookContactsRequest : QueryTypes.GenericParameters
        //      {
        //          /// <value>The array of the address IDs</value>
        //	[DataMember(Name = "address_ids", EmitDefaultValue = false)]
        //          public string[] AddressIds { get; set; }
        //      }

        /// <summary>
        ///     Remove the address book contacts.
        /// </summary>
        /// <param name="addressIds">The array of the address IDs</param>
        /// <param name="errorString">out: Error as string</param>
        /// <returns>If true the contacts were removed successfully</returns>
        public bool RemoveAddressBookContacts(int[] contactIDs, out ResultResponse resultResponse)
        {
            var request = new AddressBookContactsRequest
            {
                AddressIds = contactIDs
            };

            var response = GetJsonObjectFromAPI<StatusResponse>(request,
                R4MEInfrastructureSettingsV5.ContactsDeleteMultiple,
                HttpMethodType.Delete,
                out resultResponse);

            return resultResponse == null ? true : false;
        }

        /// <summary>
        ///     Returns address book contacts
        /// </summary>
        /// <param name="addressBookParameters">
        ///     An AddressParameters type object as the input parameters containg the parameters:
        ///     Offset, Limit
        /// </param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>An AddressBookContactsResponse type object</returns>
        public AddressBookContactsResponse GetAddressBookContacts(AddressBookParameters addressBookParameters,
            out ResultResponse resultResponse)
        {
            var response = GetJsonObjectFromAPI<AddressBookContactsResponse>(addressBookParameters,
                R4MEInfrastructureSettingsV5.ContactsGetAll,
                HttpMethodType.Get,
                out resultResponse);

            return response;
        }

        /// <summary>Searches address book contacts using JSON filters, field selection and sorting.</summary>
        /// <param name="parameters">Optional body settings; null sends an empty object and uses server defaults.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The matching contact JSON rows, total and field names, without pagination metadata.</returns>
        public AddressBookContactsSearchResponse GetAddressBookContactsByBody(AddressBookSearchRequest parameters,
            out ResultResponse resultResponse)
        {
            var body = new JObject();
            if (parameters != null)
            {
                if (parameters.Query != null) body["query"] = parameters.Query;
                if (parameters.Fields != null) body["fields"] = JArray.FromObject(parameters.Fields);
                if (parameters.Filter != null) body["filter"] = parameters.Filter.DeepClone();
                if (parameters.OrderBy != null) body["order_by"] = JArray.FromObject(parameters.OrderBy);
                if (parameters.Limit.HasValue) body["limit"] = parameters.Limit.Value;
                if (parameters.Offset.HasValue) body["offset"] = parameters.Offset.Value;
            }

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.ContactsGetAll,
                    HttpMethodType.Post, content, true, out resultResponse);
            }
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<AddressBookContactsSearchResponse>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Lists V5 address book locations using a JSON search and pagination request.</summary>
        /// <param name="parameters">Optional filters, ordering, grouping, selected fields and page settings.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The location rows and the total matching item count.</returns>
        public AddressBookLocationListResponse ListAddressBookLocations(AddressBookLocationListRequest parameters,
            out ResultResponse resultResponse)
        {
            var body = new JObject();
            if (parameters != null)
            {
                if (parameters.Filters != null) body["filters"] = parameters.Filters.DeepClone();
                if (parameters.OrderBy != null) body["order_by"] = JArray.FromObject(parameters.OrderBy);
                if (parameters.Page.HasValue) body["page"] = parameters.Page.Value;
                if (parameters.PerPage.HasValue) body["per_page"] = parameters.PerPage.Value;
                if (parameters.GroupBy != null) body["group_by"] = parameters.GroupBy;
                if (parameters.SelectedFields != null) body["selected_fields"] = JArray.FromObject(parameters.SelectedFields);
            }

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.AddressBookLocationsList,
                    HttpMethodType.Post, content, true, out resultResponse);
            }
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<AddressBookLocationListResponse>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Gets metadata for the columns that can be included in a V5 location export.</summary>
        /// <param name="request">Optional location filters and selection fields. Null sends an empty filters object.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The complete column metadata object or array, or null on failure or an absent response.</returns>
        public JToken GetLocationsExportColumns(JObject request, out ResultResponse resultResponse)
        {
            var body = request ?? new JObject { ["filters"] = new JObject() };
            var response = Task.Run(() => ReadAddressBookLocationJsonAsync(body,
                R4MEInfrastructureSettingsV5.AddressBookLocationExportColumns, "Location export columns", allowArray: true))
                .GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        /// <summary>Reads the heatmap for V5 address-book locations.</summary>
        /// <param name="request">Optional location filters and a top-level zoom from 0 through 22.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The complete heatmap with its data rows and field names, or null on failure or an absent response.</returns>
        public JObject GetLocationsHeatmap(JObject request, out ResultResponse resultResponse)
        {
            var response = Task.Run(() => ReadAddressBookLocationJsonAsync(request ?? new JObject(),
                R4MEInfrastructureSettingsV5.AddressBookLocationHeatmap, "Location heatmap", allowArray: false))
                .GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return (JObject)response.Item1;
        }

        private async Task<Tuple<JToken, ResultResponse>> ReadAddressBookLocationJsonAsync(JObject body,
            string endpoint, string operation, bool allowArray)
        {
            var requestName = operation + " request";
            try
            {
                var query = string.IsNullOrEmpty(_mApiKey) ? string.Empty : "?api_key=" + Uri.EscapeDataString(_mApiKey);
                var uri = new Uri(endpoint + query);
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, content)
                    .ConfigureAwait(false))
                {
                    if (response.StatusCode != HttpStatusCode.OK)
                    {
                        var code = (int)response.StatusCode;
                        var error = BuildErrorResponse(new HttpRequestException(requestName + " failed (HTTP " +
                            code.ToString(CultureInfo.InvariantCulture) + ")."));
                        error.Code = code;
                        return Tuple.Create<JToken, ResultResponse>(null, error);
                    }

                    var json = response.Content == null ? null :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(json)) return Tuple.Create<JToken, ResultResponse>(null, null);

                    var result = JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                    if (result == null || result.Type == JTokenType.Null)
                        return Tuple.Create<JToken, ResultResponse>(null, null);
                    if (result is JObject || (allowArray && result is JArray))
                        return Tuple.Create(result, (ResultResponse)null);

                    throw new JsonSerializationException();
                }
            }
            catch (JsonException)
            {
                var expected = allowArray ? "a JSON object or array." : "a JSON object.";
                return Tuple.Create<JToken, ResultResponse>(null,
                    BuildErrorResponse(new JsonSerializationException(operation + " response was not " + expected)));
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JToken, ResultResponse>(null,
                    BuildErrorResponse(new TimeoutException(requestName + " was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<JToken, ResultResponse>(null,
                    BuildErrorResponse(new HttpRequestException(requestName + " failed.")));
            }
        }

        /// <summary>Returns the field definitions available for address book addresses.</summary>
        /// <param name="resultResponse">The error response when the request fails.</param>
        public AddressBookCustomFieldsResponse GetAddressBookCustomFields(out ResultResponse resultResponse)
        {
            return GetJsonObjectFromAPI<AddressBookCustomFieldsResponse>(new GenericParameters(),
                R4MEInfrastructureSettingsV5.ContactsGetCustomFields, HttpMethodType.Get, out resultResponse);
        }

        /// <summary>
        ///     Get an address book contact by ID
        /// </summary>
        /// <param name="contactId">contact ID</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>An AddressBookContact type object</returns>
        public AddressBookContact GetAddressBookContactById(int contactId, out ResultResponse resultResponse)
        {
            var gparams = new GenericParameters();
            gparams.ParametersCollection.Add("address_id", contactId.ToString());

            var response = GetJsonObjectFromAPI<AddressBookContact>(gparams,
                R4MEInfrastructureSettingsV5.ContactsFind,
                HttpMethodType.Get,
                out resultResponse);

            return response;
        }

        /// <summary>Updates one V5 address book contact using the documented full write payload.</summary>
        /// <param name="addressId">The contact ID used in the request path.</param>
        /// <param name="contact">Contact JSON containing address_1, cached_lat and cached_lng plus any optional fields.</param>
        /// <param name="resultResponse">The error response when required fields are absent, the request fails or JSON is invalid.</param>
        /// <returns>The complete updated contact JSON object, including additional response fields.</returns>
        public JObject UpdateAddressBookContactById(long addressId, JObject contact, out ResultResponse resultResponse)
        {
            if (contact == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(contact)));
                return null;
            }

            foreach (var requiredField in new[] { "address_1", "cached_lat", "cached_lng" })
            {
                if (contact.Property(requiredField) == null)
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "The contact payload must include " + requiredField + ".", nameof(contact)));
                    return null;
                }
            }

            var body = (JObject)contact.DeepClone();
            var endpoint = R4MEInfrastructureSettingsV5.ContactsUpdateById.Replace("{address_id}",
                addressId.ToString(CultureInfo.InvariantCulture));
            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint,
                    HttpMethodType.Put, content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>
        ///     Retrieves address book contacts that are eligible as depots.
        /// </summary>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The depot contact JSON rows, including fields not represented by the contact model.</returns>
        public JObject[] GetDepotsFromAddressBook(out ResultResponse resultResponse)
        {
            var json = GetStringResponseFromAPI(new GenericParameters(),
                R4MEInfrastructureSettingsV5.ContactsGetDepots,
                HttpMethodType.Get,
                out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Lists V5 address book groups with their complete filter rule objects.</summary>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The group results envelope, or null when the request fails.</returns>
        public AddressBookGroupsResponse GetAddressBookGroups(out ResultResponse resultResponse)
        {
            var json = GetStringResponseFromAPI(new GenericParameters(),
                R4MEInfrastructureSettingsV5.AddressBookGroups, HttpMethodType.Get, out resultResponse);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<AddressBookGroupsResponse>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Filters address book contacts using complete address book group rules.</summary>
        /// <param name="parameters">Required rules plus optional display, bounding box, fields, sorting and limits.</param>
        /// <param name="resultResponse">The error response when validation, the request or response parsing fails.</param>
        /// <returns>The matching contact JSON rows, total and field names.</returns>
        public AddressBookContactsSearchResponse GetAddressBookContactsByGroupRules(AddressBookGroupFilterRequest parameters,
            out ResultResponse resultResponse)
        {
            if (parameters == null || parameters.Rules == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentException("An address book group rules object is required.", nameof(parameters)));
                return null;
            }

            var request = new GenericParameters();
            if (parameters.Display != null) request.ParametersCollection.Add("display", parameters.Display);

            var body = new JObject { ["rules"] = parameters.Rules.DeepClone() };
            if (parameters.BoundingBox != null) body["bounding_box"] = parameters.BoundingBox.DeepClone();
            if (parameters.Fields != null) body["fields"] = JArray.FromObject(parameters.Fields);
            if (parameters.OrderBy != null) body["order_by"] = parameters.OrderBy.DeepClone();
            if (parameters.Limit.HasValue) body["limit"] = parameters.Limit.Value;
            if (parameters.Offset.HasValue) body["offset"] = parameters.Offset.Value;

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(request, R4MEInfrastructureSettingsV5.AddressBookGroupsFilterAll,
                    HttpMethodType.Post, content, true, out resultResponse);
            }
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<AddressBookContactsSearchResponse>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>
        ///     The request parameter for the address book contacts removing process.
        /// </summary>
        [DataContract]
        public sealed class AddressBookContactsRequest : GenericParameters
        {
            /// The array of the address IDs
            [DataMember(Name = "address_ids", EmitDefaultValue = false)]
            public int[] AddressIds { get; set; }
        }

        /// <summary>
        ///     Get address book contacts by sending an array of address IDs.
        /// </summary>
        /// <param name="contactIDs">An array of address IDs</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>An AddressBookContactsResponse type object</returns>
        public AddressBookContactsResponse GetAddressBookContactsByIds(int[] contactIDs,
            out ResultResponse resultResponse)
        {
            var request = new AddressBookContactsRequest
            {
                AddressIds = contactIDs
            };

            var response = GetJsonObjectFromAPI<AddressBookContactsResponse>(request,
                R4MEInfrastructureSettingsV5.ContactsFind,
                HttpMethodType.Post,
                out resultResponse);

            return response;
        }

        /// <summary>Finds address book contacts by ID while retaining the complete JSON response.</summary>
        /// <param name="contactIds">Numeric contact IDs in the requested order. Null omits the optional field; an empty array remains empty.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The complete response object, including mixed schedule blacklist dates and ranges.</returns>
        public JObject GetAddressBookContactsByIdsRaw(long[] contactIds, out ResultResponse resultResponse)
        {
            var body = new JObject();
            if (contactIds != null) body["address_ids"] = new JArray(contactIds);
            var request = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                request.ParametersCollection.Add("api_key", _mApiKey);

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(request, R4MEInfrastructureSettingsV5.ContactsFind,
                    HttpMethodType.Post, content, true, out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>
        ///     Add an address book contact to database.
        /// </summary>
        /// <param name="contactParams">The contact parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Created address book contact</returns>
        public AddressBookContact AddAddressBookContact(AddressBookContact contactParams,
            out ResultResponse resultResponse)
        {
            contactParams.PrepareForSerialization();

            return GetJsonObjectFromAPI<AddressBookContact>(contactParams,
                R4MEInfrastructureSettingsV5.ContactsAddNew,
                HttpMethodType.Post,
                false,
                out resultResponse,
                parseWithNewtonJson: true);
        }

        /// <summary>
        ///     Retrieves a page of address book contacts, retaining each result as a JSON object.
        /// </summary>
        /// <param name="parameters">Optional filters and pagination settings; null uses the server defaults.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The page metadata and unmodified JSON row values.</returns>
        public AddressBookContactsPage GetAddressBookContactsPaginated(AddressBookPaginationParameters parameters,
            out ResultResponse resultResponse)
        {
            resultResponse = null;
            var request = new GenericParameters();
            if (parameters != null)
            {
                if ((parameters.Fields != null && Array.IndexOf(parameters.Fields, null) >= 0) ||
                    (parameters.DisplayList != null && Array.IndexOf(parameters.DisplayList, null) >= 0))
                {
                    resultResponse = BuildErrorResponse(new ArgumentException("Fields and DisplayList cannot contain null entries."));
                    return null;
                }

                if (parameters.Page.HasValue)
                    request.ParametersCollection.Add("page", parameters.Page.Value.ToString(CultureInfo.InvariantCulture));
                if (parameters.PerPage.HasValue)
                    request.ParametersCollection.Add("per_page", parameters.PerPage.Value.ToString(CultureInfo.InvariantCulture));
                if (parameters.Display != null) request.ParametersCollection.Add("display", parameters.Display);
                if (parameters.Query != null) request.ParametersCollection.Add("query", parameters.Query);

                // OpenAPI query arrays use form/explode: retain separate, escaped entries for every value.
                if (parameters.Fields != null)
                    foreach (var field in parameters.Fields) request.ParametersCollection.Add("fields", field);
                if (parameters.DisplayList != null)
                    foreach (var display in parameters.DisplayList) request.ParametersCollection.Add("display_list", display);
            }

            var json = GetJsonObjectFromAPI<string>(request, R4MEInfrastructureSettingsV5.ContactsGetAllPaginated,
                HttpMethodType.Get, true, out resultResponse);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<AddressBookContactsPage>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Retrieves a page of address book contacts using JSON filters, field selection and sorting.</summary>
        /// <param name="parameters">Optional body settings; null sends an empty object and uses server defaults.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The page metadata and contact JSON row values.</returns>
        public AddressBookContactsPage GetAddressBookContactsPaginatedByBody(AddressBookPaginationRequest parameters,
            out ResultResponse resultResponse)
        {
            var body = new JObject();
            if (parameters != null)
            {
                if (parameters.Query != null) body["query"] = parameters.Query;
                if (parameters.Fields != null) body["fields"] = JArray.FromObject(parameters.Fields);
                if (parameters.Filter != null) body["filter"] = parameters.Filter.DeepClone();
                if (parameters.OrderBy != null) body["order_by"] = JArray.FromObject(parameters.OrderBy);
                if (parameters.Page.HasValue) body["page"] = parameters.Page.Value;
                if (parameters.PerPage.HasValue) body["per_page"] = parameters.PerPage.Value;
            }

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(),
                    R4MEInfrastructureSettingsV5.ContactsGetAllPaginated,
                    HttpMethodType.Post, content, true, out resultResponse);
            }
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<AddressBookContactsPage>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Retrieves address book clusters using query-string filters.</summary>
        /// <param name="parameters">Optional query filters; null uses the server defaults.</param>
        /// <param name="resultResponse">The error response when validation or the request fails.</param>
        /// <returns>The clusters and total reported by the API.</returns>
        public AddressBookClustersResponse GetAddressBookClusters(AddressBookClusterParameters parameters,
            out ResultResponse resultResponse)
        {
            var request = new GenericParameters();
            if (parameters != null)
            {
                if (parameters.DisplayList != null && Array.IndexOf(parameters.DisplayList, null) >= 0)
                {
                    resultResponse = BuildErrorResponse(new ArgumentException("DisplayList cannot contain null entries."));
                    return null;
                }

                if (parameters.Display != null) request.ParametersCollection.Add("display", parameters.Display);
                if (parameters.Query != null) request.ParametersCollection.Add("query", parameters.Query);
                if (parameters.DisplayList != null)
                    foreach (var display in parameters.DisplayList) request.ParametersCollection.Add("display_list", display);
            }

            return GetJsonObjectFromAPI<AddressBookClustersResponse>(request,
                R4MEInfrastructureSettingsV5.ContactsGetClusters, HttpMethodType.Get,
                false, out resultResponse, parseWithNewtonJson: true);
        }

        /// <summary>Retrieves address book clusters using a JSON body with geographic and other filters.</summary>
        /// <param name="parameters">Optional clustering settings and filters; null sends an empty object.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The clusters and total reported by the API.</returns>
        public AddressBookClustersResponse GetAddressBookClustersByBody(AddressBookClusterRequest parameters,
            out ResultResponse resultResponse)
        {
            var body = new JObject();
            if (parameters != null)
            {
                if (parameters.Query != null) body["query"] = parameters.Query;
                if (parameters.Precision.HasValue)
                    body["clustering"] = new JObject { ["precision"] = parameters.Precision.Value };
                if (parameters.Filter != null) body["filter"] = parameters.Filter.DeepClone();
            }

            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                return GetJsonObjectFromAPI<AddressBookClustersResponse>(new GenericParameters(),
                    R4MEInfrastructureSettingsV5.ContactsGetClusters, HttpMethodType.Post,
                    content, false, out resultResponse, parseWithNewtonJson: true);
            }
        }

        /// <summary>
        ///     The request parameter for the multiple address book contacts creating process.
        /// </summary>
        [DataContract]
        public sealed class BatchCreatingAddressBookContactsRequest : GenericParameters
        {
            /// The array of the address IDs
            [DataMember(Name = "data", EmitDefaultValue = false)]
            public AddressBookContact[] Data { get; set; }
        }

        /// <summary>
        ///     Add multiple address book contacts to database.
        /// </summary>
        /// <param name="contactParams">The data with multiple contacts parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Status response (TO DO: expected result with created multiple contacts)</returns>
        public StatusResponse BatchCreateAdressBookContacts(BatchCreatingAddressBookContactsRequest contactParams,
            string[] mandatoryNullableFields,
            out ResultResponse resultResponse)
        {
            contactParams.PrepareForSerialization();

            return GetJsonObjectFromAPI<StatusResponse>(contactParams,
                R4MEInfrastructureSettingsV5.ContactsAddMultiple,
                HttpMethodType.Post,
                false,
                out resultResponse,
                mandatoryFields: mandatoryNullableFields);
        }

        #endregion

        #region Address Book Job Result

        /// <summary>Reads the status of an asynchronous address-book job and preserves its result redirect.</summary>
        /// <param name="jobId">The job ID returned by the address-book operation.</param>
        /// <param name="resultResponse">The error response when validation or the request fails.</param>
        /// <returns>The HTTP status, response body and any running-time or result-location header.</returns>
        public AddressBookJobStatusResponse GetAddressBookJobStatus(string jobId, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(jobId) || jobId == "." || jobId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "An address book job ID other than a dot segment is required.", nameof(jobId)));
                return null;
            }

            var result = Task.Run(() => GetAddressBookJobStatusAsync(jobId)).GetAwaiter().GetResult();
            resultResponse = result.Item2;
            return result.Item1;
        }

        private async Task<Tuple<AddressBookJobStatusResponse, ResultResponse>> GetAddressBookJobStatusAsync(string jobId)
        {
            try
            {
                var endpoint = R4MEInfrastructureSettingsV5.ContactsGetAsyncJobStatus.Replace("{job_id}",
                    Uri.EscapeDataString(jobId));
                var query = string.IsNullOrEmpty(_mApiKey) ? string.Empty : "?api_key=" + Uri.EscapeDataString(_mApiKey);
                var uri = new Uri(endpoint + query);
                var client = _jobTrackerReadClient ?? JobTrackerReadClient.Value;

                using (var response = await client.GetAsync(uri.PathAndQuery).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.SeeOther)
                    {
                        var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                        return Tuple.Create<AddressBookJobStatusResponse, ResultResponse>(null,
                            BuildErrorResponse(new HttpRequestException(
                                "Address book job status request failed (HTTP " + status + ").")));
                    }

                    var body = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var location = response.Headers.Location?.OriginalString ??
                        ReadJobTrackerHeader(response.Headers, "Location");
                    var runningTime = ReadJobTrackerHeader(response.Headers, "X-R4M-Async-Job-Running-Time");
                    return Tuple.Create<AddressBookJobStatusResponse, ResultResponse>(
                        new AddressBookJobStatusResponse(response.StatusCode, location, runningTime, body), null);
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<AddressBookJobStatusResponse, ResultResponse>(null,
                    BuildErrorResponse(new TimeoutException("Address book job status request was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<AddressBookJobStatusResponse, ResultResponse>(null,
                    BuildErrorResponse(new HttpRequestException("Address book job status request failed.")));
            }
        }

        private static string ReadJobTrackerHeader(HttpResponseHeaders headers, string name)
        {
            if (headers.TryGetValues(name, out var values))
                foreach (var value in values)
                    return value;
            return null;
        }

        /// <summary>Reads the result of an asynchronous address-book job.</summary>
        /// <param name="jobId">The opaque job ID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the ID, request or JSON is invalid.</param>
        /// <returns>The complete job-result object without inferring a status from an empty response.</returns>
        public JObject GetAddressBookJobResult(string jobId, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(jobId) || jobId == "." || jobId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A job ID other than a dot segment is required.", nameof(jobId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.ContactsGetAsyncJobResult
                .Replace("{job_id}", Uri.EscapeDataString(jobId));
            var json = GetStringResponseFromAPI(new GenericParameters(), endpoint, HttpMethodType.Get,
                out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Automatic Territories Job Reads

        /// <summary>Reads one automatic-territories job status response without following redirects.</summary>
        /// <param name="jobId">The job ID returned when the job was submitted.</param>
        /// <param name="resultResponse">The error response when validation or the request fails.</param>
        /// <returns>The HTTP status, any Location header, and the complete response body.</returns>
        public AutomaticTerritoriesJobStatusResponse GetAutomaticTerritoriesJobStatus(string jobId,
            out ResultResponse resultResponse)
        {
            return ReadAutomaticTerritoriesJob(jobId, true, out resultResponse);
        }

        /// <summary>Reads the complete JSON result of an automatic-territories job.</summary>
        /// <param name="jobId">The job ID returned when the job was submitted.</param>
        /// <param name="resultResponse">The error response when validation or the request fails.</param>
        /// <returns>The result JSON text, or null on failure. HTTP 409 is reported as an error.</returns>
        public string GetAutomaticTerritoriesJobResult(string jobId, out ResultResponse resultResponse)
        {
            return ReadAutomaticTerritoriesJob(jobId, false, out resultResponse)?.RawBody;
        }

        private AutomaticTerritoriesJobStatusResponse ReadAutomaticTerritoriesJob(string jobId, bool readStatus,
            out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(jobId) || jobId == "." || jobId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "An automatic territories job ID other than a dot segment is required.", nameof(jobId)));
                return null;
            }

            var reply = Task.Run(() => ReadAutomaticTerritoriesJobAsync(jobId, readStatus)).GetAwaiter().GetResult();
            resultResponse = reply.Item2;
            return reply.Item1;
        }

        private async Task<Tuple<AutomaticTerritoriesJobStatusResponse, ResultResponse>>
            ReadAutomaticTerritoriesJobAsync(string jobId, bool readStatus)
        {
            var operation = readStatus ? "status" : "result";
            var requestName = "Automatic territories job " + operation + " request";
            try
            {
                var endpoint = R4MEInfrastructureSettingsV5.AutomaticTerritories + "/job-tracker/" +
                    operation + "/" + Uri.EscapeDataString(jobId);
                var query = string.IsNullOrEmpty(_mApiKey) ? string.Empty : "?api_key=" + Uri.EscapeDataString(_mApiKey);
                var uri = new Uri(endpoint + query);
                var client = _jobTrackerReadClient ?? JobTrackerReadClient.Value;

                using (var response = await client.GetAsync(uri.PathAndQuery).ConfigureAwait(false))
                {
                    var code = response.StatusCode;
                    var resultRedirect = readStatus && code == HttpStatusCode.SeeOther;
                    if (code != HttpStatusCode.OK && !resultRedirect)
                    {
                        var statusCode = ((int)code).ToString(CultureInfo.InvariantCulture);
                        return Tuple.Create<AutomaticTerritoriesJobStatusResponse, ResultResponse>(null,
                            BuildErrorResponse(new HttpRequestException(
                                requestName + " failed (HTTP " + statusCode + ").")));
                    }

                    var body = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var location = response.Headers.Location?.OriginalString ??
                        ReadJobTrackerHeader(response.Headers, "Location");
                    var status = resultRedirect ? null : ReadAutomaticTerritoriesJobJson(body, readStatus);
                    return Tuple.Create<AutomaticTerritoriesJobStatusResponse, ResultResponse>(
                        new AutomaticTerritoriesJobStatusResponse(code, location, status, body), null);
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<AutomaticTerritoriesJobStatusResponse, ResultResponse>(null,
                    BuildErrorResponse(new JsonSerializationException(
                        "Automatic territories job " + operation + " response was not valid JSON.")));
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<AutomaticTerritoriesJobStatusResponse, ResultResponse>(null,
                    BuildErrorResponse(new TimeoutException(requestName + " was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<AutomaticTerritoriesJobStatusResponse, ResultResponse>(null,
                    BuildErrorResponse(new HttpRequestException(requestName + " failed.")));
            }
        }

        private static string ReadAutomaticTerritoriesJobJson(string body, bool readStatus)
        {
            if (string.IsNullOrWhiteSpace(body)) throw new JsonSerializationException("Missing response JSON.");

            var settings = new JsonSerializerSettings { DateParseHandling = DateParseHandling.None };
            if (!readStatus)
            {
                JsonConvert.DeserializeObject<JToken>(body, settings);
                return null;
            }

            var status = JsonConvert.DeserializeObject<JObject>(body, settings)?["status"];
            if (status == null || status.Type == JTokenType.Null) return null;
            if (status.Type != JTokenType.String) throw new JsonSerializationException("Expected a status string.");
            return status.Value<string>();
        }

        #endregion

        #region Address Book Batch Update

        /// <summary>Applies the supplied field changes to the specified address book contacts.</summary>
        /// <param name="addressIds">Target contact IDs. These determine address_ids even if changes contains that property.</param>
        /// <param name="changes">Fields to update at the top level; null sends only the IDs. Explicit JSON nulls are retained.</param>
        /// <param name="resultResponse">The error response when validation, the request or response parsing fails.</param>
        /// <returns>The updated contact JSON rows in the API's results envelope.</returns>
        public AddressBookBatchUpdateResponse UpdateAddressBookContactsByIds(long[] addressIds, JObject changes,
            out ResultResponse resultResponse)
        {
            if (addressIds == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(addressIds)));
                return null;
            }

            var body = changes == null ? new JObject() : (JObject)changes.DeepClone();
            body["address_ids"] = new JArray(addressIds);

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.ContactsUpdateMultiple,
                    HttpMethodType.Put, content, true, out resultResponse);
            }
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<AddressBookBatchUpdateResponse>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Address Book Queued Requests

        /// <summary>Sends the general V5 address-book export request with the supplied options.</summary>
        /// <param name="addressIds">The IDs to send, or null to omit the IDs property.</param>
        /// <param name="filename">The filename to send, or null to omit the filename property.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The actual HTTP status, original Location header and raw body.</returns>
        public AddressBookExportResponse ExportAddressBookContacts(long[] addressIds, string filename,
            out ResultResponse resultResponse)
        {
            var options = new JObject();
            if (addressIds != null)
                options.Add("ids", new JArray(addressIds));
            if (filename != null)
                options.Add("filename", filename);

            return QueueAddressBookExport(options.ToString(Formatting.None),
                R4MEInfrastructureSettingsV5.ContactsExport, out resultResponse);
        }

        /// <summary>Queues an export of the specified address book contact IDs.</summary>
        /// <param name="addressIds">A nonempty array of contact IDs. Values, order and duplicates are retained.</param>
        /// <param name="resultResponse">The error response when the input or request fails.</param>
        /// <returns>The actual HTTP status, original Location header and raw body.
        /// HTTP 202 acknowledges queuing only. The method does not request that acknowledgment's Location.</returns>
        public AddressBookExportResponse ExportAddressBookContactsByIds(long[] addressIds,
            out ResultResponse resultResponse)
        {
            if (addressIds == null || addressIds.Length == 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A nonempty array of address IDs is required.", nameof(addressIds)));
                return null;
            }

            return ExportAddressBookContacts(addressIds, null, out resultResponse);
        }

        /// <summary>Queues an export of the specified address book contact IDs using an explicit filename.</summary>
        /// <param name="addressIds">A nonempty array of contact IDs. Values, order and duplicates are retained.</param>
        /// <param name="filename">The non-null filename, sent in the JSON body without trimming or adding an extension.</param>
        /// <param name="resultResponse">The error response when the input or request fails.</param>
        /// <returns>The actual HTTP status, original Location header and raw body.
        /// HTTP 202 acknowledges queuing only. The method does not request that acknowledgment's Location.</returns>
        public AddressBookExportResponse ExportAddressBookContactsByIds(long[] addressIds, string filename,
            out ResultResponse resultResponse)
        {
            if (addressIds == null || addressIds.Length == 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A nonempty array of address IDs is required.", nameof(addressIds)));
                return null;
            }
            if (filename == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(filename)));
                return null;
            }

            return ExportAddressBookContacts(addressIds, filename, out resultResponse);
        }

        /// <summary>Queues an address book export for contacts matching selected areas.</summary>
        /// <param name="filter">The filter object, including a nonempty selected_areas array.</param>
        /// <param name="resultResponse">The error response when the input or request fails.</param>
        /// <returns>The HTTP acknowledgment. An HTTP 202 response retains the original status-checker location.</returns>
        public AddressBookExportResponse ExportAddressBookContactsByAreas(JObject filter,
            out ResultResponse resultResponse)
        {
            if (!ValidateAddressBookSelectedAreas(filter, out resultResponse)) return null;

            var body = new JObject { ["filter"] = filter.DeepClone() }.ToString(Formatting.None);
            return QueueAddressBookExport(body, R4MEInfrastructureSettingsV5.ContactsExportByAreas, out resultResponse);
        }

        private AddressBookExportResponse QueueAddressBookExport(string body, string endpoint,
            out ResultResponse resultResponse)
        {
            var response = Task.Run(() =>
            {
                var value = SendAddressBookQueuedRequestCore<AddressBookExportResponse>(body,
                    endpoint, HttpMethod.Post,
                    (status, location, rawBody) => new AddressBookExportResponse(status, location, rawBody),
                    out var error);
                return Tuple.Create(value, error);
            }).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        /// <summary>Queues deletion of address book contacts matching selected areas.</summary>
        /// <param name="filter">The filter object, containing a nonempty selected_areas array.
        /// Optional query and bounding_box values are sent unchanged.</param>
        /// <param name="resultResponse">The error response when validation or the request fails.</param>
        /// <returns>The HTTP acknowledgment, including the unmodified Location header and response body.
        /// A 202 response acknowledges a queued job, not completed deletion. Location is never requested by this method.</returns>
        public AddressBookAreaDeletionResponse DeleteAddressBookContactsByAreas(JObject filter,
            out ResultResponse resultResponse)
        {
            if (!ValidateAddressBookSelectedAreas(filter, out resultResponse)) return null;

            var body = new JObject { ["filter"] = filter.DeepClone() }.ToString(Formatting.None);
            // Match the synchronous manager's worker boundary and exception/error handling.
            var response = Task.Run(() =>
            {
                var value = SendAddressBookQueuedRequestCore<AddressBookAreaDeletionResponse>(body,
                    R4MEInfrastructureSettingsV5.ContactsDeleteByAreas, HttpMethod.Delete,
                    (status, location, rawBody) => new AddressBookAreaDeletionResponse(status, location, rawBody),
                    out var error);
                return Tuple.Create(value, error);
            }).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        /// <summary>Requests an address book export using territory IDs and a filename.</summary>
        /// <param name="territoryIds">The territory ID strings, retained in their supplied order.</param>
        /// <param name="filename">The supplied filename, without trimming or adding an extension.</param>
        /// <param name="resultResponse">The error response when validation or the request fails.</param>
        /// <returns>The actual successful HTTP status, optional original Location and raw body.
        /// The method does not infer job completion or request the returned location.</returns>
        public AddressBookExportResponse ExportAddressBookContactsByAreaIds(string[] territoryIds, string filename,
            out ResultResponse resultResponse)
        {
            if (territoryIds == null || filename == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(
                    territoryIds == null ? nameof(territoryIds) : nameof(filename)));
                return null;
            }

            var body = new JObject
            {
                ["territory_ids"] = new JArray(territoryIds),
                ["filename"] = filename
            }.ToString(Formatting.None);
            var response = Task.Run(() =>
            {
                var value = SendAddressBookQueuedRequestCore<AddressBookExportResponse>(body,
                    R4MEInfrastructureSettingsV5.ContactsExportByAreaIds, HttpMethod.Post,
                    (status, location, rawBody) => new AddressBookExportResponse(status, location, rawBody),
                    out var error);
                return Tuple.Create(value, error);
            }).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        /// <summary>Queues field updates for address book contacts matching selected areas.</summary>
        /// <param name="filter">The filter object, containing a nonempty selected_areas array.</param>
        /// <param name="data">The fields to update. Omitted fields stay omitted and explicit JSON nulls are retained.</param>
        /// <param name="resultResponse">The error response when validation or the request fails.</param>
        /// <returns>The HTTP acknowledgment with its original Location and raw body.
        /// HTTP 202 means the job was queued. The method does not request the returned location.</returns>
        public AddressBookAreaUpdateResponse UpdateAddressBookContactsByAreas(JObject filter, JObject data,
            out ResultResponse resultResponse)
        {
            if (!ValidateAddressBookSelectedAreas(filter, out resultResponse)) return null;
            if (data == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(data)));
                return null;
            }

            var body = new JObject { ["filter"] = filter.DeepClone(), ["data"] = data.DeepClone() }
                .ToString(Formatting.None);
            var response = Task.Run(() =>
            {
                var value = SendAddressBookQueuedRequestCore<AddressBookAreaUpdateResponse>(body,
                    R4MEInfrastructureSettingsV5.ContactsUpdateByAreas, HttpMethod.Put,
                    (status, location, rawBody) => new AddressBookAreaUpdateResponse(status, location, rawBody),
                    out var error);
                return Tuple.Create(value, error);
            }).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private static bool ValidateAddressBookSelectedAreas(JObject filter, out ResultResponse resultResponse)
        {
            resultResponse = null;
            if (filter?["selected_areas"] is JArray areas && areas.Count > 0) return true;
            resultResponse = BuildErrorResponse(new ArgumentException(
                "A nonempty selected_areas array is required.", nameof(filter)));
            return false;
        }

        private T SendAddressBookQueuedRequestCore<T>(string body, string endpoint, HttpMethod method,
            Func<HttpStatusCode, string, string, T> createResponse, out ResultResponse resultResponse) where T : class
        {
            resultResponse = null;
            try
            {
                var query = new GenericParameters().Serialize(_mApiKey);
                var uri = new Uri(endpoint + query);
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var request = method == HttpMethod.Post
                    ? null
                    : new HttpRequestMessage(method, new Uri(uri.PathAndQuery, UriKind.Relative)))
                using (var postContent = method == HttpMethod.Post
                    ? new StringContent(body, Encoding.UTF8, "application/json")
                    : null)
                {
                    if (request != null)
                        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    // POST retains the manager's five-minute deadline. PUT and DELETE keep the
                    // existing client's timeout. All paths buffer the complete response.
                    var responseTask = method == HttpMethod.Post
                        ? holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, postContent)
                        : holder.HttpClient.SendAsync(request);
                    responseTask.Wait();
                    using (var response = responseTask.Result)
                    {
                        var bodyTask = response.Content?.ReadAsStringAsync();
                        bodyTask?.Wait();
                        var responseBody = bodyTask?.Result ?? string.Empty;

                        if (response.IsSuccessStatusCode)
                        {
                            // TryGetValues formats parsed URI headers and can normalize their text.
                            var location = response.Headers.Location?.OriginalString;
                            if (location == null && response.Headers.TryGetValues("Location", out var locations))
                                foreach (var value in locations)
                                {
                                    location = value;
                                    break;
                                }
                            return createResponse(response.StatusCode, location, responseBody);
                        }

                        // Preserve the existing mutation transport's structured StreamContent errors
                        // and raw-body fallback keys, without changing the shared transport.
                        var isStreamContent = response.Content?.GetType() == typeof(StreamContent);
                        if (isStreamContent)
                        {
                            try
                            {
                                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(responseBody)))
                                    resultResponse = stream.ReadObject<ResultResponse>();
                            }
                            catch
                            {
                                resultResponse = null;
                            }
                        }
                        if (resultResponse?.Messages == null || resultResponse.Messages.Count == 0)
                            resultResponse = new ResultResponse
                            {
                                Status = false,
                                Messages = new Dictionary<string, string[]>
                                {
                                    { isStreamContent ? "Response" : "ErrorMessageContent", new[] { responseBody } }
                                }
                            };
                    }
                }
            }
            catch (Exception exception)
            {
                resultResponse = BuildErrorResponse(exception);
            }
            return null;
        }

        #endregion

        #region Clustered Locations

        /// <summary>Reads V5 address-book locations grouped into map clusters.</summary>
        /// <param name="request">Optional location filters, nested clustering options and with_clusters.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The complete clusters and locations response or null on failure or an absent response.</returns>
        public JObject GetLocationsClustering(JObject request, out ResultResponse resultResponse)
        {
            var reply = Task.Run(() => ReadLocationsClusteringAsync(request ?? new JObject()))
                .GetAwaiter().GetResult();
            resultResponse = reply.Item2;
            return reply.Item1;
        }

        private async Task<Tuple<JObject, ResultResponse>> ReadLocationsClusteringAsync(JObject body)
        {
            const string requestName = "Locations clustering request";
            try
            {
                var query = string.IsNullOrEmpty(_mApiKey) ? string.Empty : "?api_key=" + Uri.EscapeDataString(_mApiKey);
                var uri = new Uri(R4MEInfrastructureSettingsV5.ContactHost + "/locations/clustering" + query);
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, content)
                    .ConfigureAwait(false))
                {
                    if (response.StatusCode != HttpStatusCode.OK)
                    {
                        var code = (int)response.StatusCode;
                        var error = BuildErrorResponse(new HttpRequestException(requestName + " failed (HTTP " +
                            code.ToString(CultureInfo.InvariantCulture) + ")."));
                        error.Code = code;
                        return Tuple.Create<JObject, ResultResponse>(null, error);
                    }

                    var json = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var clusters = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                    return Tuple.Create(clusters, (ResultResponse)null);
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, ResultResponse>(null,
                    BuildErrorResponse(new JsonSerializationException(
                        "Locations clustering response was not a JSON object.")));
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, ResultResponse>(null,
                    BuildErrorResponse(new TimeoutException(requestName + " was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, ResultResponse>(null,
                    BuildErrorResponse(new HttpRequestException(requestName + " failed.")));
            }
        }

        #endregion

        #region Member Configuration Settings

        /// <summary>Gets member configuration settings using this client's API key.</summary>
        /// <param name="options">Optional mcs and config_key filters. Null omits both filters.</param>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete response object, or null on failure, JSON null or an empty response.</returns>
        public JObject GetMemberConfigurationSettings(MemberConfigurationSettingsOptions options,
            out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (options?.Mcs != null) parameters.ParametersCollection.Add("mcs", options.Mcs);
            if (options?.ConfigKey != null) parameters.ParametersCollection.Add("config_key", options.ConfigKey);

            var json = GetStringResponseFromAPI(parameters, R4MEInfrastructureSettingsV5.MemberConfigurationSettings,
                HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Activity Feed

        /// <summary>Retrieves V5 activities and the total number matching the supplied filters.</summary>
        /// <param name="parameters">Optional filters and pagination settings; null uses the server defaults.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The total count and activity JSON rows, including nested member and nullable values.</returns>
        public ActivityFeedPage GetActivityFeed(ActivityFeedParameters parameters, out ResultResponse resultResponse)
        {
            var request = new GenericParameters();
            if (parameters != null)
            {
                if (parameters.Query != null) request.ParametersCollection.Add("query", parameters.Query);
                if (parameters.RouteId != null) request.ParametersCollection.Add("route_id", parameters.RouteId);
                if (parameters.ActivityType != null) request.ParametersCollection.Add("activity_type", parameters.ActivityType);
                if (parameters.MemberId.HasValue)
                    request.ParametersCollection.Add("member_id", parameters.MemberId.Value.ToString(CultureInfo.InvariantCulture));
                if (parameters.Team.HasValue)
                    request.ParametersCollection.Add("team", parameters.Team.Value ? "true" : "false");
                if (parameters.Start.HasValue)
                    request.ParametersCollection.Add("start", parameters.Start.Value.ToString(CultureInfo.InvariantCulture));
                if (parameters.End.HasValue)
                    request.ParametersCollection.Add("end", parameters.End.Value.ToString(CultureInfo.InvariantCulture));
                if (parameters.Limit.HasValue)
                    request.ParametersCollection.Add("limit", parameters.Limit.Value.ToString(CultureInfo.InvariantCulture));
                if (parameters.Offset.HasValue)
                    request.ParametersCollection.Add("offset", parameters.Offset.Value.ToString(CultureInfo.InvariantCulture));
            }

            var json = GetStringResponseFromAPI(request, R4MEInfrastructureSettingsV5.ActivityFeed,
                HttpMethodType.Get, out resultResponse);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<ActivityFeedPage>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Combined Locations

        /// <summary>Lists V5 address-book locations with their display column configuration.</summary>
        /// <param name="request">Optional filters, pagination, sorting and selected fields. Null uses server defaults.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The complete location data and configuration, or null on failure or an absent response.</returns>
        public JObject GetLocationsCombined(JObject request, out ResultResponse resultResponse)
        {
            var reply = Task.Run(() => SendV5ResourceAsync(HttpMethod.Post,
                R4MEInfrastructureSettingsV5.AddressBookLocationsCombined, request ?? new JObject()))
                .GetAwaiter().GetResult();
            if (reply.Item2 == null && reply.Item3 == HttpStatusCode.OK)
            {
                resultResponse = null;
                return reply.Item1;
            }

            const string requestFailed = "Combined locations request failed";
            if (reply.Item3.HasValue && reply.Item3.Value != HttpStatusCode.OK)
            {
                var code = (int)reply.Item3.Value;
                resultResponse = BuildErrorResponse(new HttpRequestException(requestFailed + " (HTTP " +
                    code.ToString(CultureInfo.InvariantCulture) + ")."));
                resultResponse.Code = code;
            }
            else
            {
                resultResponse = BuildErrorResponse(new HttpRequestException(requestFailed + "."));
            }
            return null;
        }

        #endregion

        #region Address Book Location Types

        /// <summary>Deletes an address book location type by its 32-character hexadecimal ID.</summary>
        /// <param name="locationTypeId">The ID of the location type to delete.</param>
        /// <param name="resultResponse">The error response when the ID is invalid or the request fails.</param>
        /// <returns>The deletion status, or null when the request fails.</returns>
        public StatusResponse DeleteLocationType(string locationTypeId, out ResultResponse resultResponse)
        {
            if (locationTypeId == null || locationTypeId.Length != 32 ||
                !Guid.TryParseExact(locationTypeId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A 32-character hexadecimal location type ID is required.", nameof(locationTypeId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.LocationTypes + "/" + Uri.EscapeDataString(locationTypeId);
            // Explicit empty content keeps the generic DELETE helper from serializing a JSON body.
            using (var content = new ByteArrayContent(Array.Empty<byte>()))
            {
                return GetJsonObjectFromAPI<StatusResponse>(new GenericParameters(), endpoint,
                    HttpMethodType.Delete, content, false, out resultResponse, parseWithNewtonJson: true);
            }
        }

        /// <summary>Gets an address book location type by its 32-character hexadecimal ID.</summary>
        /// <param name="locationTypeId">The location type ID returned by the API.</param>
        /// <param name="resultResponse">The error response when the ID is invalid or the request fails.</param>
        /// <returns>The location type, or null when the request fails.</returns>
        public LocationTypeResponse GetLocationTypeById(string locationTypeId, out ResultResponse resultResponse)
        {
            if (locationTypeId == null || locationTypeId.Length != 32 ||
                !Guid.TryParseExact(locationTypeId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A 32-character hexadecimal location type ID is required.", nameof(locationTypeId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.LocationTypes + "/" + Uri.EscapeDataString(locationTypeId);
            return GetJsonObjectFromAPI<LocationTypeResponse>(new GenericParameters(), endpoint,
                HttpMethodType.Get, false, out resultResponse, parseWithNewtonJson: true);
        }

        /// <summary>Creates an address book location type.</summary>
        /// <param name="request">The name, optional description and required parent/child flags.</param>
        /// <param name="resultResponse">The error response when validation or the request fails.</param>
        /// <returns>The created location type, or null when the request fails.</returns>
        public LocationTypeResponse CreateLocationType(LocationTypeCreateRequest request, out ResultResponse resultResponse)
        {
            if (request == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(request)));
                return null;
            }

            using (var content = new StringContent(R4MeUtils.SerializeObjectToJson(request), Encoding.UTF8, "application/json"))
            {
                return GetJsonObjectFromAPI<LocationTypeResponse>(new GenericParameters(),
                    R4MEInfrastructureSettingsV5.LocationTypes, HttpMethodType.Post,
                    content, false, out resultResponse, parseWithNewtonJson: true);
            }
        }

        /// <summary>Updates an address book location type by its 32-character hexadecimal ID.</summary>
        /// <param name="locationTypeId">The ID of the location type to update.</param>
        /// <param name="request">The name, optional description and required parent/child flags.</param>
        /// <param name="resultResponse">The error response when the ID, request or response is invalid.</param>
        /// <returns>The updated location type, or null when the request fails.</returns>
        public LocationTypeResponse UpdateLocationType(string locationTypeId, LocationTypeCreateRequest request,
            out ResultResponse resultResponse)
        {
            if (locationTypeId == null || locationTypeId.Length != 32 ||
                !Guid.TryParseExact(locationTypeId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A 32-character hexadecimal location type ID is required.", nameof(locationTypeId)));
                return null;
            }
            if (request == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(request)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.LocationTypes + "/" + Uri.EscapeDataString(locationTypeId);
            using (var content = new StringContent(R4MeUtils.SerializeObjectToJson(request), Encoding.UTF8, "application/json"))
            {
                return GetJsonObjectFromAPI<LocationTypeResponse>(new GenericParameters(), endpoint,
                    HttpMethodType.Put, content, false, out resultResponse, parseWithNewtonJson: true);
            }
        }

        /// <summary>Gets the server-selected page of unfiltered address book location types.</summary>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The location types and their pagination metadata and links, or null when the request fails.</returns>
        /// <remarks>No filters, pagination arguments or request body are sent. Page links are returned without being followed.</remarks>
        public LocationTypeCollection GetLocationTypes(out ResultResponse resultResponse)
        {
            return GetJsonObjectFromAPI<LocationTypeCollection>(new GenericParameters(),
                R4MEInfrastructureSettingsV5.LocationTypes, HttpMethodType.Get, false,
                out resultResponse, parseWithNewtonJson: true);
        }

        /// <summary>Gets one page of address book location types using the supplied JSON options.</summary>
        /// <param name="options">Optional filters, page and per_page. Null sends an empty JSON object.</param>
        /// <param name="resultResponse">The error response when the request or response fails.</param>
        /// <returns>The complete page object, including data, metadata and links.</returns>
        public JObject GetLocationTypes(JObject options, out ResultResponse resultResponse)
        {
            return GetJsonObjectWithGetBody(R4MEInfrastructureSettingsV5.LocationTypes,
                options ?? new JObject(), out resultResponse);
        }

        #endregion

        #region Location Territory Counts

        /// <summary>Lists territories with the number of matching address-book locations in each.</summary>
        /// <param name="request">Optional location filters and territory paging, search and sort settings.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The complete territory collection or null on failure or an absent response.</returns>
        public JObject GetLocationsTerritories(JObject request, out ResultResponse resultResponse)
        {
            var reply = Task.Run(() => ReadLocationTerritoryCountsAsync(request ?? new JObject()))
                .GetAwaiter().GetResult();
            resultResponse = reply.Item2;
            return reply.Item1;
        }

        private async Task<Tuple<JObject, ResultResponse>> ReadLocationTerritoryCountsAsync(JObject body)
        {
            const string requestName = "Location territory counts request";
            try
            {
                var query = string.IsNullOrEmpty(_mApiKey) ? string.Empty : "?api_key=" + Uri.EscapeDataString(_mApiKey);
                var uri = new Uri(R4MEInfrastructureSettingsV5.ContactHost + "/locations/territories" + query);
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, content)
                    .ConfigureAwait(false))
                {
                    if (response.StatusCode != HttpStatusCode.OK)
                    {
                        var code = (int)response.StatusCode;
                        var error = BuildErrorResponse(new HttpRequestException(requestName + " failed (HTTP " +
                            code.ToString(CultureInfo.InvariantCulture) + ")."));
                        error.Code = code;
                        return Tuple.Create<JObject, ResultResponse>(null, error);
                    }

                    var json = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var territories = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                    return Tuple.Create(territories, (ResultResponse)null);
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, ResultResponse>(null,
                    BuildErrorResponse(new JsonSerializationException(
                        "Location territory counts response was not a JSON object.")));
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, ResultResponse>(null,
                    BuildErrorResponse(new TimeoutException(requestName + " was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, ResultResponse>(null,
                    BuildErrorResponse(new HttpRequestException(requestName + " failed.")));
            }
        }

        #endregion

        #region Auth History API Configuration

        /// <summary>Gets the V5 API capabilities and preferences using this client's API key.</summary>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete configuration object, or null on failure, JSON null or an empty response.</returns>
        public JObject GetAuthHistoryApiConfiguration(out ResultResponse resultResponse)
        {
            var json = GetStringResponseFromAPI(new GenericParameters(),
                R4MEInfrastructureSettingsV5.AuthHistoryApiConfiguration, HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Account Profile

        /// <summary>
        ///     Get account profile
        /// </summary>
        /// <param name="failResponse">Error response</param>
        /// <returns>Account profile</returns>
        public AccountProfile GetAccountProfile(out ResultResponse failResponse)
        {
            var parameters = new GenericParameters();

            var result = GetJsonObjectFromAPI<AccountProfile>(parameters,
                R4MEInfrastructureSettingsV5.AccountProfile,
                HttpMethodType.Get,
                out failResponse);

            return result;
        }

        public string GetAccountPreferedUnit(out ResultResponse failResponse)
        {
            var accountProfile = GetAccountProfile(out failResponse);
            if (accountProfile == null) return null;

            var ownerId = accountProfile.RootMemberId;

            var r4me = new Route4MeManager(_mApiKey, _acquireHttpClientHolder);

            var memPars = new MemberParametersV4 {member_id = ownerId};

            var user = r4me.GetUserById(memPars, out var errorString);
            if (user == null)
            {
                failResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {string.IsNullOrEmpty(errorString) ? "The account owner response is empty." : errorString}}
                    }
                };
                return null;
            }

            var prefUnit = user.PreferredUnits;

            return prefUnit;
        }

        #endregion

        #region Barcodes

        /// <summary>
        ///     Returns address barcodes
        /// </summary>
        /// <param name="getAddressBarcodesParameters">Request parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>An <see cref="GetAddressBarcodesResponse" /> type object</returns>
        public GetAddressBarcodesResponse GetAddressBarcodes(GetAddressBarcodesParameters getAddressBarcodesParameters,
            out ResultResponse resultResponse)
        {
            var response = GetJsonObjectFromAPI<GetAddressBarcodesResponse>(getAddressBarcodesParameters,
                R4MEInfrastructureSettingsV5.AddressBarcodes,
                HttpMethodType.Get,
                out resultResponse);

            return response;
        }

        /// <summary>
        ///     Saves address bar codes
        /// </summary>
        /// <param name="saveAddressBarcodesParameters">The contact parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Created address book contact</returns>
        public StatusResponse SaveAddressBarcodes(SaveAddressBarcodesParameters saveAddressBarcodesParameters,
            out ResultResponse resultResponse)
        {
            saveAddressBarcodesParameters.PrepareForSerialization();

            HttpContent content;
            try
            {
                // Keep the existing serializer's defaults and the public DTO's legacy DataMember name.
                var json = R4MeUtils.SerializeObjectToJson(saveAddressBarcodesParameters);
                content = new StringContent(RewriteBarcodeLongitude(json));
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }
            catch (Exception exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }

            using (content)
                return GetJsonObjectFromAPI<StatusResponse>(saveAddressBarcodesParameters,
                    R4MEInfrastructureSettingsV5.AddressBarcodes, HttpMethodType.Post, content, out resultResponse);
        }

        private static string RewriteBarcodeLongitude(string json)
        {
            // Locate properties with the JSON reader, but edit the original text so numbers,
            // strings and custom serialized values never pass through another serializer.
            // The structural copy replaces numeric values with equally long placeholders:
            // reading a number would otherwise impose the reader's range and digit limits.
            var structure = json.ToCharArray();
            for (var index = 0; index < json.Length; index++)
            {
                if (json[index] == '"' || json[index] == '\'')
                {
                    var quote = json[index++];
                    while (index < json.Length && json[index] != quote)
                    {
                        if (json[index] == '\\') index++;
                        index++;
                    }
                }
                else if (json[index] >= '0' && json[index] <= '9' ||
                         json[index] == '-' && index + 1 < json.Length && json[index + 1] >= '0' && json[index + 1] <= '9')
                {
                    var start = index;
                    while (index + 1 < json.Length &&
                           (json[index + 1] >= '0' && json[index + 1] <= '9' ||
                            json[index + 1] == '.' || json[index + 1] == 'e' || json[index + 1] == 'E' ||
                            json[index + 1] == '+' || json[index + 1] == '-')) index++;
                    if (index == start) structure[start] = '0';
                    else
                    {
                        structure[start] = structure[index] = '"';
                        for (var digit = start + 1; digit < index; digit++) structure[digit] = ' ';
                    }
                }
            }

            var lineStarts = new List<int> { 0 };
            for (var index = 0; index < json.Length; index++)
            {
                if (json[index] == '\r')
                {
                    if (index + 1 < json.Length && json[index + 1] == '\n') index++;
                    lineStarts.Add(index + 1);
                }
                else if (json[index] == '\n') lineStarts.Add(index + 1);
            }

            var edits = new List<Tuple<int, int, string>>();
            using (var text = new StringReader(new string(structure)))
            using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = null })
            {
                Func<int> position = () => lineStarts[reader.LineNumber - 1] + reader.LinePosition;
                var previousEnd = 0;
                var inBarcodes = false;
                var hasCanonicalLongitude = false;
                Tuple<int, int, int> legacyLongitude = null; // Name start, name length, value end.
                while (reader.Read())
                {
                    if (reader.TokenType == JsonToken.StartArray && reader.Depth == 1 && reader.Path == "barcodes")
                        inBarcodes = true;
                    else if (inBarcodes && reader.TokenType == JsonToken.EndArray && reader.Depth == 1)
                        inBarcodes = false;
                    else if (inBarcodes && reader.TokenType == JsonToken.StartObject && reader.Depth == 2)
                    {
                        hasCanonicalLongitude = false;
                        legacyLongitude = null;
                    }
                    else if (inBarcodes && reader.TokenType == JsonToken.PropertyName && reader.Depth == 3)
                    {
                        if ((string)reader.Value == "lng") hasCanonicalLongitude = true;
                        else if ((string)reader.Value == "lan")
                        {
                            var nameStart = previousEnd;
                            while (char.IsWhiteSpace(json[nameStart]) || json[nameStart] == ',') nameStart++;
                            // A property token ends just after its colon, including any intervening whitespace.
                            var nameEnd = position() - 1;
                            while (char.IsWhiteSpace(json[nameEnd - 1])) nameEnd--;
                            reader.Skip();
                            legacyLongitude = Tuple.Create(nameStart, nameEnd - nameStart, position());
                        }
                    }
                    else if (inBarcodes && reader.TokenType == JsonToken.EndObject && reader.Depth == 2 && legacyLongitude != null)
                    {
                        var start = legacyLongitude.Item1;
                        var length = legacyLongitude.Item2;
                        var replacement = "\"lng\"";
                        if (hasCanonicalLongitude)
                        {
                            // A derived request may already supply lng; retain that value, including null.
                            var end = legacyLongitude.Item3;
                            var preceding = start - 1;
                            while (char.IsWhiteSpace(json[preceding])) preceding--;
                            if (json[preceding] == ',') start = preceding;
                            else
                            {
                                while (char.IsWhiteSpace(json[end])) end++;
                                if (json[end] == ',') end++;
                            }
                            length = end - start;
                            replacement = string.Empty;
                        }
                        edits.Add(Tuple.Create(start, length, replacement));
                    }
                    previousEnd = position();
                }
            }

            if (edits.Count == 0) return json;
            var result = new StringBuilder(json);
            for (var index = edits.Count - 1; index >= 0; index--)
            {
                var edit = edits[index];
                result.Remove(edit.Item1, edit.Item2).Insert(edit.Item1, edit.Item3);
            }
            return result.ToString();
        }

        #endregion

        #region Orders Platform Search

        /// <summary>Searches V5 orders using the supplied orders-platform criteria.</summary>
        /// <param name="request">Optional JSON criteria and pagination. Null sends an empty object.</param>
        /// <param name="resultResponse">The request or JSON parsing error, if any.</param>
        /// <returns>The complete search response, including results, total and any requested fields.</returns>
        public JObject SearchOrders(JObject request, out ResultResponse resultResponse)
        {
            var endpoint = R4MEInfrastructureSettingsV5.MainHost + "/orders-platform";
            var json = SendV5JsonBodyForText(request ?? new JObject(), endpoint, HttpMethodType.Post, out resultResponse);
            return ReadV5JsonObject(json, ref resultResponse);
        }

        #endregion

        #region Orders Batch Creation

        /// <summary>Submits multiple orders in a single request.</summary>
        /// <param name="request">The JSON request containing a nonempty data array of orders.</param>
        /// <param name="resultResponse">The error response when validation, transport or response parsing fails.</param>
        /// <returns>The complete response, including any status and async fields.</returns>
        public JObject BatchCreateOrders(JObject request, out ResultResponse resultResponse)
        {
            if (!(request?["data"] is JArray orders) || orders.Count == 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A nonempty orders data array is required.", nameof(request)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.MainHost + "/orders-platform/batch-create";
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);

            string json;
            using (var content = new StringContent(request.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(parameters, endpoint, HttpMethodType.Post, content, true,
                    out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Orders Filter Update

        /// <summary>Updates orders selected by the supplied orders-platform filters.</summary>
        /// <param name="request">The JSON request containing data, search and filters as needed by the API.</param>
        /// <param name="resultResponse">Input, request or response parsing error, if any.</param>
        /// <returns>The complete response object, or null for an empty, JSON-null or failed response.</returns>
        /// <remarks>Supplied values are sent unchanged. Response status, async and success fields are not combined.</remarks>
        public JObject BatchUpdateOrdersByFilters(JObject request, out ResultResponse resultResponse)
        {
            if (request == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(request),
                    "An orders filter update request is required."));
                return null;
            }

            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);
            string json;
            using (var content = new StringContent(request.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(parameters, R4MEInfrastructureSettingsV5.OrdersBatchUpdateByFilters,
                    HttpMethodType.Put, content, true, out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Order Groups

        /// <summary>Reads groups for orders scheduled in a date range.</summary>
        /// <param name="request">A JSON object with scheduled_for_range and statuses arrays inside filters.</param>
        /// <param name="resultResponse">The input, request or response parsing error, if any.</param>
        /// <returns>The complete JSON response, including data.items and any pagination metadata.</returns>
        public JObject GetOrderGroups(JObject request, out ResultResponse resultResponse)
        {
            if (!(request?["filters"] is JObject filters) ||
                !(filters["scheduled_for_range"] is JArray) || !(filters["statuses"] is JArray))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Provide scheduled_for_range and statuses arrays inside filters.", nameof(request)));
                return null;
            }

            var json = SendV5JsonBodyForText(request, R4MEInfrastructureSettingsV5.OrderGroupAggregation,
                HttpMethodType.Post, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Assigns an optimization profile to a V5 order group.</summary>
        /// <param name="groupId">The order group ID.</param>
        /// <param name="optimizationProfileId">The optimization profile ID.</param>
        /// <param name="resultResponse">The error response when input is invalid or the request fails.</param>
        /// <returns>The complete response text, including JSON or plain text, or null on failure.</returns>
        public string AssignOptimizationProfileToOrderGroup(string groupId, string optimizationProfileId,
            out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(groupId) || string.IsNullOrWhiteSpace(optimizationProfileId))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "An order group ID and an optimization profile ID are required."));
                return null;
            }

            var body = new JObject
            {
                ["group_id"] = groupId,
                ["optimization_profile_id"] = optimizationProfileId
            };
            return SendV5JsonBodyForText(body, R4MEInfrastructureSettingsV5.OrderGroupOptimizationProfileAssignment,
                HttpMethodType.Post, out resultResponse);
        }

        #endregion

        #region Archived Orders

        /// <summary>Lists archived orders using the V5 archive endpoint. This does not archive orders.</summary>
        /// <param name="options">Optional cursor, page size and day-added filters. Null sends an empty JSON object.</param>
        /// <param name="resultResponse">The request or response parsing error, if any.</param>
        /// <returns>The page of complete order JSON objects and its next cursor, or null on failure or an empty/null response.</returns>
        public ArchivedOrdersResponse GetArchivedOrders(ArchivedOrdersOptions options, out ResultResponse resultResponse)
        {
            var body = new JObject();
            if (options != null)
            {
                if (options.Cursor != null) body["cursor"] = options.Cursor;
                if (options.PerPage.HasValue) body["per_page"] = options.PerPage.Value;
                if (options.DayAdded != null)
                    body["filters"] = new JObject { ["day_added"] = new JArray(options.DayAdded) };
            }

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.OrdersArchive,
                    HttpMethodType.Post, content, true, out resultResponse);
            }
            if (json == null) return null;
            try
            {
                return JsonConvert.DeserializeObject<ArchivedOrdersResponse>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Order Batch Update by ID

        /// <summary>Applies the same changes to the orders identified by the supplied IDs.</summary>
        /// <param name="request">A JSON object with a nonempty order_ids array and a data object.</param>
        /// <param name="resultResponse">The error response when validation, transport or response parsing fails.</param>
        /// <returns>The complete array of updated orders, or null when unavailable.</returns>
        public JArray BatchUpdateOrdersByIds(JObject request, out ResultResponse resultResponse)
        {
            if (!(request?["order_ids"] is JArray ids) || ids.Count == 0 || !(request["data"] is JObject))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A nonempty order_ids array and a data object are required.", nameof(request)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.MainHost + "/orders-platform/batch-update";
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);

            string json;
            using (var content = new StringContent(request.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(parameters, endpoint, HttpMethodType.Post, content, true,
                    out resultResponse, useParameterApiKey: true);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<JArray>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Order History

        /// <summary>Gets the V5 history of an order, preserving the complete response object.</summary>
        /// <param name="options">Optional identifiers. Null omits all identifiers; the API validates their combination.</param>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The response object, or null on failure, JSON null or an empty response.</returns>
        public JObject GetOrderHistory(OrderHistoryOptions options, out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (options != null)
            {
                if (options.OrderId.HasValue)
                    parameters.ParametersCollection.Add("order_id", options.OrderId.Value.ToString(CultureInfo.InvariantCulture));
                if (options.OrderUuid != null) parameters.ParametersCollection.Add("order_uuid", options.OrderUuid);
                if (options.TrackingNumber != null) parameters.ParametersCollection.Add("tracking_number", options.TrackingNumber);
            }

            var json = GetStringResponseFromAPI(parameters, R4MEInfrastructureSettingsV5.OrdersHistory,
                HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Orders Batch Deletion

        /// <summary>Deletes the selected orders in one V5 request.</summary>
        /// <param name="orderIds">The IDs of the orders to delete, in the order to send them.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete response object, or null on failure or an empty or JSON-null response.</returns>
        /// <example><code>var result = manager.BatchDeleteOrders(selectedOrderIds, out var error);</code></example>
        public JObject BatchDeleteOrders(string[] orderIds, out ResultResponse resultResponse)
        {
            if (orderIds == null || orderIds.Length == 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "At least one order ID is required.", nameof(orderIds)));
                return null;
            }

            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);
            var body = new JObject { ["order_ids"] = new JArray(orderIds) };
            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(parameters, R4MEInfrastructureSettingsV5.OrdersBatchDelete,
                    HttpMethodType.Post, content, true, out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Order Custom User Fields

        /// <summary>Lists the custom user fields defined in the V5 orders-platform API.</summary>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The complete field list response, or null on failure or an empty or JSON-null response.</returns>
        public JObject GetOrdersPlatformCustomUserFields(out ResultResponse resultResponse)
        {
            const string endpoint = R4MEInfrastructureSettingsV5.MainHost + "/orders-platform/order-custom-user-fields";
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);

            var json = GetJsonObjectFromAPI<string>(parameters, endpoint, HttpMethodType.Get, null, true,
                out resultResponse, useParameterApiKey: true);
            return ReadOrderCustomFieldResponse(json, ref resultResponse);
        }

        /// <summary>Returns the order custom user fields defined for the account.</summary>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The V5 field definitions in their data envelope.</returns>
        public OrderCustomUserFieldsResponse GetOrderCustomUserFields(out ResultResponse resultResponse)
        {
            var json = GetStringResponseFromAPI(new GenericParameters(),
                R4MEInfrastructureSettingsV5.OrderCustomUserFields, HttpMethodType.Get, out resultResponse);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<OrderCustomUserFieldsResponse>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Lists order custom fields through the V5 orders custom-fields endpoint.</summary>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The complete field list response, or null on failure or an empty or JSON-null response.</returns>
        public JObject GetOrderCustomFields(out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);

            var json = GetJsonObjectFromAPI<string>(parameters, R4MEInfrastructureSettingsV5.OrderCustomFields,
                HttpMethodType.Get, null, true, out resultResponse, useParameterApiKey: true);
            return ReadOrderCustomFieldResponse(json, ref resultResponse);
        }

        /// <summary>Deletes one V5 order custom field by its integer ID.</summary>
        /// <param name="orderCustomFieldId">The nonnegative V5 order custom field ID.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete status response, or null on failure or an empty or JSON-null response.</returns>
        public JObject DeleteOrderCustomField(long orderCustomFieldId, out ResultResponse resultResponse)
        {
            if (orderCustomFieldId < 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentOutOfRangeException(nameof(orderCustomFieldId),
                    "The order custom field ID must be nonnegative."));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.OrderCustomFields + "/" +
                orderCustomFieldId.ToString(CultureInfo.InvariantCulture);
            var response = Task.Run(() => DeleteV5ResourceWithoutBodyAsync(endpoint)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        /// <summary>Creates an order custom field from its V5 JSON definition.</summary>
        /// <param name="field">The name, label and type of the field, with optional type metadata.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete response object, or null on failure or an empty or JSON-null response.</returns>
        public JObject CreateOrderCustomField(JObject field, out ResultResponse resultResponse)
        {
            if (field == null ||
                field["order_custom_field_name"]?.Type != JTokenType.String ||
                field["order_custom_field_label"]?.Type != JTokenType.String ||
                field["order_custom_field_type"]?.Type != JTokenType.String)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "order_custom_field_name, order_custom_field_label and order_custom_field_type strings are required.",
                    nameof(field)));
                return null;
            }

            var typeInfo = field["order_custom_field_type_info"];
            if (typeInfo != null && typeInfo.Type != JTokenType.Null && typeInfo.Type != JTokenType.Object)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "order_custom_field_type_info must be an object or null.", nameof(field)));
                return null;
            }

            return SendOrderCustomFieldCreation(field, R4MEInfrastructureSettingsV5.OrderCustomFields,
                out resultResponse);
        }

        /// <summary>Creates a custom user field through the V5 orders-platform endpoint.</summary>
        /// <param name="field">The name, label, type and type metadata object for the field.</param>
        /// <param name="resultResponse">The error response when validation, transport or response parsing fails.</param>
        /// <returns>The complete response containing the created field and its UUID.</returns>
        public JObject CreateOrdersPlatformCustomUserField(JObject field, out ResultResponse resultResponse)
        {
            if (field == null ||
                field["order_custom_field_name"]?.Type != JTokenType.String ||
                field["order_custom_field_label"]?.Type != JTokenType.String ||
                field["order_custom_field_type"]?.Type != JTokenType.String ||
                !(field["order_custom_field_type_info"] is JObject))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "order_custom_field_name, order_custom_field_label and order_custom_field_type strings and " +
                    "an order_custom_field_type_info object are required.", nameof(field)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.MainHost + "/orders-platform/order-custom-user-fields";
            return SendOrderCustomFieldCreation(field, endpoint, out resultResponse);
        }

        /// <summary>Updates an order custom field by its integer ID.</summary>
        /// <param name="orderCustomFieldId">The nonnegative V5 order custom field ID.</param>
        /// <param name="changes">The label, type or type metadata to update. Omitted fields stay omitted in the request.</param>
        /// <param name="resultResponse">The error response when validation, transport or response parsing fails.</param>
        /// <returns>The complete update response, or null on failure or an empty or JSON-null response.</returns>
        public JObject UpdateOrderCustomField(long orderCustomFieldId, JObject changes, out ResultResponse resultResponse)
        {
            if (orderCustomFieldId < 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentOutOfRangeException(nameof(orderCustomFieldId),
                    "The order custom field ID must be nonnegative."));
                return null;
            }

            if (changes == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(changes)));
                return null;
            }

            foreach (var change in changes.Properties())
            {
                JTokenType expectedType;
                switch (change.Name)
                {
                    case "order_custom_field_label":
                    case "order_custom_field_type":
                        expectedType = JTokenType.String;
                        break;
                    case "order_custom_field_type_info":
                        expectedType = JTokenType.Object;
                        break;
                    default:
                        resultResponse = BuildErrorResponse(new ArgumentException(
                            "Only the order custom field label, type and type metadata can be updated.", nameof(changes)));
                        return null;
                }

                if (change.Value.Type != expectedType && change.Value.Type != JTokenType.Null)
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "The order custom field label and type must be strings or null, and type metadata must be an object or null.",
                        nameof(changes)));
                    return null;
                }
            }

            var endpoint = R4MEInfrastructureSettingsV5.OrderCustomFields + "/" +
                orderCustomFieldId.ToString(CultureInfo.InvariantCulture);
            var json = SendV5JsonBodyForText(changes, endpoint, HttpMethodType.Put, out resultResponse);
            return ReadOrderCustomFieldResponse(json, ref resultResponse);
        }

        private JObject SendOrderCustomFieldCreation(JObject field, string endpoint, out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);
            string json;
            using (var content = new StringContent(field.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(parameters, endpoint,
                    HttpMethodType.Post, content, true, out resultResponse, useParameterApiKey: true);
            return ReadOrderCustomFieldResponse(json, ref resultResponse);
        }

        private static JObject ReadOrderCustomFieldResponse(string json, ref ResultResponse resultResponse)
        {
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Updates an orders-platform custom user field by its UUID.</summary>
        /// <param name="orderCustomFieldUuid">The UUID of the field to update.</param>
        /// <param name="changes">The JSON fields to update, such as the label, type or type metadata.</param>
        /// <param name="resultResponse">The input, request or JSON parsing error, if any.</param>
        /// <returns>The complete update response, or null on failure, JSON null or an empty response.</returns>
        public JObject UpdateOrdersPlatformCustomUserField(string orderCustomFieldUuid, JObject changes,
            out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(orderCustomFieldUuid) ||
                orderCustomFieldUuid == "." || orderCustomFieldUuid == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException("An order custom field UUID is required.",
                    nameof(orderCustomFieldUuid)));
                return null;
            }

            if (changes == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(changes)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.MainHost + "/orders-platform/order-custom-user-fields/" +
                Uri.EscapeDataString(orderCustomFieldUuid);
            var response = Task.Run(() => SendV5ResourceAsync(HttpMethod.Put, endpoint, changes)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        /// <summary>Deletes a V5 orders-platform custom user field by its UUID.</summary>
        /// <param name="orderCustomFieldUuid">The UUID of the field to delete.</param>
        /// <param name="resultResponse">The input, request or JSON parsing error, if any.</param>
        /// <returns>The complete response containing the deleted field, or null on failure or an empty reply.</returns>
        public JObject DeleteOrdersPlatformCustomUserField(string orderCustomFieldUuid, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(orderCustomFieldUuid) ||
                orderCustomFieldUuid == "." || orderCustomFieldUuid == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException("An order custom field UUID is required.",
                    nameof(orderCustomFieldUuid)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.MainHost + "/orders-platform/order-custom-user-fields/" +
                Uri.EscapeDataString(orderCustomFieldUuid);
            var response = Task.Run(() => DeleteV5ResourceWithoutBodyAsync(endpoint)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        #endregion

        #region Team Management

        /// <summary>Uploads a team file with its tag to the V5 file endpoint.</summary>
        /// <param name="contents">The bytes of the file to upload.</param>
        /// <param name="fileName">The name of the file, without a local directory path.</param>
        /// <param name="tags">The text to send in the multipart tags field.</param>
        /// <param name="resultResponse">The error response when input, upload or response handling fails.</param>
        /// <returns>The complete file response object.</returns>
        public JObject UploadTeamFile(byte[] contents, string fileName, string tags, out ResultResponse resultResponse)
        {
            if (contents == null || contents.Length == 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException("File contents are required.", nameof(contents)));
                return null;
            }

            if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOf('/') >= 0 || fileName.IndexOf('\\') >= 0 ||
                fileName.IndexOf('\r') >= 0 || fileName.IndexOf('\n') >= 0 || fileName.IndexOf('"') >= 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A file name without a path, quotes or line breaks is required.", nameof(fileName)));
                return null;
            }

            if (string.IsNullOrWhiteSpace(tags))
            {
                resultResponse = BuildErrorResponse(new ArgumentException("File tags are required.", nameof(tags)));
                return null;
            }

            string json;
            using (var body = new MultipartFormDataContent())
            {
                var file = new ByteArrayContent(contents);
                file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                body.Add(file, "upload_file", fileName);
                body.Add(new StringContent(tags, Encoding.UTF8), "tags");
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.TeamFiles,
                    HttpMethodType.Post, body, true, out resultResponse);
            }

            if (json == null) return null;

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
                resultResponse = BuildErrorResponse(new FormatException("The team file response was not a JSON object."));
                return null;
            }
        }

        /// <summary>
        ///     The request parameters for retrieving team members.
        /// </summary>
        [DataContract]
        public sealed class MemberQueryParameters : GenericParameters
        {
            /// <value>Team user ID</value>
            [HttpQueryMember(Name = "user_id", EmitDefaultValue = false)]
            public string UserId { get; set; }
        }

        /// <summary>
        ///     The request class to bulk create the team members.
        /// </summary>
        [DataContract]
        private sealed class BulkMembersRequest : GenericParameters
        {
            // Array of the team member requests
            [DataMember(Name = "users")] public TeamRequest[] Users { get; set; }
        }

        /// <summary>
        ///     Retrieve all existing sub-users associated with the Member’s account.
        /// </summary>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>An array of the TeamResponseV5 type objects</returns>
        public TeamResponse[] GetTeamMembers(out ResultResponse failResponse)
        {
            var parameters = new GenericParameters();

            var result = GetJsonObjectFromAPI<TeamResponse[]>(parameters,
                R4MEInfrastructureSettingsV5.TeamUsers,
                HttpMethodType.Get,
                out failResponse);

            return result;
        }

        /// <summary>Lists V5 team users with optional search, driver, optimization and facility filters.</summary>
        /// <param name="parameters">Optional filters. Null leaves all filters unset.</param>
        /// <param name="resultResponse">The error response when validation, the request or response parsing fails.</param>
        /// <returns>Complete member JSON rows, or null on failure or an empty/null response.</returns>
        public JObject[] ListTeamMembers(TeamMemberListParameters parameters, out ResultResponse resultResponse)
        {
            var request = new GenericParameters();
            StringBuilder facilityQuery = null;
            if (parameters != null)
            {
                if (parameters.Query != null) request.ParametersCollection.Add("query", parameters.Query);
                if (parameters.DriversOnly.HasValue)
                    request.ParametersCollection.Add("drivers_only", parameters.DriversOnly.Value ? "true" : "false");
                if (parameters.OptimizationProblemId != null)
                    request.ParametersCollection.Add("optimization_problem_id", parameters.OptimizationProblemId);
                foreach (var facilityId in parameters.FacilityIds ?? Array.Empty<string>())
                {
                    if (facilityId == null || facilityId.Length != 32 || !Guid.TryParseExact(facilityId, "N", out _))
                    {
                        resultResponse = BuildErrorResponse(new ArgumentException(
                            "Facility IDs must be 32-character hexadecimal strings.", nameof(parameters)));
                        return null;
                    }
                    // Build the repeated keys explicitly because some target runtimes join multiple values.
                    if (facilityQuery == null) facilityQuery = new StringBuilder();
                    else facilityQuery.Append('&');
                    facilityQuery.Append("facility_ids=").Append(facilityId);
                }
            }

            var json = GetJsonObjectFromAPI<string>(request, R4MEInfrastructureSettingsV5.TeamUsers,
                HttpMethodType.Get, null, true, out resultResponse, additionalQuery: facilityQuery?.ToString());
            if (json == null) return null;
            try
            {
                return JsonConvert.DeserializeObject<JObject[]>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Gets one page of V5 team users with optional scalar filters.</summary>
        /// <param name="parameters">Filters and page options. Null uses the API defaults.</param>
        /// <param name="resultResponse">The error response when the request or JSON response is invalid.</param>
        /// <returns>The complete page with items, total and error fields, or null on failure or an empty response.</returns>
        public JObject ListTeamMembersPaginated(TeamMemberPageParameters parameters,
            out ResultResponse resultResponse)
        {
            var request = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                request.ParametersCollection.Add("api_key", _mApiKey);
            if (parameters != null)
            {
                if (parameters.Query != null) request.ParametersCollection.Add("query", parameters.Query);
                if (parameters.DriversOnly.HasValue)
                    request.ParametersCollection.Add("drivers_only", parameters.DriversOnly.Value ? "true" : "false");
                if (parameters.OptimizationProblemId != null)
                    request.ParametersCollection.Add("optimization_problem_id", parameters.OptimizationProblemId);
                if (parameters.Page.HasValue)
                    request.ParametersCollection.Add("page",
                        parameters.Page.Value.ToString(CultureInfo.InvariantCulture));
                if (parameters.PerPage.HasValue)
                    request.ParametersCollection.Add("per_page",
                        parameters.PerPage.Value.ToString(CultureInfo.InvariantCulture));
            }

            var endpoint = R4MEInfrastructureSettingsV5.TeamUsers + "/paginate";
            var json = GetJsonObjectFromAPI<string>(request, endpoint, HttpMethodType.Get,
                null, true, out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Retrieves the complete V5 team member JSON object by its numeric ID.</summary>
        /// <param name="userId">The member ID. The API validates its allowed range.</param>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete member object, retaining boolean and numeric response variants.</returns>
        public JObject GetTeamMemberByIdRaw(long userId, out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);
            var endpoint = R4MEInfrastructureSettingsV5.TeamUsers + "/" +
                userId.ToString(CultureInfo.InvariantCulture);
            var json = GetJsonObjectFromAPI<string>(parameters, endpoint, HttpMethodType.Get,
                null, true, out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>
        ///     Retrieve a team member by the parameter UserId
        /// </summary>
        /// <param name="parameters">Query parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Retrieved team member</returns>
        public TeamResponse GetTeamMemberById(MemberQueryParameters parameters,
            out ResultResponse resultResponse)
        {
            if ((parameters?.UserId ?? null) == null)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The UserId parameter is not specified"}}
                    }
                };

                return null;
            }

            var result = GetJsonObjectFromAPI<TeamResponse>(parameters,
                R4MEInfrastructureSettingsV5.TeamUsers + "/" + parameters.UserId,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Creates new team member (sub-user) in the user's account
        /// </summary>
        /// <param name="memberParams">An object of the type MemberParametersV4</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Created team member</returns>
        public TeamResponse CreateTeamMember(TeamRequest memberParams,
            out ResultResponse resultResponse)
        {
            var error0 = "The member parameters are not specified";
            if (memberParams == null || !memberParams.ValidateMemberCreateRequest(out error0))
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {error0}}
                    }
                };

                return null;
            }

            return GetJsonObjectFromAPI<TeamResponse>(
                memberParams,
                R4MEInfrastructureSettingsV5.TeamUsers,
                HttpMethodType.Post,
                out resultResponse);
        }

        /// <summary>Creates a team member using the published JSON request.</summary>
        /// <param name="member">The JSON fields to send unchanged. The API validates individual fields.</param>
        /// <param name="resultResponse">The error response when input, the request or JSON response is invalid.</param>
        /// <returns>The complete JSON response, or null on failure or an empty response.</returns>
        public JToken CreateTeamMemberRaw(JObject member, out ResultResponse resultResponse)
        {
            if (member == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(member)));
                return null;
            }

            return SendTeamMemberJson(member, R4MEInfrastructureSettingsV5.TeamUsers,
                HttpMethodType.Post, out resultResponse);
        }

        /// <summary>
        ///     Bulk create the team members
        ///     TO DO: there is no response from the function.
        /// </summary>
        /// <param name="membersParams"></param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns></returns>
        public ResultResponse BulkCreateTeamMembers(TeamRequest[] membersParams, out ResultResponse resultResponse)
        {
            resultResponse = default;

            if ((membersParams?.Length ?? 0) < 1)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The array of the user parameters is empty"}}
                    }
                };

                return null;
            }

            foreach (var memberParams in membersParams)
                if (!memberParams.ValidateMemberCreateRequest(out var error0))
                {
                    resultResponse = new ResultResponse
                    {
                        Status = false,
                        Messages = new Dictionary<string, string[]>
                        {
                            {"Error", new[] {error0}}
                        }
                    };

                    return null;
                }

            var newMemberParams = new BulkMembersRequest
            {
                Users = membersParams
            };

            var result = GetJsonObjectFromAPI<ResultResponse>(
                newMemberParams,
                R4MEInfrastructureSettingsV5.TeamUsersBulkCreate,
                HttpMethodType.Post,
                out resultResponse);

            return result;
        }

        /// <summary>Creates multiple team members using the published bulk JSON request.</summary>
        /// <param name="request">The request object containing a <c>users</c> array and optional <c>conflicts</c>
        /// strategy (<c>fail</c>, <c>overwrite</c>, or <c>skip</c>). The API validates individual fields.</param>
        /// <param name="resultResponse">The error response when input, the request or JSON response is invalid.</param>
        /// <returns>The complete JSON response, or null on failure or an empty response.</returns>
        public JToken BulkCreateTeamMembersRaw(JObject request, out ResultResponse resultResponse)
        {
            if (request == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(request)));
                return null;
            }

            return SendTeamMemberJson(request, R4MEInfrastructureSettingsV5.TeamUsers + "/bulk-insert",
                HttpMethodType.Post, out resultResponse);
        }

        /// <summary>Creates team members through the historical bulk endpoint with an optional conflict query rule.</summary>
        /// <param name="users">The non-null array sent as the users property. Supplied values are unchanged.</param>
        /// <param name="resultResponse">A fixed error response when validation, transport or response parsing fails.</param>
        /// <param name="conflicts">The query rule: fail, overwrite or skip. Null omits it and uses the server default.</param>
        /// <returns>The complete HTTP 200 JSON array, or null on failure, JSON null or an empty body.</returns>
        /// <remarks>
        /// Uses /team/bulk-insert, separately from BulkCreateTeamMembersRaw's /team/users/bulk-insert body option.
        /// The server validates user fields. An empty response is not treated as confirmation of creation.
        /// Requests and responses can contain confidential member information; do not log them.
        /// </remarks>
        public JArray BulkCreateTeamMembersLegacy(JArray users, out ResultResponse resultResponse,
            string conflicts = null)
        {
            if (users == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentException("A users array is required."));
                return null;
            }
            if (conflicts != null && conflicts != "fail" && conflicts != "overwrite" && conflicts != "skip")
            {
                resultResponse = BuildErrorResponse(new ArgumentException("The conflict rule must be fail, overwrite or skip."));
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                resultResponse = BuildErrorResponse(new ArgumentException("A Route4Me API key is required."));
                return null;
            }

            try
            {
                // Serialize the supplied array without adding it to another container or changing its parent.
                var body = "{\"users\":" + users.ToString(Formatting.None) + "}";
                var reply = Task.Run(() => BulkCreateTeamMembersLegacyAsync(body, conflicts)).GetAwaiter().GetResult();
                resultResponse = reply.Item2;
                return reply.Item1;
            }
            catch (Exception)
            {
                resultResponse = BuildErrorResponse(new HttpRequestException("Legacy team bulk creation request failed."));
                return null;
            }
        }

        private async Task<Tuple<JArray, ResultResponse>> BulkCreateTeamMembersLegacyAsync(string body, string conflicts)
        {
            const string operation = "Legacy team bulk creation";
            try
            {
                var query = new GenericParameters();
                query.ParametersCollection.Add("api_key", _mApiKey);
                if (conflicts != null) query.ParametersCollection.Add("conflicts", conflicts);
                var endpoint = new Uri(R4MEInfrastructureSettingsV5.TeamUsersBulkCreate + query.Serialize());
                var client = _routeExportClient ?? RouteExportClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Post, endpoint.PathAndQuery))
                using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
                using (var cancellation = new CancellationTokenSource())
                {
                    request.Content = content;
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    cancellation.CancelAfter(TimeSpan.FromMinutes(5));
                    using (var response = await client.SendAsync(request, cancellation.Token).ConfigureAwait(false))
                    {
                        if (response.StatusCode != HttpStatusCode.OK)
                        {
                            var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                            var error = BuildErrorResponse(new HttpRequestException(
                                operation + " request failed (HTTP " + status + ")."));
                            error.Code = (int)response.StatusCode;
                            return Tuple.Create<JArray, ResultResponse>(null, error);
                        }

                        var text = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var receipt = JsonConvert.DeserializeObject<JArray>(text, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(receipt, (ResultResponse)null);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JArray, ResultResponse>(null,
                    BuildErrorResponse(new InvalidOperationException(operation + " response was not a JSON array.")));
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JArray, ResultResponse>(null,
                    BuildErrorResponse(new TimeoutException(operation + " request was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<JArray, ResultResponse>(null,
                    BuildErrorResponse(new HttpRequestException(operation + " request failed.")));
            }
        }

        /// <summary>
        ///     Removes a team member (sub-user) from the user's account.
        /// </summary>
        /// <param name="parameters">An object of the type MemberParametersV4 containg the parameter UserId</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Removed team member</returns>
        public TeamResponse RemoveTeamMember(MemberQueryParameters parameters,
            out ResultResponse resultResponse)
        {
            if ((parameters?.UserId ?? null) == null)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The UserId parameter is not specified"}}
                    }
                };

                return null;
            }

            var response = GetJsonObjectFromAPI<TeamResponse>(
                parameters,
                R4MEInfrastructureSettingsV5.TeamUsers + "/" + parameters.UserId,
                HttpMethodType.Delete,
                out resultResponse);

            return response;
        }


        /// <summary>Deletes a V5 team member by the documented path ID without a request body.</summary>
        /// <param name="userId">The numeric user ID. The API validates its allowed range.</param>
        /// <param name="resultResponse">The error response when the request or JSON response is invalid.</param>
        /// <returns>The complete member JSON object, or null on failure or an empty or JSON-null response.</returns>
        public JObject DeleteTeamMemberRaw(long userId, out ResultResponse resultResponse)
        {
            var endpoint = R4MEInfrastructureSettingsV5.TeamUsers + "/" + userId.ToString(CultureInfo.InvariantCulture);
            var response = Task.Run(() => DeleteV5ResourceWithoutBodyAsync(endpoint)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private Task<Tuple<JObject, ResultResponse, HttpStatusCode?>> DeleteV5ResourceWithoutBodyAsync(string endpoint)
        {
            return SendV5ResourceAsync(HttpMethod.Delete, endpoint);
        }

        private async Task<Tuple<JObject, ResultResponse, HttpStatusCode?>> SendV5ResourceAsync(
            HttpMethod method, string endpoint, JObject requestBody = null)
        {
            HttpStatusCode? statusCode = null;
            try
            {
                var parameters = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey))
                    parameters.ParametersCollection.Add("api_key", _mApiKey);
                var uri = new Uri(endpoint + parameters.Serialize());
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var content = requestBody == null ? null :
                    new StringContent(requestBody.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var request = method == HttpMethod.Post ? null :
                    new HttpRequestMessage(method, uri.PathAndQuery) { Content = content })
                using (var response = await (request == null
                    ? holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, content)
                    : holder.HttpClient.SendAsync(request)).ConfigureAwait(false))
                {
                    statusCode = response.StatusCode;
                    var body = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (response.IsSuccessStatusCode)
                    {
                        var resource = JsonConvert.DeserializeObject<JObject>(body, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(resource, (ResultResponse)null, statusCode);
                    }

                    return Tuple.Create((JObject)null, ReadV5ResourceError(body, response.StatusCode), statusCode);
                }
            }
            catch (Exception exception)
            {
                return Tuple.Create((JObject)null, BuildErrorResponse(exception), statusCode);
            }
        }

        private static ResultResponse ReadV5ResourceError(string body, HttpStatusCode statusCode)
        {
            ResultResponse error;
            try
            {
                error = JsonConvert.DeserializeObject<ResultResponse>(body);
            }
            catch (JsonException)
            {
                error = null;
            }

            if (error?.Messages == null || error.Messages.Count == 0)
            {
                error = new ResultResponse
                {
                    Messages = new Dictionary<string, string[]> { { "Response", new[] { body } } }
                };
            }
            if (error.Code == 0) error.Code = (int)statusCode;
            error.Status = false;
            return error;
        }

        /// <summary>
        ///     Update a team member
        /// </summary>
        /// <param name="parameters">Member query parameters</param>
        /// <param name="requestPayload">Member request parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Updated team member</returns>
        public TeamResponse UpdateTeamMember(MemberQueryParameters queryParameters,
            TeamRequest requestPayload,
            out ResultResponse resultResponse)
        {
            if ((queryParameters?.UserId ?? null) == null)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The UserId parameter is not specified"}}
                    }
                };

                return null;
            }

            if (requestPayload == null)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The team request object is empty"}}
                    }
                };

                return null;
            }

            var response = GetJsonObjectFromAPI<TeamResponse>(
                requestPayload,
                R4MEInfrastructureSettingsV5.TeamUsers + "/" + queryParameters.UserId,
                HttpMethodType.Patch,
                out resultResponse);

            return response;
        }

        /// <summary>Updates a team user with the published application/json PATCH request.</summary>
        /// <param name="userId">The numeric user ID. The API validates its allowed range.</param>
        /// <param name="changes">The JSON fields to send unchanged. The API validates individual fields.</param>
        /// <param name="resultResponse">The error response when input, the request or JSON response is invalid.</param>
        /// <returns>The complete JSON response, retaining object, array and JSON-null values.
        /// Returns null on failure or an empty response.</returns>
        public JToken PatchTeamMember(long userId, JObject changes, out ResultResponse resultResponse)
        {
            if (changes == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(changes)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.TeamUsers + "/" +
                userId.ToString(CultureInfo.InvariantCulture);
            return SendTeamMemberJson(changes, endpoint, HttpMethodType.Patch, out resultResponse);
        }

        private JToken SendTeamMemberJson(JObject body, string endpoint, HttpMethodType method,
            out ResultResponse resultResponse)
        {
            var json = SendV5JsonBodyForText(body, endpoint, method, out resultResponse);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        private string SendV5JsonBodyForText(JObject body, string endpoint, HttpMethodType method,
            out ResultResponse resultResponse)
        {
            var request = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                request.ParametersCollection.Add("api_key", _mApiKey);
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                return GetJsonObjectFromAPI<string>(request, endpoint, method,
                    content, true, out resultResponse, patchMediaType: "application/json", useParameterApiKey: true);
        }

        /// <summary>
        ///     Add an array of skills to the driver.
        /// </summary>
        /// <param name="queryParameters">Query parameters</param>
        /// <param name="skills">An array of the driver skills</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Updated team member</returns>
        public TeamResponse AddSkillsToDriver(MemberQueryParameters queryParameters,
            string[] skills,
            out ResultResponse resultResponse)
        {
            if ((queryParameters?.UserId ?? null) == null)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The UserId parameter is not specified"}}
                    }
                };

                return null;
            }

            if ((skills?.Length ?? 0) < 1)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The driver skills array is empty."}}
                    }
                };

                return null;
            }

            #region Prepare Request From Driver Skills

            var driverSkills = new Dictionary<string, string>();

            driverSkills.Add("driver_skills", string.Join(",", skills));

            var requestPayload = new TeamRequest
            {
                CustomData = driverSkills
            };

            #endregion

            var response = GetJsonObjectFromAPI<TeamResponse>(
                requestPayload,
                R4MEInfrastructureSettingsV5.TeamUsers + "/" + queryParameters.UserId,
                HttpMethodType.Patch,
                out resultResponse);

            return response;
        }

        #endregion

        #region Customer Listing

        /// <summary>Retrieves a customer page while retaining the complete customer JSON rows.</summary>
        /// <param name="parameters">Optional page settings; null sends an empty object and uses server defaults.</param>
        /// <param name="resultResponse">The error response when validation, the request or response parsing fails.</param>
        /// <returns>The customer items envelope for the requested server page.</returns>
        public CustomerListResponse ListCustomers(CustomerListParameters parameters, out ResultResponse resultResponse)
        {
            resultResponse = null;
            if (parameters != null &&
                ((parameters.Page.HasValue && parameters.Page.Value < 1) ||
                 (parameters.PerPage.HasValue && (parameters.PerPage.Value < 1 || parameters.PerPage.Value > 500))))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Page must be at least 1 and PerPage must be between 1 and 500."));
                return null;
            }

            var body = new JObject();
            if (parameters?.Page != null) body["page"] = parameters.Page.Value;
            if (parameters?.PerPage != null) body["per_page"] = parameters.PerPage.Value;

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.CustomerList,
                    HttpMethodType.Post, content, true, out resultResponse);
            }
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<CustomerListResponse>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Customers

        /// <summary>Deletes a V5 customer by its 32-character hexadecimal ID.</summary>
        /// <param name="customerId">The ID of the customer to delete.</param>
        /// <param name="resultResponse">The error response when validation or the request fails.</param>
        /// <returns>A successful result with Code 204, or null when deletion is not confirmed.</returns>
        public ResultResponse DeleteCustomer(string customerId, out ResultResponse resultResponse)
        {
            if (customerId == null || customerId.Length != 32 || !Guid.TryParseExact(customerId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A 32-character hexadecimal customer ID is required.", nameof(customerId)));
                return null;
            }

            var response = Task.Run(() => DeleteCustomerCoreAsync(customerId)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<ResultResponse, ResultResponse>> DeleteCustomerCoreAsync(string customerId)
        {
            try
            {
                var endpoint = R4MEInfrastructureSettingsV5.Customers + "/" + Uri.EscapeDataString(customerId);
                var uri = new Uri(endpoint + new GenericParameters().Serialize(_mApiKey));
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var request = new HttpRequestMessage(HttpMethod.Delete, new Uri(uri.PathAndQuery, UriKind.Relative)))
                using (var response = await holder.HttpClient.SendAsync(request).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.NoContent)
                        return Tuple.Create(new ResultResponse { Status = true, Code = 204 }, (ResultResponse)null);

                    if (response.IsSuccessStatusCode)
                        throw new HttpRequestException("Expected HTTP 204 for customer deletion but received HTTP " +
                            ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ".");

                    var body = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    ResultResponse error = null;
                    if (response.Content is StreamContent)
                    {
                        try
                        {
                            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(body)))
                                error = stream.ReadObject<ResultResponse>();
                        }
                        catch (Exception)
                        {
                            // Keep the response text when it does not match the existing error contract.
                        }
                    }

                    if (error?.Messages == null || error.Messages.Count == 0)
                    {
                        error = new ResultResponse
                        {
                            Code = (int)response.StatusCode,
                            Messages = new Dictionary<string, string[]>
                            {
                                { response.Content is StreamContent ? "Response" : "ErrorMessageContent", new[] { body } }
                            }
                        };
                    }
                    error.Status = false;
                    return Tuple.Create((ResultResponse)null, error);
                }
            }
            catch (Exception exception)
            {
                return Tuple.Create((ResultResponse)null, BuildErrorResponse(exception));
            }
        }

        /// <summary>Gets a V5 customer by its 32-character hexadecimal ID.</summary>
        /// <param name="customerId">The customer ID returned by the API.</param>
        /// <param name="resultResponse">The error response when the ID, request or JSON is invalid.</param>
        /// <returns>The complete customer JSON object, or null on failure, JSON null or an empty response.</returns>
        public JObject GetCustomerById(string customerId, out ResultResponse resultResponse)
        {
            if (customerId == null || customerId.Length != 32 || !Guid.TryParseExact(customerId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A 32-character hexadecimal customer ID is required.", nameof(customerId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.Customers + "/" + Uri.EscapeDataString(customerId);
            var json = GetStringResponseFromAPI(new GenericParameters(), endpoint, HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Customer Writes

        /// <summary>Creates a V5 customer from the supplied JSON fields.</summary>
        /// <param name="customer">The customer body, including string name and integer accountable_person_id.</param>
        /// <param name="resultResponse">The error response when validation, the request or response parsing fails.</param>
        /// <returns>The complete created customer object, or null on failure or an empty/null response.</returns>
        public JObject CreateCustomer(JObject customer, out ResultResponse resultResponse)
        {
            if (customer == null || customer["name"]?.Type != JTokenType.String ||
                customer["accountable_person_id"]?.Type != JTokenType.Integer)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A customer body with a string name and integer accountable_person_id is required.", nameof(customer)));
                return null;
            }

            return SendCustomerWriteRequest(customer, R4MEInfrastructureSettingsV5.Customers,
                HttpMethodType.Post, out resultResponse);
        }

        /// <summary>Updates a V5 customer using only the supplied JSON fields.</summary>
        /// <param name="customerId">The existing customer's 32-character hexadecimal ID.</param>
        /// <param name="customer">The update body. Omitted properties are not added.</param>
        /// <param name="resultResponse">The error response when validation, the request or response parsing fails.</param>
        /// <returns>The complete updated customer object, or null on failure or an empty/null response.</returns>
        public JObject UpdateCustomer(string customerId, JObject customer, out ResultResponse resultResponse)
        {
            if (customerId == null || customerId.Length != 32 || !Guid.TryParseExact(customerId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A 32-character hexadecimal customer ID is required.", nameof(customerId)));
                return null;
            }
            if (customer == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(customer)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.Customers + "/" + Uri.EscapeDataString(customerId);
            return SendCustomerWriteRequest(customer, endpoint, HttpMethodType.Put, out resultResponse);
        }

        private JObject SendCustomerWriteRequest(JObject customer, string endpoint, HttpMethodType method,
            out ResultResponse resultResponse)
        {
            string json;
            using (var content = new StringContent(customer.DeepClone().ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, method,
                    content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Notes

        /// <summary>Creates a V5 route note using the supplied JSON fields.</summary>
        /// <param name="note">The note object, normally including route_id and strNoteContents.</param>
        /// <param name="resultResponse">The error response if the request or response is invalid.</param>
        /// <returns>The complete created note object, or null for an empty or JSON-null response.</returns>
        public JObject CreateNote(JObject note, out ResultResponse resultResponse)
        {
            if (note == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(note)));
                return null;
            }

            using (var content = new StringContent(note.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                return ReadRouteNoteResponse(R4MEInfrastructureSettingsV5.Notes, HttpMethodType.Post,
                    content, out resultResponse);
            }
        }

        /// <summary>Gets a V5 route note by its numeric ID.</summary>
        /// <param name="noteId">The numeric ID of the note.</param>
        /// <param name="resultResponse">The error response when the request fails or the JSON is invalid.</param>
        /// <returns>The complete note response, including any attachment or custom fields.</returns>
        public JObject GetNote(long noteId, out ResultResponse resultResponse)
        {
            var endpoint = R4MEInfrastructureSettingsV5.Notes + "/" + noteId.ToString(CultureInfo.InvariantCulture);
            return ReadRouteNoteResponse(endpoint, HttpMethodType.Get, null, out resultResponse);
        }

        /// <summary>Deletes a V5 route note by its ID.</summary>
        /// <param name="noteId">The numeric or opaque note ID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the ID, request or response is invalid.</param>
        /// <returns>The complete deletion result, including any status and note ID fields.</returns>
        public JObject DeleteNote(string noteId, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(noteId) || noteId == "." || noteId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A note ID other than a dot segment is required.", nameof(noteId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.Notes + "/" + Uri.EscapeDataString(noteId);
            using (var empty = new ByteArrayContent(Array.Empty<byte>()))
            {
                return ReadRouteNoteResponse(endpoint, HttpMethodType.Delete, empty, out resultResponse);
            }
        }

        /// <summary>Updates a V5 note using the supplied JSON fields.</summary>
        /// <param name="noteId">The numeric or opaque note ID, encoded as one path segment.</param>
        /// <param name="note">The update object. Omitted fields remain omitted.</param>
        /// <param name="resultResponse">The error response when the input, request or JSON is invalid.</param>
        /// <returns>The complete updated note, or null for an empty or JSON-null response.</returns>
        public JObject UpdateNote(string noteId, JObject note, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(noteId) || noteId == "." || noteId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A note ID other than a dot segment is required.", nameof(noteId)));
                return null;
            }
            if (note == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(note)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.Notes + "/" + Uri.EscapeDataString(noteId);
            using (var content = new StringContent(note.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                return ReadRouteNoteResponse(endpoint, HttpMethodType.Post, content, out resultResponse);
            }
        }

        /// <summary>Creates multiple V5 notes using the supplied JSON object.</summary>
        /// <param name="request">An object containing a nonempty notes array. Each note requires
        /// nonblank route_id and strNoteContents strings; destination selectors are optional.</param>
        /// <param name="resultResponse">The error response when the input, request or JSON is invalid.</param>
        /// <returns>The complete result, including the status and async fields when returned.</returns>
        public JObject BulkCreateNotes(JObject request, out ResultResponse resultResponse)
        {
            if (request == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(request)));
                return null;
            }
            if (!(request["notes"] is JArray notes) || notes.Count == 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A nonempty notes array is required.", nameof(request)));
                return null;
            }
            foreach (var item in notes)
            {
                if (!(item is JObject note) ||
                    note["route_id"]?.Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace((string)note["route_id"]) ||
                    note["strNoteContents"]?.Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace((string)note["strNoteContents"]))
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "Each note requires nonblank route_id and strNoteContents strings.", nameof(request)));
                    return null;
                }
            }

            using (var content = new StringContent(request.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                return ReadRouteNoteResponse(R4MEInfrastructureSettingsV5.Notes + "/bulk-create",
                    HttpMethodType.Post, content, out resultResponse);
            }
        }

        private JObject ReadRouteNoteResponse(string endpoint, HttpMethodType method, HttpContent content,
            out ResultResponse resultResponse)
        {
            var json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, method, content,
                true, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Note Listing

        /// <summary>Gets one page of V5 notes associated with a route.</summary>
        /// <param name="routeId">The nonempty route ID, encoded as one path segment.</param>
        /// <param name="page">An optional page number of at least one. Null leaves it unset.</param>
        /// <param name="perPage">An optional page size of at least one. Null leaves it unset.</param>
        /// <param name="resultResponse">The error response when the input, request or JSON is invalid.</param>
        /// <returns>The complete note collection and pagination metadata. No additional pages are requested.</returns>
        public JObject GetNotesByRoute(string routeId, int? page, int? perPage, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeId == "." || routeId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A route ID other than a dot segment is required.", nameof(routeId)));
                return null;
            }
            if ((page.HasValue && page.Value < 1) || (perPage.HasValue && perPage.Value < 1))
            {
                resultResponse = BuildErrorResponse(new ArgumentOutOfRangeException(
                    page.HasValue && page.Value < 1 ? nameof(page) : nameof(perPage),
                    "Page and per-page values must be at least one when supplied."));
                return null;
            }

            var parameters = new GenericParameters();
            if (page.HasValue)
                parameters.ParametersCollection.Add("page", page.Value.ToString(CultureInfo.InvariantCulture));
            if (perPage.HasValue)
                parameters.ParametersCollection.Add("per_page", perPage.Value.ToString(CultureInfo.InvariantCulture));
            var endpoint = R4MEInfrastructureSettingsV5.Notes + "/route/" + Uri.EscapeDataString(routeId);
            var json = GetStringResponseFromAPI(parameters, endpoint, HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Destination Note Listing

        /// <summary>Gets one page of V5 notes associated with a route destination.</summary>
        /// <param name="routeDestinationId">The nonempty numeric or hexadecimal destination ID as a string.</param>
        /// <param name="page">An optional page number of at least one. Null leaves it unset.</param>
        /// <param name="perPage">An optional page size of at least one. Null leaves it unset.</param>
        /// <param name="resultResponse">The error response when the input, request or JSON is invalid.</param>
        /// <returns>The complete note collection and pagination metadata. No additional pages are requested.</returns>
        public JObject GetNotesByDestination(string routeDestinationId, int? page, int? perPage,
            out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeDestinationId) ||
                routeDestinationId == "." || routeDestinationId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A destination ID other than a dot segment is required.", nameof(routeDestinationId)));
                return null;
            }
            if ((page.HasValue && page.Value < 1) || (perPage.HasValue && perPage.Value < 1))
            {
                resultResponse = BuildErrorResponse(new ArgumentOutOfRangeException(
                    page.HasValue && page.Value < 1 ? nameof(page) : nameof(perPage),
                    "Page and per-page values must be at least one when supplied."));
                return null;
            }

            var parameters = new GenericParameters();
            if (page.HasValue)
                parameters.ParametersCollection.Add("page", page.Value.ToString(CultureInfo.InvariantCulture));
            if (perPage.HasValue)
                parameters.ParametersCollection.Add("per_page", perPage.Value.ToString(CultureInfo.InvariantCulture));
            var endpoint = R4MEInfrastructureSettingsV5.Notes + "/destination/" +
                Uri.EscapeDataString(routeDestinationId);
            var json = GetStringResponseFromAPI(parameters, endpoint, HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Custom Note Types

        /// <summary>Creates a custom note type through the V5 API.</summary>
        /// <param name="customType">The type name, sent unchanged for server validation.</param>
        /// <param name="values">The allowed values, preserving order, empty arrays and nulls.</param>
        /// <param name="resultResponse">The request or parsing error, if any.</param>
        /// <returns>The complete response object without inferring success or an affected count.</returns>
        public JObject CreateCustomNoteType(string customType, string[] values, out ResultResponse resultResponse)
        {
            var body = new JObject
            {
                ["type"] = customType,
                ["values"] = values == null ? JValue.CreateNull() : (JToken)new JArray(values)
            };
            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.CustomNoteTypes,
                    HttpMethodType.Post, content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Retrieves all custom note types using the V5 API.</summary>
        /// <param name="resultResponse">The request or parsing error, if any.</param>
        /// <returns>The custom note type array, or null on failure or a JSON null response.</returns>
        public CustomNoteTypeResponse[] GetAllCustomNoteTypes(out ResultResponse resultResponse)
        {
            return GetJsonObjectFromAPI<CustomNoteTypeResponse[]>(new GenericParameters(),
                R4MEInfrastructureSettingsV5.CustomNoteTypes, HttpMethodType.Get, out resultResponse);
        }

        #endregion

        #region Driver Review JSON Patch

        /// <summary>Updates a driver review using the published application/json PATCH request.</summary>
        /// <param name="ratingId">The nonempty review ID, encoded as one path segment.</param>
        /// <param name="changes">The JSON fields to send unchanged. The API validates individual fields.</param>
        /// <param name="resultResponse">The error response when input, the request or JSON response is invalid.</param>
        /// <returns>The complete response object, or null on failure, JSON null or an empty response.</returns>
        public JObject PatchDriverReview(string ratingId, JObject changes, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(ratingId) || ratingId == "." || ratingId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A review ID other than a dot segment is required.", nameof(ratingId)));
                return null;
            }
            if (changes == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(changes)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.DriverReview + "/" + Uri.EscapeDataString(ratingId);
            string json;
            using (var content = new StringContent(changes.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, HttpMethodType.Patch,
                    content, true, out resultResponse, patchMediaType: "application/json");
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Note Custom Types

        /// <summary>Retrieves custom types through the notes API and retains the complete collection object.</summary>
        /// <param name="resultResponse">The error response when the request or JSON response is invalid.</param>
        /// <returns>The complete status, code and data envelope, or null for an empty or JSON-null response.</returns>
        public JObject GetNoteCustomTypes(out ResultResponse resultResponse)
        {
            return ReadRouteNoteResponse(R4MEInfrastructureSettingsV5.Notes + "/custom-types",
                HttpMethodType.Get, null, out resultResponse);
        }

        /// <summary>Creates a custom type through the notes API using the supplied JSON fields.</summary>
        /// <param name="noteCustomType">The object containing note_custom_type, note_custom_type_values
        /// and optionally note_custom_field_type. The API validates individual fields.</param>
        /// <param name="resultResponse">The error response when the input, request or JSON response is invalid.</param>
        /// <returns>The complete collection object without inferring success from its fields.</returns>
        public JObject CreateNoteCustomType(JObject noteCustomType, out ResultResponse resultResponse)
        {
            if (noteCustomType == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(noteCustomType)));
                return null;
            }

            using (var content = new StringContent(noteCustomType.ToString(Formatting.None),
                Encoding.UTF8, "application/json"))
            {
                return ReadRouteNoteResponse(R4MEInfrastructureSettingsV5.Notes + "/custom-types",
                    HttpMethodType.Post, content, out resultResponse);
            }
        }

        #endregion

        #region Driver Review Settings Upload

        /// <summary>Uploads driver review settings using the published JSON POST request.</summary>
        /// <param name="settings">The JSON settings to send unchanged. The API validates individual fields.</param>
        /// <param name="resultResponse">The error response when the payload, request or JSON response is invalid.</param>
        /// <returns>The complete response object, or null on failure, JSON null or an empty response.</returns>
        public JObject UploadDriverReviewSettings(JObject settings, out ResultResponse resultResponse)
        {
            if (settings == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(settings)));
                return null;
            }

            string json;
            using (var content = new StringContent(settings.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(),
                    R4MEInfrastructureSettingsV5.DriverReview + "/settings/upload",
                    HttpMethodType.Post, content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Driver Review Listing

        /// <summary>Lists driver reviews while retaining the complete pagination and response fields.</summary>
        /// <param name="options">Optional page size, page number and date window. Null uses the API defaults.</param>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete JSON object, including data, simple_pagination and total.</returns>
        public JObject ListDriverReviews(DriverReviewListOptions options, out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (options?.Page != null)
                parameters.ParametersCollection.Add("page", options.Page.Value.ToString(CultureInfo.InvariantCulture));
            if (options?.PerPage != null)
                parameters.ParametersCollection.Add("per_page", options.PerPage.Value.ToString(CultureInfo.InvariantCulture));
            if (options?.Start != null) parameters.ParametersCollection.Add("start", options.Start);
            if (options?.End != null) parameters.ParametersCollection.Add("end", options.End);

            var json = GetStringResponseFromAPI(parameters, R4MEInfrastructureSettingsV5.DriverReview,
                HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Driver Review

        /// <summary>Gets driver review settings for the member authenticated by the API key.</summary>
        /// <param name="resultResponse">The error response when the request fails or JSON is invalid.</param>
        /// <returns>The complete response object, or null on failure, JSON null or an empty response.</returns>
        public JObject GetDriverReviewSettingsByMember(out ResultResponse resultResponse)
        {
            return ReadDriverReviewSettings(new GenericParameters(), "/settings/get-by-member", out resultResponse);
        }

        /// <summary>Gets driver review settings for a tracking number.</summary>
        /// <param name="trackingNumber">The tracking number associated with the delivery.</param>
        /// <param name="resultResponse">The error response when the input, HTTP request or response is invalid.</param>
        /// <returns>The complete settings response, including its data object.</returns>
        public JObject GetDriverReviewSettingsByTrackingNumber(string trackingNumber, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(trackingNumber))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A tracking number is required.", nameof(trackingNumber)));
                return null;
            }

            var parameters = new GenericParameters();
            parameters.ParametersCollection.Add("tracking_number", trackingNumber);
            return ReadDriverReviewSettings(parameters, "/settings/get", out resultResponse);
        }

        private JObject ReadDriverReviewSettings(GenericParameters parameters, string settingsPath,
            out ResultResponse resultResponse)
        {
            var endpoint = R4MEInfrastructureSettingsV5.DriverReview + settingsPath;
            var json = GetStringResponseFromAPI(parameters, endpoint, HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>
        ///     Get list of the drive reviews.
        /// </summary>
        /// <param name="parameters">Query parmeters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>List of the driver reviews</returns>
        public DriverReviewsResponse GetDriverReviewList(DriverReviewParameters parameters,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<DriverReviewsResponse>(parameters,
                R4MEInfrastructureSettingsV5.DriverReview,
                HttpMethodType.Get,
                false,
                out resultResponse,
                parseWithNewtonJson: true);

            return result;
        }

        /// <summary>
        ///     Get driver review by ID
        /// </summary>
        /// <param name="parameters">Query parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Driver review</returns>
        public DriverReview GetDriverReviewById(DriverReviewParameters parameters,
            out ResultResponse resultResponse)
        {
            if ((parameters?.RatingId ?? null) == null)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The RatingId parameter is not specified"}}
                    }
                };

                return null;
            }

            var result = GetJsonObjectFromAPI<DriverReview>(parameters,
                R4MEInfrastructureSettingsV5.DriverReview + "/" + parameters.RatingId,
                HttpMethodType.Get,
                false,
                out resultResponse,
                parseWithNewtonJson: true);

            return result;
        }

        /// <summary>
        ///     Upload driver review to the server
        /// </summary>
        /// <param name="driverReview">Request payload</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Driver review</returns>
        public DriverReview CreateDriverReview(DriverReview driverReview, out ResultResponse resultResponse)
        {
            return GetJsonObjectFromAPI<DriverReview>(
                driverReview,
                R4MEInfrastructureSettingsV5.DriverReview,
                HttpMethodType.Post,
                out resultResponse);
        }

        /// <summary>
        ///     Update a driver review.
        /// </summary>
        /// <param name="driverReview">Request payload</param>
        /// <param name="method">Http method</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Driver review</returns>
        public DriverReview UpdateDriverReview(DriverReview driverReview,
            HttpMethodType method,
            out ResultResponse resultResponse)
        {
            if (method != HttpMethodType.Patch && method != HttpMethodType.Put)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The parameter method has an incorect value."}}
                    }
                };

                return null;
            }

            if (driverReview?.RatingId == null)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The parameters doesn't contain parameter RatingId."}}
                    }
                };

                return null;
            }

            return GetJsonObjectFromAPI<DriverReview>(
                driverReview,
                R4MEInfrastructureSettingsV5.DriverReview + "/" + driverReview.RatingId,
                method,
                out resultResponse);
        }

        #endregion

        #region Routes

        /// <summary>Finds candidate insertion positions without changing routes.</summary>
        /// <param name="request">The JSON request, including numeric lat and lng and any optional lookup controls.</param>
        /// <param name="resultResponse">The error response when required coordinates, the request or JSON are invalid.</param>
        /// <returns>The complete insertion-option array, or null on failure or an empty/null response.</returns>
        public JArray FindRouteInsertionPositions(JObject request, out ResultResponse resultResponse)
        {
            foreach (var coordinate in new[] { "lat", "lng" })
            {
                var value = request?[coordinate] as JValue;
                var number = value?.Value;
                if (value == null || (value.Type != JTokenType.Integer && value.Type != JTokenType.Float) ||
                    (number is double doubleValue && (double.IsNaN(doubleValue) || double.IsInfinity(doubleValue))) ||
                    (number is float floatValue && (float.IsNaN(floatValue) || float.IsInfinity(floatValue))))
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "The request must contain finite numeric lat and lng values.", nameof(request)));
                    return null;
                }
            }

            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);
            string json;
            using (var content = new StringContent(request.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(parameters, R4MEInfrastructureSettingsV5.RouteInsertionLookup,
                    HttpMethodType.Post, content, true, out resultResponse, useParameterApiKey: true);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<JArray>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Inserts breaks into existing routes using the supplied break types and thresholds.</summary>
        /// <param name="request">Required route IDs, break definitions and replacement choice.</param>
        /// <param name="resultResponse">The error response when required fields are missing or the request fails.</param>
        /// <returns>The API status, or null when the request fails or the response is null.</returns>
        public StatusResponse InsertRouteBreaks(RouteBreaksRequest request, out ResultResponse resultResponse)
        {
            if (request == null || request.RouteIds == null || request.Breaks == null ||
                !request.ReplaceExistingBreaks.HasValue)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "The request must contain route IDs, breaks and a replacement choice.", nameof(request)));
                return null;
            }

            var breaks = new JArray();
            foreach (var definition in request.Breaks)
            {
                if (definition == null || definition.Type == null || !definition.Duration.HasValue ||
                    definition.Parameters == null)
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "Each break must contain a type, duration and parameters.", nameof(request)));
                    return null;
                }

                breaks.Add(new JObject
                {
                    ["type"] = definition.Type,
                    ["duration"] = definition.Duration.Value,
                    ["params"] = new JArray(definition.Parameters)
                });
            }

            var body = new JObject
            {
                ["route_id"] = new JArray(request.RouteIds),
                ["breaks"] = breaks,
                ["replace_existing_breaks"] = request.ReplaceExistingBreaks.Value
            };
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                return GetJsonObjectFromAPI<StatusResponse>(new GenericParameters(),
                    R4MEInfrastructureSettingsV5.RouteBreaks, HttpMethodType.Post, content,
                    false, out resultResponse, parseWithNewtonJson: true);
        }

        /// <summary>
        ///     Returns the distinct custom data keys used by routes in the authenticated member's organization.
        /// </summary>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The custom data key names, or null when the request fails.</returns>
        public string[] GetRouteCustomDataKeys(out ResultResponse resultResponse)
        {
            return GetJsonObjectFromAPI<string[]>(new GenericParameters(),
                R4MEInfrastructureSettingsV5.RouteCustomDataKeys,
                HttpMethodType.Get,
                false,
                out resultResponse,
                parseWithNewtonJson: true);
        }

        /// <summary>Gets the custom data stored on one route.</summary>
        /// <param name="routeId">The route's 32-character hexadecimal ID.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete custom data object, or null on failure or an empty or JSON-null response.</returns>
        /// <example><code>var customData = manager.GetRouteCustomData(routeId, out var error);</code></example>
        public JObject GetRouteCustomData(string routeId, out ResultResponse resultResponse)
        {
            if (routeId == null || routeId.Length != 32 || !Guid.TryParseExact(routeId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A 32-character hexadecimal route ID is required.", nameof(routeId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.RouteCustomData.Replace("{routeId}", routeId);
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);

            var json = GetJsonObjectFromAPI<string>(parameters, endpoint, HttpMethodType.Get, null, true,
                out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Sets the specified routes to planned status.</summary>
        /// <param name="routeIds">Route IDs to include in the JSON body. The array is not modified.</param>
        /// <param name="resultResponse">The error response when the array is null or the request fails.</param>
        /// <returns>The status collection, or null on failure or a JSON null response.</returns>
        public PlannedRouteStatusResponse SetPlannedRouteStatus(string[] routeIds, out ResultResponse resultResponse)
        {
            if (routeIds == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(routeIds)));
                return null;
            }

            var body = new JObject { ["route_ids"] = new JArray(routeIds) };
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                return GetJsonObjectFromAPI<PlannedRouteStatusResponse>(new GenericParameters(),
                    R4MEInfrastructureSettingsV5.PlannedRouteStatus, HttpMethodType.Post, content,
                    false, out resultResponse, parseWithNewtonJson: true);
        }

        /// <summary>Sets the status of the supplied route destinations.</summary>
        /// <param name="destinationIds">Destination IDs, retained in the supplied order without modification.</param>
        /// <param name="status">One of Skipped, Completed, Failed or Empty, with the published capitalization.</param>
        /// <param name="resultResponse">Input, request or JSON parsing error, if any.</param>
        /// <returns>The complete response object, or null for an empty, JSON-null or failed response.</returns>
        public JObject SetRouteStopStatus(long[] destinationIds, string status, out ResultResponse resultResponse)
        {
            if (destinationIds == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(destinationIds)));
                return null;
            }
            if (status != "Skipped" && status != "Completed" && status != "Failed" && status != "Empty")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Status must be Skipped, Completed, Failed or Empty.", nameof(status)));
                return null;
            }

            var ids = new JArray();
            foreach (var destinationId in destinationIds) ids.Add(destinationId);
            var body = new JObject { ["destination_ids"] = ids, ["status"] = status };
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);
            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(parameters, R4MEInfrastructureSettingsV5.RouteStopStatus,
                    HttpMethodType.Post, content, true, out resultResponse, useParameterApiKey: true);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Gets the current status of a route.</summary>
        /// <param name="routeId">The unescaped route ID; it is encoded as a single path segment.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The route status, or null when the request fails or the API returns null.</returns>
        public RouteStatusResponse GetRouteStatus(string routeId, out ResultResponse resultResponse)
        {
            var url = GetRouteStatusUrl(routeId, R4MEInfrastructureSettingsV5.RouteStatus, out resultResponse);
            if (url == null) return null;

            return GetJsonObjectFromAPI<RouteStatusResponse>(new GenericParameters(),
                url, HttpMethodType.Get, false, out resultResponse, parseWithNewtonJson: true);
        }

        /// <summary>Gets the status history of a route.</summary>
        /// <param name="routeId">The unescaped route ID; it is encoded as a single path segment.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The history envelope, or null when the request fails or the API returns null.</returns>
        public RouteStatusHistoryResponse GetRouteStatusHistory(string routeId, out ResultResponse resultResponse)
        {
            var url = GetRouteStatusUrl(routeId, R4MEInfrastructureSettingsV5.RouteStatusHistory, out resultResponse);
            if (url == null) return null;

            return GetJsonObjectFromAPI<RouteStatusHistoryResponse>(new GenericParameters(),
                url, HttpMethodType.Get, false, out resultResponse, parseWithNewtonJson: true);
        }

        /// <summary>Updates the status of a route using the event coordinates and time.</summary>
        /// <param name="routeId">The unescaped route ID; it is encoded as a single path segment.</param>
        /// <param name="update">The requested status, coordinates and optional Unix timestamp.</param>
        /// <param name="resultResponse">The error response when validation, the request or parsing fails.</param>
        /// <returns>The resulting route status, or null on failure or a null response.</returns>
        public RouteStatusResponse UpdateRouteStatus(string routeId, RouteStatusUpdateRequest update,
            out ResultResponse resultResponse)
        {
            var url = GetRouteStatusUrl(routeId, R4MEInfrastructureSettingsV5.RouteStatus, out resultResponse);
            if (url == null) return null;
            if (update == null || string.IsNullOrWhiteSpace(update.Status))
            {
                resultResponse = BuildErrorResponse(new ArgumentException("A route status is required.", nameof(update)));
                return null;
            }
            if (double.IsNaN(update.Latitude) || double.IsInfinity(update.Latitude) ||
                double.IsNaN(update.Longitude) || double.IsInfinity(update.Longitude))
            {
                resultResponse = BuildErrorResponse(new ArgumentException("Route coordinates must be finite numbers.", nameof(update)));
                return null;
            }

            var body = new JObject
            {
                ["status"] = update.Status,
                ["lat"] = update.Latitude,
                ["lng"] = update.Longitude,
                ["event_timestamp"] = update.EventTimestamp.HasValue
                    ? new JValue(update.EventTimestamp.Value)
                    : JValue.CreateNull()
            };

            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                return GetJsonObjectFromAPI<RouteStatusResponse>(new GenericParameters(), url, HttpMethodType.Post,
                    content, false, out resultResponse, parseWithNewtonJson: true);
            }
        }

        /// <summary>Requests a rollback to the previous status of a route.</summary>
        /// <param name="routeId">The unescaped route ID; it is encoded as a single path segment.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The resulting route status, or null on failure or a null response.</returns>
        public RouteStatusResponse RollbackRouteStatus(string routeId, out ResultResponse resultResponse)
        {
            var url = GetRouteStatusUrl(routeId, R4MEInfrastructureSettingsV5.RouteStatusRollback, out resultResponse);
            if (url == null) return null;

            return GetJsonObjectFromAPI<RouteStatusResponse>(new GenericParameters(),
                url, HttpMethodType.Get, false, out resultResponse, parseWithNewtonJson: true);
        }

        private static string GetRouteStatusUrl(string routeId, string urlTemplate, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeId == "." || routeId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException("A route ID other than a dot segment is required.", nameof(routeId)));
                return null;
            }

            resultResponse = null;
            return urlTemplate.Replace("{routeId}", Uri.EscapeDataString(routeId));
        }

        /// <summary>Gets a page of directions from the V5 route directions endpoint.</summary>
        /// <param name="routeId">The route's 32-character hexadecimal ID.</param>
        /// <param name="parameters">Optional cursor and page limit. Null uses the service defaults.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The direction rows and cursor, or null on failure or an empty/null response.</returns>
        public RouteDirectionsResponse GetRouteDirections(string routeId, RouteDirectionsParameters parameters,
            out ResultResponse resultResponse)
        {
            if (routeId == null || routeId.Length != 32 || !Guid.TryParseExact(routeId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A 32-character hexadecimal route ID is required.", nameof(routeId)));
                return null;
            }
            var request = new GenericParameters();
            if (parameters != null)
            {
                if (parameters.Cursor.HasValue && parameters.Cursor.Value < 0)
                {
                    resultResponse = BuildErrorResponse(new ArgumentOutOfRangeException(nameof(parameters), "Cursor must be at least 0."));
                    return null;
                }
                if (parameters.Limit.HasValue && (parameters.Limit.Value < 1 || parameters.Limit.Value > 300))
                {
                    resultResponse = BuildErrorResponse(new ArgumentOutOfRangeException(nameof(parameters), "Limit must be between 1 and 300."));
                    return null;
                }
                if (parameters.Cursor.HasValue)
                    request.ParametersCollection.Add("cursor", parameters.Cursor.Value.ToString(CultureInfo.InvariantCulture));
                if (parameters.Limit.HasValue)
                    request.ParametersCollection.Add("limit", parameters.Limit.Value.ToString(CultureInfo.InvariantCulture));
            }

            var endpoint = R4MEInfrastructureSettingsV5.RouteDirections.Replace("{routeId}", Uri.EscapeDataString(routeId));
            var json = GetStringResponseFromAPI(request, endpoint, HttpMethodType.Get, out resultResponse);
            if (json == null) return null;
            try
            {
                return JsonConvert.DeserializeObject<RouteDirectionsResponse>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Exports a V5 route in the requested file format.</summary>
        /// <param name="routeId">The route ID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when validation or the request fails.</param>
        /// <param name="format">The Route4Me export format. Defaults to CSV.</param>
        /// <param name="allCustomFields">Whether to include all custom fields.</param>
        /// <param name="columns">The selected column names. Null leaves the selection to Route4Me.</param>
        /// <returns>The original export bytes, or null on failure.</returns>
        public byte[] ExportRoute(string routeId, out ResultResponse resultResponse, string format = "csv",
            bool allCustomFields = true, IEnumerable<string> columns = null)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeId == "." || routeId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A route ID other than a dot segment is required.", nameof(routeId)));
                return null;
            }

            if (string.IsNullOrWhiteSpace(format))
            {
                resultResponse = BuildErrorResponse(new ArgumentException("An export format is required.", nameof(format)));
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                resultResponse = BuildErrorResponse(new InvalidOperationException("A Route4Me API key is required."));
                return null;
            }

            var result = Task.Run(() => ExportRouteAsync(routeId, format, allCustomFields, columns))
                .GetAwaiter().GetResult();
            resultResponse = result.Item2;
            return result.Item1;
        }

        private async Task<Tuple<byte[], ResultResponse>> ExportRouteAsync(string routeId, string format,
            bool allCustomFields, IEnumerable<string> columns)
        {
            try
            {
                var endpoint = R4MEInfrastructureSettingsV5.RouteExport.Replace("{routeId}", Uri.EscapeDataString(routeId));
                var body = new JObject { ["format"] = format, ["all_custom_fields"] = allCustomFields };
                if (columns != null) body["columns"] = new JArray(columns);

                var client = _routeExportClient ?? RouteExportClient.Value;
                using (var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
                using (var request = new HttpRequestMessage(HttpMethod.Post, endpoint))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _mApiKey);
                    request.Headers.Accept.ParseAdd("application/json, */*;q=0.8");
                    request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");

                    using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                        deadline.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                            return Tuple.Create((byte[])null, BuildErrorResponse(new HttpRequestException(
                                "Route export request failed (HTTP " + status + ").")));
                        }

                        if (response.Content == null) return Tuple.Create(Array.Empty<byte>(), (ResultResponse)null);

                        using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (var buffer = new MemoryStream())
                        {
                            await stream.CopyToAsync(buffer, 81920, deadline.Token).ConfigureAwait(false);
                            return Tuple.Create(buffer.ToArray(), (ResultResponse)null);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create((byte[])null, BuildErrorResponse(new TimeoutException(
                    "Route export request was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create((byte[])null, BuildErrorResponse(new HttpRequestException("Route export request failed.")));
            }
        }

        /// <summary>Submits an asynchronous location export job.</summary>
        /// <param name="request">The explicit JSON request, including any location filters and export options.</param>
        /// <param name="resultResponse">The request error, if any.</param>
        /// <returns>The submission acknowledgment, or null on failure.</returns>
        public LocationExportSubmissionResponse ExportLocations(JObject request, out ResultResponse resultResponse)
        {
            if (request == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(request)));
                return null;
            }

            var reply = Task.Run(() => ExportLocationsAsync(request)).GetAwaiter().GetResult();
            resultResponse = reply.Item2;
            return reply.Item1;
        }

        private async Task<Tuple<LocationExportSubmissionResponse, ResultResponse>> ExportLocationsAsync(JObject request)
        {
            const string requestName = "Location export submission request";
            try
            {
                var query = string.IsNullOrEmpty(_mApiKey) ? string.Empty : "?api_key=" + Uri.EscapeDataString(_mApiKey);
                var path = new Uri(R4MEInfrastructureSettingsV5.ContactHost + "/locations/export" + query).PathAndQuery;
                var client = _routeExportClient ?? RouteExportClient.Value;

                using (var content = new StringContent(request.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var response = await client.PostWithTimeoutAsync(path, content).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                        var error = BuildErrorResponse(new HttpRequestException(requestName + " failed (HTTP " + status + ")."));
                        error.Code = (int)response.StatusCode;
                        return Tuple.Create<LocationExportSubmissionResponse, ResultResponse>(null, error);
                    }

                    var rawBody = response.Content == null
                        ? Array.Empty<byte>()
                        : await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    return Tuple.Create<LocationExportSubmissionResponse, ResultResponse>(
                        new LocationExportSubmissionResponse(response, rawBody), null);
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<LocationExportSubmissionResponse, ResultResponse>(null,
                    BuildErrorResponse(new TimeoutException(requestName + " was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<LocationExportSubmissionResponse, ResultResponse>(null,
                    BuildErrorResponse(new HttpRequestException(requestName + " failed.")));
            }
        }

        public DataObjectRoute[] GetRoutes(RouteParametersQuery routeParameters, out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute[]>(routeParameters,
                R4MEInfrastructureSettingsV5.Routes,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        /// <summary>Gets a page of routes that match the supplied filters.</summary>
        /// <param name="request">Optional JSON filters, sorting, grouping and pagination. Null sends an empty object.</param>
        /// <param name="resultResponse">The request or response parsing error, if any.</param>
        /// <returns>The complete route list, including data, links and pagination metadata.</returns>
        public JObject GetRoutesList(JObject request, out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);

            var body = request?.ToString(Formatting.None) ?? "{}";
            string json;
            using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(parameters, R4MEInfrastructureSettingsV5.RoutesList,
                    HttpMethodType.Post, content, true, out resultResponse, useParameterApiKey: true);
            return ReadV5JsonObject(json, ref resultResponse);
        }

        /// <summary>Gets routes from the legacy V5 Web API using limit and offset pagination.</summary>
        /// <param name="limit">The optional number of routes to request.</param>
        /// <param name="offset">The optional number of routes to skip.</param>
        /// <param name="resultResponse">The request or response parsing error, if any.</param>
        /// <returns>The complete route list, including data, links and pagination metadata.</returns>
        /// <example><code>var page = manager.GetLegacyWebApiRoutes(10, 0, out var error);</code></example>
        public JObject GetLegacyWebApiRoutes(uint? limit, uint? offset, out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);
            if (limit.HasValue)
                parameters.ParametersCollection.Add("limit", limit.Value.ToString(CultureInfo.InvariantCulture));
            if (offset.HasValue)
                parameters.ParametersCollection.Add("offset", offset.Value.ToString(CultureInfo.InvariantCulture));

            var json = GetJsonObjectFromAPI<string>(parameters, R4MEInfrastructureSettingsV5.LegacyWebApiRoutes,
                HttpMethodType.Get, null, true, out resultResponse, useParameterApiKey: true);
            return ReadV5JsonObject(json, ref resultResponse);
        }

        private static JObject ReadV5JsonObject(string json, ref ResultResponse resultResponse)
        {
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Gets a V5.1 page of routes filtered by schedule or creation date and timezone.</summary>
        /// <param name="request">Optional JSON filters, timezone, sorting and pagination. Null sends an empty object.</param>
        /// <param name="resultResponse">The request or response parsing error, if any.</param>
        /// <returns>The complete route page, including data, links and pagination metadata.</returns>
        public JObject GetRoutesByDateTimeZone(JObject request, out ResultResponse resultResponse)
        {
            const string endpoint = "https://wh.route4me.com/modules/api/v5.1/routes";
            var json = SendV5JsonBodyForText(request ?? new JObject(), endpoint, HttpMethodType.Post, out resultResponse);
            return ReadV5JsonObject(json, ref resultResponse);
        }

        public DataObjectRoute[] GetAllRoutesWithPagination(RouteParametersQuery routeParameters,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute[]>(routeParameters,
                R4MEInfrastructureSettingsV5.RoutesPaginate,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        public DataObjectRoute[] GetPaginatedRouteListWithoutElasticSearch(RouteParametersQuery routeParameters,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute[]>(routeParameters,
                R4MEInfrastructureSettingsV5.RoutesFallbackPaginate,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Retrieves route datatable results from the fallback endpoint without ElasticSearch.
        /// </summary>
        /// <remarks>
        ///     The historical name is retained for compatibility. Use
        ///     <see cref="GetRouteDataTableWithoutElasticSearch"/> for the same fallback behavior,
        ///     or <see cref="GetRouteDatatableWithElasticSearch"/> for the ElasticSearch endpoint.
        /// </remarks>
        /// <param name="routeFilterParameters">Route filters and pagination parameters.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The matching routes.</returns>
        public DataObjectRoute[] GetRouteDataTableWithElasticSearch(
            RouteFilterParameters routeFilterParameters,
            out ResultResponse resultResponse)
        {
            return GetRouteDataTableWithoutElasticSearch(routeFilterParameters, out resultResponse);
        }

        /// <summary>
        ///     Retrieves route datatable results from the fallback endpoint without ElasticSearch.
        /// </summary>
        /// <param name="routeFilterParameters">Route filters and pagination parameters.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The matching routes.</returns>
        public DataObjectRoute[] GetRouteDataTableWithoutElasticSearch(
            RouteFilterParameters routeFilterParameters,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute[]>(
                routeFilterParameters,
                R4MEInfrastructureSettingsV5.RoutesFallbackDatatable,
                HttpMethodType.Post,
                out resultResponse);

            return result;
        }

        /// <summary>Gets the complete JSON receipt from the V5 fallback route datatable.</summary>
        /// <param name="routeFilterParameters">The existing route filters and pagination parameters.</param>
        /// <param name="resultResponse">The input, request or response parsing error, if any.</param>
        /// <returns>The complete JSON value, including an object envelope or a bare array.
        /// Empty or JSON-null responses return null.</returns>
        /// <remarks>Uses the same filter body and fallback endpoint as
        /// <see cref="GetRouteDataTableWithoutElasticSearch"/>. The manager's API key supplies authentication.
        /// Date-like strings, numeric IDs and additional response fields are retained.
        /// The request has a five-minute deadline and does not follow redirects or use cookies.
        /// Errors do not include response bodies or exception details.</remarks>
        public JToken GetRouteDataTableWithoutElasticSearchRaw(
            RouteFilterParameters routeFilterParameters, out ResultResponse resultResponse)
        {
            if (routeFilterParameters == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentException("Route filter parameters are required."));
                return null;
            }

            var response = Task.Run(() => ReadRouteFallbackReceiptAsync(routeFilterParameters))
                .GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<JToken, ResultResponse>> ReadRouteFallbackReceiptAsync(
            RouteFilterParameters routeFilterParameters)
        {
            try
            {
                var parameters = new GenericParameters();
                if (routeFilterParameters.ParametersCollection != null)
                    parameters.ParametersCollection.Add(routeFilterParameters.ParametersCollection);
                parameters.ParametersCollection.Remove("api_key");
                if (!string.IsNullOrEmpty(_mApiKey))
                    parameters.ParametersCollection.Add("api_key", _mApiKey);

                var body = R4MeUtils.SerializeObjectToJson(routeFilterParameters);
                var endpoint = R4MEInfrastructureSettingsV5.RoutesFallbackDatatable + parameters.Serialize();
                var client = _routeExportClient ?? RouteExportClient.Value;
                using (var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
                using (var request = new HttpRequestMessage(HttpMethod.Post, endpoint))
                {
                    request.Content = new StringContent(body);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    using (var response = await client.SendAsync(request, deadline.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            var status = (int)response.StatusCode;
                            var error = BuildErrorResponse(new HttpRequestException(
                                "Fallback route datatable request failed (HTTP " +
                                status.ToString(CultureInfo.InvariantCulture) + ")."));
                            error.Code = status;
                            return Tuple.Create((JToken)null, error);
                        }

                        var json = response.Content == null ? null :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (string.IsNullOrWhiteSpace(json))
                            return Tuple.Create<JToken, ResultResponse>(null, null);
                        try
                        {
                            var receipt = JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                            {
                                DateParseHandling = DateParseHandling.None,
                                FloatParseHandling = FloatParseHandling.Decimal
                            });
                            return Tuple.Create(receipt?.Type == JTokenType.Null ? null : receipt, (ResultResponse)null);
                        }
                        catch (JsonException)
                        {
                            return Tuple.Create((JToken)null, BuildErrorResponse(new JsonException(
                                "Fallback route datatable response was not valid JSON.")));
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create((JToken)null, BuildErrorResponse(new TimeoutException(
                    "Fallback route datatable request was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create((JToken)null, BuildErrorResponse(new HttpRequestException(
                    "Fallback route datatable request failed.")));
            }
        }

        /// <summary>
        ///     Retrieves route datatable results from the ElasticSearch endpoint.
        /// </summary>
        /// <param name="routeFilterParameters">Route filters and pagination parameters.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The matching routes.</returns>
        public DataObjectRoute[] GetRouteDatatableWithElasticSearch(
            RouteFilterParameters routeFilterParameters,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute[]>(
                routeFilterParameters,
                R4MEInfrastructureSettingsV5.RoutesDatatable,
                HttpMethodType.Post,
                out resultResponse);

            return result;
        }

        public DataObjectRoute[] GetRouteListWithoutElasticSearch(RouteParametersQuery routeParameters,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<DataObjectRoute[]>(routeParameters,
                R4MEInfrastructureSettingsV5.RoutesFallback,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        public RouteDuplicateResponse DuplicateRoute(string[] routeIDs, out ResultResponse resultResponse)
        {
            var duplicateParameter = new Dictionary<string, string[]>
            {
                {
                    "duplicate_routes_id", routeIDs
                }
            };

            var duplicateParameterJsonString = R4MeUtils.SerializeObjectToJson(duplicateParameter, true);

            var content = new StringContent(duplicateParameterJsonString, Encoding.UTF8, "application/json");

            var genParams = new RouteParametersQuery();

            var result = GetJsonObjectFromAPI<RouteDuplicateResponse>(
                genParams,
                R4MEInfrastructureSettingsV5.RoutesDuplicate,
                HttpMethodType.Post,
                content,
                out resultResponse);

            return result;
        }

        public RoutesDeleteResponse DeleteRoutes(string[] routeIds, out ResultResponse resultResponse)
        {
            if (routeIds == null)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The route IDs are not specified."}}
                    }
                };
                return null;
            }

            var str_route_ids = "";

            foreach (var routeId in routeIds)
            {
                if (str_route_ids.Length > 0) str_route_ids += ",";
                str_route_ids += routeId;
            }

            var genericParameters = new GenericParameters();

            genericParameters.ParametersCollection.Add("route_id", str_route_ids);

            var response = GetJsonObjectFromAPI<RoutesDeleteResponse>(genericParameters,
                R4MEInfrastructureSettingsV5.Routes,
                HttpMethodType.Delete,
                out resultResponse);

            return response;
        }

        /// <summary>Replaces the entire custom-data map of a V5 route.</summary>
        /// <param name="routeId">The 32-character hexadecimal route ID.</param>
        /// <param name="customData">The desired string map. Omitted keys are removed, and an empty map clears it.</param>
        /// <param name="resultResponse">The error response when input, the request or JSON response is invalid.</param>
        /// <returns>The complete saved custom-data object, or null on failure or an empty response.</returns>
        public JObject ReplaceRouteCustomData(string routeId, IReadOnlyDictionary<string, string> customData,
            out ResultResponse resultResponse)
        {
            if (routeId == null || routeId.Length != 32 || !Guid.TryParseExact(routeId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A 32-character hexadecimal route ID is required.", nameof(routeId)));
                return null;
            }

            if (customData == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(customData)));
                return null;
            }

            var body = new JObject();
            foreach (var field in customData)
            {
                if (field.Value == null)
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "Route custom data values must be strings.", nameof(customData)));
                    return null;
                }
                body.Add(field.Key, field.Value);
            }

            var endpoint = R4MEInfrastructureSettingsV5.Routes + "/" + routeId + "/custom-data";
            var json = SendV5JsonBodyForText(body, endpoint, HttpMethodType.Put, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Requests clearing all custom data for a route using one null-valued field.</summary>
        /// <param name="routeId">The 32-character hexadecimal route ID.</param>
        /// <param name="fieldName">The explicit field name to send with a JSON null value.</param>
        /// <param name="resultResponse">A fixed error description for invalid input or a failed request.</param>
        /// <returns>The complete custom-data response object, or null when unavailable.</returns>
        public JObject ClearRouteCustomData(string routeId, string fieldName, out ResultResponse resultResponse)
        {
            if (routeId == null || routeId.Length != 32 || !Guid.TryParseExact(routeId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException("A 32-character hexadecimal route ID is required."));
                return null;
            }
            if (string.IsNullOrWhiteSpace(fieldName) || string.IsNullOrWhiteSpace(_mApiKey))
            {
                resultResponse = BuildErrorResponse(new ArgumentException("A custom-data field name and Route4Me API key are required."));
                return null;
            }

            var result = Task.Run(() => ClearRouteCustomDataAsync(routeId, fieldName)).GetAwaiter().GetResult();
            resultResponse = result.Item2;
            return result.Item1;
        }

        private async Task<Tuple<JObject, ResultResponse>> ClearRouteCustomDataAsync(string routeId, string fieldName)
        {
            try
            {
                var endpoint = R4MEInfrastructureSettingsV5.Routes + "/" + routeId + "/custom-data?api_key=" +
                    Uri.EscapeDataString(_mApiKey);
                var body = new JObject { [fieldName] = JValue.CreateNull() };
                var client = _routeExportClient ?? RouteExportClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Put, endpoint))
                {
                    request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            var status = (int)response.StatusCode;
                            var error = BuildErrorResponse(new HttpRequestException("Route custom-data clear request failed (HTTP " +
                                status.ToString(CultureInfo.InvariantCulture) + ")."));
                            error.Code = status;
                            return Tuple.Create<JObject, ResultResponse>(null, error);
                        }

                        var text = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return Tuple.Create(JsonConvert.DeserializeObject<JObject>(text, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        }), (ResultResponse)null);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, ResultResponse>(null, BuildErrorResponse(new InvalidOperationException(
                    "Route custom-data clear response was not a JSON object.")));
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, ResultResponse>(null, BuildErrorResponse(new TimeoutException(
                    "Route custom-data clear request was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, ResultResponse>(null, BuildErrorResponse(new HttpRequestException(
                    "Route custom-data clear request failed.")));
            }
        }

        /// <summary>Retrieves custom data for multiple routes in one request.</summary>
        /// <param name="routeIds">The route IDs to look up.</param>
        /// <param name="resultResponse">The error response when validation, the request or response parsing fails.</param>
        /// <returns>The custom data keyed by route ID, or null when the request fails.</returns>
        public RouteCustomDataCollection GetBulkRouteCustomData(string[] routeIds, out ResultResponse resultResponse)
        {
            if (routeIds == null || routeIds.Length == 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException("The routeIds array is null or empty"));
                return null;
            }

            var body = new Dictionary<string, string[]> { { "route_ids", routeIds } };
            using (var content = new StringContent(R4MeUtils.SerializeObjectToJson(body, true), Encoding.UTF8, "application/json"))
            {
                var json = GetJsonObjectFromAPI<string>(new GenericParameters(),
                    R4MEInfrastructureSettingsV5.RouteCustomDataBulk,
                    HttpMethodType.Post, content, true, out resultResponse);
                if (json == null) return null;

                try
                {
                    return JsonConvert.DeserializeObject<RouteCustomDataCollection>(json, new JsonSerializerSettings
                    {
                        ContractResolver = new DataContractResolver(),
                        DateParseHandling = DateParseHandling.None
                    });
                }
                catch (JsonException exception)
                {
                    resultResponse = BuildErrorResponse(exception);
                    return null;
                }
            }
        }

        public RouteDataTableConfigResponse GetRouteDataTableConfig(out ResultResponse resultResponse)
        {
            var genericParameters = new GenericParameters();

            var result = GetJsonObjectFromAPI<RouteDataTableConfigResponse>(genericParameters,
                R4MEInfrastructureSettingsV5.RoutesDatatableConfig,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        public RouteDataTableConfigResponse GetRouteDataTableFallbackConfig(out ResultResponse resultResponse)
        {
            var genericParameters = new GenericParameters();

            var result = GetJsonObjectFromAPI<RouteDataTableConfigResponse>(genericParameters,
                R4MEInfrastructureSettingsV5.RoutesDatatableConfigFallback,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     You can update a route in two ways:
        ///     1. Modify existing route and put in this function the route object as parameter.
        ///     2. Create an empty route object and assign values to the parameters:
        ///     - RouteID;
        ///     - Parameters (optional);
        ///     - Addresses (Optional).
        /// </summary>
        /// <param name="route">Route object</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Updated route</returns>
        [Obsolete("Will be finished after implementing Route Destinations API")]
        public DataObjectRoute UpdateRoute(DataObjectRoute route, out ResultResponse resultResponse)
        {
            var routeQueryParams = new RouteParametersQuery();

            routeQueryParams.RouteId = route.RouteID;

            if (route.Parameters != null) routeQueryParams.Parameters = route.Parameters;

            if (route.Addresses != null && route.Addresses.Length > 0) routeQueryParams.Addresses = route.Addresses;

            var response = GetJsonObjectFromAPI<DataObjectRoute>(
                routeQueryParams,
                R4MEInfrastructureSettingsV5.Routes,
                HttpMethodType.Put,
                out resultResponse);

            return response;
        }

        #endregion

        #region Recurring Schedule Update

        /// <summary>Updates an existing recurring schedule with the supplied JSON object.</summary>
        /// <param name="scheduleUid">The schedule UID, sent as one escaped path segment.</param>
        /// <param name="changes">The update body. Its schedule representation and optional values are preserved.</param>
        /// <param name="resultResponse">Input, request or JSON parsing error, if any.</param>
        /// <returns>The complete response object, or null for an empty, JSON-null or failed response.</returns>
        public JObject UpdateSchedule(string scheduleUid, JObject changes, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(scheduleUid) || scheduleUid == "." || scheduleUid == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A schedule UID other than a dot segment is required.", nameof(scheduleUid)));
                return null;
            }
            if (changes == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(changes)));
                return null;
            }

            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);
            var endpoint = R4MEInfrastructureSettingsV5.RecurringSchedules + "/" + Uri.EscapeDataString(scheduleUid);
            string json;
            using (var content = new StringContent(changes.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(parameters, endpoint, HttpMethodType.Put,
                    content, true, out resultResponse, useParameterApiKey: true);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Recurring Master Route Creation

        /// <summary>
        ///     Creates a recurring master route from the supplied JSON object.
        ///     Preserves the complete status/data response without unwrapping it.
        /// </summary>
        /// <param name="request">The recurring master-route request, including its supplied schedule representation.</param>
        /// <param name="resultResponse">Input, request or JSON parsing error, if any.</param>
        /// <returns>The complete response object, or null for an empty, JSON-null or failed response.</returns>
        public JObject CreateRecurringMasterRoute(JObject request, out ResultResponse resultResponse)
        {
            if (request == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(request)));
                return null;
            }

            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);

            string json;
            using (var content = new StringContent(request.ToString(Formatting.None),
                Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(parameters,
                    R4MEInfrastructureSettingsV5.RecurringMasterRoutes, HttpMethodType.Post,
                    content, true, out resultResponse, useParameterApiKey: true);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Schedule Creation

        /// <summary>Creates a route schedule assignment from the supplied JSON object.</summary>
        /// <param name="request">The route_id and schedule_uid strings, with any optional assignment fields.</param>
        /// <param name="resultResponse">The error response when the request or JSON is invalid.</param>
        /// <returns>The complete response object, including the data array and additional fields.</returns>
        public JObject CreateRouteSchedule(JObject request, out ResultResponse resultResponse)
        {
            if (request == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(request)));
                return null;
            }
            foreach (var field in new[] { "route_id", "schedule_uid" })
            {
                if (request[field]?.Type != JTokenType.String)
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "The " + field + " string is required.", nameof(request)));
                    return null;
                }
            }

            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);
            string json;
            using (var content = new StringContent(request.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(parameters, R4MEInfrastructureSettingsV5.RecurringRouteSchedules,
                    HttpMethodType.Post, content, true, out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Schedule Update

        /// <summary>Updates the schedule assignment for an existing route.</summary>
        /// <param name="routeId">A nonempty route ID, encoded as one path segment.</param>
        /// <param name="changes">The JSON fields to send, such as schedule_uid, member_id and vehicle_id.</param>
        /// <param name="resultResponse">The error response when the ID, payload, request or JSON is invalid.</param>
        /// <returns>The complete response object, including its data array and additional fields.</returns>
        /// <remarks>Only supplied fields are sent. Explicit nulls and zero values are preserved.</remarks>
        public JObject UpdateRouteSchedule(string routeId, JObject changes, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeId == "." || routeId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A route ID other than a dot segment is required.", nameof(routeId)));
                return null;
            }
            if (changes == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(changes),
                    "Route schedule changes are required."));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.RecurringRouteSchedules + "/" + Uri.EscapeDataString(routeId);
            var payload = changes.ToString(Formatting.None);
            string json;
            using (var content = new StringContent(payload, Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, HttpMethodType.Put,
                    content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Schedule Items Deletion

        /// <summary>Deletes the schedule items for the specified route.</summary>
        /// <param name="routeId">The route ID, sent as one escaped path segment.</param>
        /// <param name="resultResponse">Input, request or JSON parsing error, if any.</param>
        /// <returns>The complete response object, or null for an empty, JSON-null or failed response.</returns>
        public JObject DeleteRouteScheduleItems(string routeId, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeId == "." || routeId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A route ID other than a dot segment is required.", nameof(routeId)));
                return null;
            }

            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);
            var endpoint = R4MEInfrastructureSettingsV5.RecurringRouteSchedules + "/" +
                Uri.EscapeDataString(routeId) + "/items";
            string json;
            using (var content = new ByteArrayContent(Array.Empty<byte>()))
            {
                json = GetJsonObjectFromAPI<string>(parameters, endpoint, HttpMethodType.Delete,
                    content, true, out resultResponse, useParameterApiKey: true);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Schedule Preview

        /// <summary>Gets a route schedule preview for the supplied date window.</summary>
        /// <param name="routeId">A nonempty route ID, encoded as one path segment.</param>
        /// <param name="start">Start date as YYYY-MM-DD; null omits the query parameter.</param>
        /// <param name="end">End date as YYYY-MM-DD; null omits the query parameter.</param>
        /// <param name="resultResponse">The error response when the ID, request or JSON is invalid.</param>
        /// <returns>The complete preview object, including version, dates and additional server fields.</returns>
        public JObject GetRouteSchedulePreview(string routeId, string start, string end,
            out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeId == "." || routeId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A route ID other than a dot segment is required.", nameof(routeId)));
                return null;
            }

            var parameters = new GenericParameters();
            if (start != null) parameters.ParametersCollection.Add("start", start);
            if (end != null) parameters.ParametersCollection.Add("end", end);
            var endpoint = R4MEInfrastructureSettingsV5.RecurringRouteSchedules + "/" +
                Uri.EscapeDataString(routeId) + "/preview";
            var json = GetStringResponseFromAPI(parameters, endpoint, HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Schedule Deletion

        /// <summary>Deletes the schedule assignment for the specified route.</summary>
        /// <param name="routeId">A nonempty route ID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the ID, request or JSON is invalid.</param>
        /// <returns>The complete status object, a returned Boolean under status, or null for an empty response.</returns>
        public JObject DeleteRouteSchedule(string routeId, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeId == "." || routeId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A route ID other than a dot segment is required.", nameof(routeId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.RecurringRouteSchedules + "/" + Uri.EscapeDataString(routeId);
            string json;
            // Explicit empty content prevents the shared DELETE helper from serializing a JSON body.
            using (var content = new ByteArrayContent(Array.Empty<byte>()))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, HttpMethodType.Delete,
                    content, true, out resultResponse);
            }
            if (json == null) return null;

            var status = json.Trim();
            if (status == "true" || status == "false")
                return new JObject { ["status"] = status == "true" };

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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Schedule Lookup

        /// <summary>Gets the recurring schedule assignment for a route.</summary>
        /// <param name="routeId">A nonempty route ID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the ID, request or JSON is invalid.</param>
        /// <returns>The complete data envelope containing route assignments and their nested schedule definitions.</returns>
        public JObject GetRouteSchedule(string routeId, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeId == "." || routeId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A route ID other than a dot segment is required.", nameof(routeId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.RecurringRouteSchedules + "/" + Uri.EscapeDataString(routeId);
            var json = GetStringResponseFromAPI(new GenericParameters(), endpoint, HttpMethodType.Get,
                out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Schedule Replacement

        /// <summary>Replaces a route schedule using the supplied JSON body.</summary>
        /// <param name="routeId">A nonempty route ID, encoded as one path segment.</param>
        /// <param name="replacement">The replacement payload. The published request encodes schedule as a JSON string.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete returned data envelope, or null on failure or an empty/null response.</returns>
        public JObject ReplaceRouteSchedule(string routeId, JObject replacement, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeId == "." || routeId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A route ID other than a dot segment is required.", nameof(routeId)));
                return null;
            }
            if (replacement == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(replacement)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.RecurringRouteSchedules + "/replace/" + Uri.EscapeDataString(routeId);
            string json;
            using (var content = new StringContent(replacement.ToString(Formatting.None),
                Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, HttpMethodType.Put,
                    content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Schedule Copies

        /// <summary>Reads the routes copied from a scheduled route; this operation does not create copies.</summary>
        /// <param name="routeId">The parent route ID, sent as route_id. Null omits the field.</param>
        /// <param name="scheduleId">The schedule ID, sent as schedule_id. Null omits the field.</param>
        /// <param name="routeDate">The route date as YYYY-MM-DD, sent unchanged. Null omits the field.</param>
        /// <param name="resultResponse">The error response when the request or JSON is invalid.</param>
        /// <returns>The complete parent_route_id and scheduled_routes response, including additional fields.</returns>
        public JObject GetRouteScheduleCopies(string routeId, string scheduleId, string routeDate,
            out ResultResponse resultResponse)
        {
            var body = new JObject();
            if (routeId != null) body["route_id"] = routeId;
            if (scheduleId != null) body["schedule_id"] = scheduleId;
            if (routeDate != null) body["route_date"] = routeDate;

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.RouteScheduleCopies,
                    HttpMethodType.Post, content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Looks up scheduled route copies using the published schedule_uid request.</summary>
        /// <param name="routeId">The route ID string, sent as supplied.</param>
        /// <param name="scheduleUid">The schedule UID string, sent as schedule_uid.</param>
        /// <param name="routeDate">The route date string, sent as supplied.</param>
        /// <param name="resultResponse">The error response if the request fails.</param>
        /// <returns>The original body bytes for HTTP 200, 201, 202 or 204, or null on failure.</returns>
        public byte[] GetScheduledRouteCopiesByUid(string routeId, string scheduleUid, string routeDate,
            out ResultResponse resultResponse)
        {
            if (routeId == null || scheduleUid == null || routeDate == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Supply route ID, schedule UID and route date as strings."));
                return null;
            }
            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                resultResponse = BuildErrorResponse(new InvalidOperationException("A Route4Me API key is required."));
                return null;
            }

            try
            {
                var result = Task.Run(() => GetScheduledRouteCopiesByUidAsync(routeId, scheduleUid, routeDate))
                    .GetAwaiter().GetResult();
                resultResponse = result.Item2;
                return result.Item1;
            }
            catch (OperationCanceledException)
            {
                resultResponse = BuildErrorResponse(new TimeoutException(
                    "Scheduled route copies by UID request was canceled or timed out."));
                return null;
            }
            catch (Exception)
            {
                resultResponse = BuildErrorResponse(new HttpRequestException(
                    "Scheduled route copies by UID request failed."));
                return null;
            }
        }

        private async Task<Tuple<byte[], ResultResponse>> GetScheduledRouteCopiesByUidAsync(string routeId,
            string scheduleUid, string routeDate)
        {
            var query = new GenericParameters();
            query.ParametersCollection.Add("api_key", _mApiKey);
            var endpoint = R4MEInfrastructureSettingsV5.RouteScheduleCopies + query.Serialize();
            var body = new JObject
            {
                ["route_id"] = routeId,
                ["schedule_uid"] = scheduleUid,
                ["route_date"] = routeDate
            };
            var client = _routeExportClient ?? RouteExportClient.Value;

            using (var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
            using (var request = new HttpRequestMessage(HttpMethod.Post, endpoint))
            {
                request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                    deadline.Token).ConfigureAwait(false))
                {
                    switch (response.StatusCode)
                    {
                        case HttpStatusCode.OK:
                        case HttpStatusCode.Created:
                        case HttpStatusCode.Accepted:
                        case HttpStatusCode.NoContent:
                            break;
                        default:
                            var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                            return Tuple.Create((byte[])null, BuildErrorResponse(new HttpRequestException(
                                "Scheduled route copies by UID request failed (HTTP " + status + ").")));
                    }

                    if (response.Content == null) return Tuple.Create(Array.Empty<byte>(), (ResultResponse)null);

                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var buffer = new MemoryStream())
                    {
                        await stream.CopyToAsync(buffer, 81920, deadline.Token).ConfigureAwait(false);
                        return Tuple.Create(buffer.ToArray(), (ResultResponse)null);
                    }
                }
            }
        }

        #endregion

        #region Route Destinations

        /// <summary>Computes a visit sequence for the supplied coordinates.</summary>
        /// <param name="coordinates">A nonempty array of objects with lat and lng values, in input order.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete response object, or null on failure or an empty or JSON-null response.</returns>
        /// <example>
        /// <code>
        /// var coordinates = new JArray(
        ///     new JObject { ["lat"] = 40.76, ["lng"] = -73.97 },
        ///     new JObject { ["lat"] = 40.77, ["lng"] = -73.96 },
        ///     new JObject { ["lat"] = 40.78, ["lng"] = -73.97 });
        /// var sequence = manager.GetDestinationSequence(coordinates, out var error);
        /// </code>
        /// </example>
        public JObject GetDestinationSequence(JArray coordinates, out ResultResponse resultResponse)
        {
            if (coordinates == null || coordinates.Count == 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A nonempty coordinates array is required.", nameof(coordinates)));
                return null;
            }

            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);
            var body = new JObject { ["coordinates"] = coordinates.DeepClone() };
            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(parameters, R4MEInfrastructureSettingsV5.RouteDestinationsSequence,
                    HttpMethodType.Post, content, true, out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Marks one route destination as visited using the published V5 PUT request.</summary>
        /// <param name="routeId">The route ID, retained as a JSON string.</param>
        /// <param name="routeDestinationId">The destination ID, retained as a JSON integer.</param>
        /// <param name="latitude">The visit latitude, retained as a decimal JSON number.</param>
        /// <param name="longitude">The visit longitude, retained as a decimal JSON number.</param>
        /// <param name="resultResponse">The error response when validation, the request or parsing fails.</param>
        /// <returns>The complete updated destination object, or null on failure or an empty/null response.</returns>
        public JObject MarkRouteDestinationVisited(string routeId, long routeDestinationId,
            decimal latitude, decimal longitude, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeId))
            {
                resultResponse = BuildErrorResponse(new ArgumentException("A route ID is required.", nameof(routeId)));
                return null;
            }

            var body = new JObject
            {
                ["route_id"] = routeId,
                ["route_destination_id"] = routeDestinationId,
                ["is_visited"] = true,
                ["lat"] = latitude,
                ["lng"] = longitude
            };
            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.RouteDestinations,
                    HttpMethodType.Put, content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Gets a V5 route destination by its numeric ID.</summary>
        /// <param name="id">The integer route destination ID.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The destination JSON object, including additional server fields, or null on failure.</returns>
        public JObject GetDestination(long id, out ResultResponse resultResponse)
        {
            var url = R4MEInfrastructureSettingsV5.RouteDestinations + "/" + id.ToString(CultureInfo.InvariantCulture);
            var json = GetStringResponseFromAPI(new GenericParameters(), url, HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Deletes one V5 route destination by its numeric ID.</summary>
        /// <param name="routeDestinationId">The route destination ID sent as a path segment.</param>
        /// <param name="resultResponse">The error response when the request fails or JSON cannot be read.</param>
        /// <returns>The full deleted destination object, or null on failure or an empty or JSON-null response.</returns>
        /// <example><code>var deleted = manager.DeleteRouteDestination(routeDestinationId, out var error);</code></example>
        public JObject DeleteRouteDestination(long routeDestinationId, out ResultResponse resultResponse)
        {
            var endpoint = R4MEInfrastructureSettingsV5.RouteDestinations + "/" +
                routeDestinationId.ToString(CultureInfo.InvariantCulture);
            var response = Task.Run(() => DeleteV5ResourceWithoutBodyAsync(endpoint)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        /// <summary>Gets the route destinations linked to an order.</summary>
        /// <param name="orderUuid">The order UUID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the UUID, request or response is invalid.</param>
        /// <returns>The complete response object containing the items array, or null when unavailable.</returns>
        public JObject GetDestinationsByOrder(string orderUuid, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(orderUuid) || orderUuid == "." || orderUuid == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "An order UUID other than a dot segment is required.", nameof(orderUuid)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.RouteDestinations + "/order/" + Uri.EscapeDataString(orderUuid);
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);

            var json = GetJsonObjectFromAPI<string>(parameters, endpoint, HttpMethodType.Get, null, true,
                out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Gets available destination columns and their saved display order.</summary>
        /// <param name="columnsConfiguratorKey">The saved configuration key.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        public RouteDestinationColumnsResource GetDestinationColumns(string columnsConfiguratorKey,
            out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(columnsConfiguratorKey))
            {
                resultResponse = BuildErrorResponse(new ArgumentException("A columns configurator key is required."));
                return null;
            }

            var parameters = new GenericParameters();
            parameters.ParametersCollection.Add("columns_configurator_key", columnsConfiguratorKey);
            return GetJsonObjectFromAPI<RouteDestinationColumnsResource>(parameters,
                R4MEInfrastructureSettingsV5.RouteDestinationsColumns, HttpMethodType.Get, out resultResponse);
        }

        /// <summary>Gets the available fields for filtering and sorting route destinations.</summary>
        /// <param name="resultResponse">The error response when the request fails.</param>
        public RouteDestinationFieldsResponse GetDestinationFields(out ResultResponse resultResponse)
        {
            return GetJsonObjectFromAPI<RouteDestinationFieldsResponse>(new GenericParameters(),
                R4MEInfrastructureSettingsV5.RouteDestinationsListFields, HttpMethodType.Get, out resultResponse);
        }

        /// <summary>Updates the saved display order of route destination columns.</summary>
        /// <param name="request">The configuration key and desired column order.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        public EditDestinationColumnsResponse EditDestinationColumns(EditDestinationColumnsRequest request,
            out ResultResponse resultResponse)
        {
            if (request == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(request)));
                return null;
            }

            return GetJsonObjectFromAPI<EditDestinationColumnsResponse>(request,
                R4MEInfrastructureSettingsV5.RouteDestinationsColumns, HttpMethodType.Put, false,
                out resultResponse, parseWithNewtonJson: true);
        }

        /// <summary>Gets destination and route context by a destination label code.</summary>
        /// <param name="labelCode">The label code, passed unchanged as an escaped query value.</param>
        /// <param name="resultResponse">The error response when the request fails.</param>
        /// <returns>The context JSON object, including additional server fields, or null on failure.</returns>
        public JObject GetDestinationByLabelCode(string labelCode, out ResultResponse resultResponse)
        {
            if (string.IsNullOrEmpty(labelCode))
            {
                resultResponse = BuildErrorResponse(new ArgumentException("A label code is required.", nameof(labelCode)));
                return null;
            }

            var parameters = new GenericParameters();
            parameters.ParametersCollection.Add("label_code", labelCode);
            var json = GetStringResponseFromAPI(parameters, R4MEInfrastructureSettingsV5.RouteDestinationsSorting,
                HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Gets a page of route destinations that match the supplied filters.</summary>
        /// <param name="request">A JSON request containing a filters object and optional listing controls.</param>
        /// <param name="resultResponse">The error response when validation, transport or response parsing fails.</param>
        /// <returns>The complete response, including destination items and pagination metadata.</returns>
        public JObject GetDestinationsList(JObject request, out ResultResponse resultResponse)
        {
            if (!(request?["filters"] is JObject))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A destination filters object is required.", nameof(request)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.RouteDestinations + "/list";
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey))
                parameters.ParametersCollection.Add("api_key", _mApiKey);

            string json;
            using (var content = new StringContent(request.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(parameters, endpoint, HttpMethodType.Post, content, true,
                    out resultResponse, useParameterApiKey: true);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Optimization Profiles

        /// <summary>Gets an optimization profile by ID, preserving the complete JSON response object.</summary>
        /// <param name="optimizationProfileId">The unescaped ID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the ID is missing, the request fails or JSON is invalid.</param>
        /// <returns>The response JSON object, or null on failure, JSON null or an empty response.</returns>
        public JObject GetOptimizationProfileById(string optimizationProfileId, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(optimizationProfileId) || optimizationProfileId == "." || optimizationProfileId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "An optimization profile ID other than a dot segment is required.", nameof(optimizationProfileId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.OptimizationProfiles + "/" + Uri.EscapeDataString(optimizationProfileId);
            var json = GetStringResponseFromAPI(new GenericParameters(), endpoint, HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Optimization Profile Creation

        /// <summary>Creates an optimization profile from the supplied JSON settings.</summary>
        /// <param name="profile">The profile payload, including a nonempty string profile_name.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete response object, or null on failure, JSON null or an empty response.</returns>
        public JObject CreateOptimizationProfile(JObject profile, out ResultResponse resultResponse)
        {
            if (profile == null || profile["profile_name"]?.Type != JTokenType.String ||
                string.IsNullOrWhiteSpace((string)profile["profile_name"]))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A profile payload with a nonempty string profile_name is required.", nameof(profile)));
                return null;
            }

            string json;
            using (var content = new StringContent(profile.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.OptimizationProfiles,
                    HttpMethodType.Post, content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Optimization Profile Updates

        /// <summary>Updates an optimization profile, preserving the supplied JSON fields and complete response.</summary>
        /// <param name="optimizationProfileId">The unescaped ID, encoded as one path segment.</param>
        /// <param name="profile">The profile write payload, including the required string profile_name.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The updated profile JSON object, or null on failure or an empty/null response.</returns>
        public JObject UpdateOptimizationProfile(string optimizationProfileId, JObject profile,
            out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(optimizationProfileId) || optimizationProfileId == "." || optimizationProfileId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "An optimization profile ID other than a dot segment is required.", nameof(optimizationProfileId)));
                return null;
            }
            if (profile == null || profile["profile_name"]?.Type != JTokenType.String)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A profile payload with a string profile_name is required.", nameof(profile)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.OptimizationProfiles + "/" + Uri.EscapeDataString(optimizationProfileId);
            string json;
            using (var content = new StringContent(profile.DeepClone().ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, HttpMethodType.Put,
                    content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Optimization Profile Deletion

        /// <summary>Deletes an optimization profile by ID.</summary>
        /// <param name="optimizationProfileId">The unescaped ID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the ID is invalid or the request fails.</param>
        /// <returns>The API's typed status response, or null on failure or a JSON null response.</returns>
        public StatusResponse DeleteOptimizationProfile(string optimizationProfileId, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(optimizationProfileId) || optimizationProfileId == "." || optimizationProfileId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "An optimization profile ID other than a dot segment is required.", nameof(optimizationProfileId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.OptimizationProfiles + "/" + Uri.EscapeDataString(optimizationProfileId);
            // Supply zero bytes so the generic DELETE path does not serialize a parameter object.
            using (var content = new ByteArrayContent(Array.Empty<byte>()))
                return GetJsonObjectFromAPI<StatusResponse>(new GenericParameters(), endpoint,
                    HttpMethodType.Delete, content, out resultResponse);
        }

        #endregion

        #region Optimization Profile Entity Saving

        /// <summary>Saves optimization profile entities, including each entity's parts and nested JSON values.</summary>
        /// <param name="entities">The entity objects sent in the items array; the caller's objects remain unchanged.</param>
        /// <param name="resultResponse">The error response when the input is null, the request fails or JSON is invalid.</param>
        /// <returns>The complete saved entity rows in their items envelope.</returns>
        public OptimizationProfileEntitiesResponse SaveOptimizationProfileEntities(JObject[] entities,
            out ResultResponse resultResponse)
        {
            if (entities == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(entities)));
                return null;
            }

            var items = new JArray();
            foreach (var entity in entities)
                items.Add(entity == null ? JValue.CreateNull() : entity.DeepClone());
            var body = new JObject { ["items"] = items };

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(),
                    R4MEInfrastructureSettingsV5.OptimizationProfilesSaveEntities, HttpMethodType.Post,
                    content, true, out resultResponse);
            }
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<OptimizationProfileEntitiesResponse>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Optimization Profile Entity Deletion

        /// <summary>Deletes optimization profile entities using their IDs.</summary>
        /// <param name="optimizationProfileIds">The profile IDs, sent in order as items containing an id.</param>
        /// <param name="resultResponse">The error response when the input is null, the request fails or JSON is invalid.</param>
        /// <returns>The complete entity rows in their items envelope.</returns>
        public OptimizationProfileEntitiesResponse DeleteOptimizationProfileEntities(string[] optimizationProfileIds,
            out ResultResponse resultResponse)
        {
            if (optimizationProfileIds == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(optimizationProfileIds)));
                return null;
            }

            var items = new JArray();
            foreach (var id in optimizationProfileIds)
                items.Add(new JObject { ["id"] = id == null ? JValue.CreateNull() : new JValue(id) });
            var body = new JObject { ["items"] = items };

            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(),
                    R4MEInfrastructureSettingsV5.OptimizationProfilesDeleteEntities, HttpMethodType.Post,
                    content, true, out resultResponse);
            }
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<OptimizationProfileEntitiesResponse>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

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
        public DataObject RunOptimization(OptimizationParameters optimizationParameters,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<DataObject>(optimizationParameters,
                R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Post,
                false,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     The response returned by the remove optimization command
        /// </summary>
        [DataContract]
        private sealed class RemoveOptimizationResponse
        {
            /// <value>True if an optimization was removed successfuly </value>
            [DataMember(Name = "status")]
            public bool Status { get; set; }

            /// <value>The number of the removed optimizations </value>
            [DataMember(Name = "removed")]
            public int Removed { get; set; }
        }

        /// <summary>
        ///     The request parameters for an optimization removing
        /// </summary>
        [DataContract]
        private sealed class RemoveOptimizationRequest : GenericParameters
        {
            /// <value>If true will be redirected</value>
            [HttpQueryMember(Name = "redirect", EmitDefaultValue = false)]
            public int redirect { get; set; }

            /// <value>The array of the optimization problem IDs to be removed</value>
            [DataMember(Name = "optimization_problem_ids", EmitDefaultValue = false)]
            public string[] optimization_problem_ids { get; set; }
        }

        /// <summary>
        ///     Remove an existing optimization belonging to an user.
        /// </summary>
        /// <param name="optimizationProblemID"> Optimization Problem ID </param>
        /// <param name="errorString"> Returned error string in case of the processs failing </param>
        /// <returns> Result status true/false </returns>
        public bool RemoveOptimization(string[] optimizationProblemIDs, out ResultResponse resultResponse)
        {
            var remParameters = new RemoveOptimizationRequest
            {
                redirect = 0,
                optimization_problem_ids = optimizationProblemIDs
            };

            var response = GetJsonObjectFromAPI<RemoveOptimizationResponse>(remParameters,
                R4MEInfrastructureSettings.ApiHost,
                HttpMethodType.Delete,
                out resultResponse);
            if (response != null)
            {
                if (response.Status && response.Removed > 0) return true;
                return false;
            }

            return false;
        }

        #endregion

        #region Optimization Profile Lists

        /// <summary>Searches optimization profiles using the documented GET JSON body.</summary>
        /// <param name="querySearch">Search text sent unchanged; null omits query_search from the body.</param>
        /// <param name="resultResponse">The error response when the request or JSON response is invalid.</param>
        /// <returns>The complete response object, or null on failure, an empty body or JSON null.</returns>
        public JObject SearchOptimizationProfiles(string querySearch, out ResultResponse resultResponse)
        {
            var body = new JObject();
            if (querySearch != null) body["query_search"] = querySearch;
            return GetJsonObjectWithGetBody(R4MEInfrastructureSettingsV5.OptimizationProfiles, body, out resultResponse);
        }

        private JObject GetJsonObjectWithGetBody(string endpoint, JObject body, out ResultResponse resultResponse)
        {
            var response = Task.Run(() => GetJsonObjectWithGetBodyCoreAsync(endpoint, body)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<JObject, ResultResponse>> GetJsonObjectWithGetBodyCoreAsync(string endpoint, JObject body)
        {
            try
            {
                var parameters = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey))
                    parameters.ParametersCollection.Add("api_key", _mApiKey);
                var uri = new Uri(endpoint + parameters.Serialize());
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var request = new HttpRequestMessage(HttpMethod.Get, uri.PathAndQuery))
                {
                    request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                    using (var response = await holder.HttpClient.SendAsync(request).ConfigureAwait(false))
                    {
                        response.EnsureSuccessStatusCode();
                        var json = response.Content == null ? null :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var result = json == null ? null : JsonConvert.DeserializeObject<JObject>(json,
                            new JsonSerializerSettings
                            {
                                DateParseHandling = DateParseHandling.None,
                                FloatParseHandling = FloatParseHandling.Decimal
                            });
                        return Tuple.Create<JObject, ResultResponse>(result, null);
                    }
                }
            }
            catch (Exception exception)
            {
                return Tuple.Create<JObject, ResultResponse>(null, BuildErrorResponse(exception));
            }
        }

        /// <summary>Retrieves the default optimization profile list without a request body or search filters.</summary>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The items envelope with complete profile JSON rows, or null on failure or an empty/null response.</returns>
        public OptimizationProfileListResponse GetOptimizationProfiles(out ResultResponse resultResponse)
        {
            var json = GetStringResponseFromAPI(new GenericParameters(), R4MEInfrastructureSettingsV5.OptimizationProfiles,
                HttpMethodType.Get, out resultResponse);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<OptimizationProfileListResponse>(json, new JsonSerializerSettings
                {
                    ContractResolver = new DataContractResolver(),
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Route Schedule Listing

        /// <summary>Gets the V5 list of route schedule assignments without filters or pagination parameters.</summary>
        /// <param name="resultResponse">The error response when the request or JSON is invalid.</param>
        /// <returns>The complete response object, including data rows and additional server fields.</returns>
        public JObject GetRouteSchedulesList(out ResultResponse resultResponse)
        {
            var json = GetStringResponseFromAPI(new GenericParameters(),
                R4MEInfrastructureSettingsV5.RecurringRouteSchedules, HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Recurring Schedule Definitions

        /// <summary>Gets the collection of recurring schedule definitions.</summary>
        /// <param name="resultResponse">The error response when the request or JSON is invalid.</param>
        /// <returns>The complete schedule collection response.</returns>
        public JObject GetSchedules(out ResultResponse resultResponse)
        {
            return SendScheduleDefinitionRequest(HttpMethod.Get, R4MEInfrastructureSettingsV5.RecurringSchedules,
                null, null, out resultResponse);
        }

        /// <summary>Creates a recurring schedule definition from the supplied JSON object.</summary>
        /// <param name="definition">The exact request object, including the schedule representation.</param>
        /// <param name="resultResponse">The error response when the input, request or JSON is invalid.</param>
        /// <returns>The complete response object, including any returned schedule definitions.</returns>
        public JObject CreateSchedule(JObject definition, out ResultResponse resultResponse)
        {
            if (definition == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(definition)));
                return null;
            }

            return SendScheduleDefinitionRequest(HttpMethod.Post, R4MEInfrastructureSettingsV5.RecurringSchedules,
                definition, null, out resultResponse);
        }

        /// <summary>Deletes the recurring schedule definition for the supplied schedule UID.</summary>
        /// <param name="scheduleUid">A nonempty schedule UID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the input, request or JSON is invalid.</param>
        /// <param name="withRoutes">Pass true to also delete associated routes, or false to keep them.
        /// Null omits the flag and uses the server's schedule-only default.</param>
        /// <returns>The complete response object, or null for an empty, JSON-null or failed response.</returns>
        public JObject DeleteSchedule(string scheduleUid, out ResultResponse resultResponse, bool? withRoutes = null)
        {
            if (string.IsNullOrWhiteSpace(scheduleUid) || scheduleUid == "." || scheduleUid == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A schedule UID other than a dot segment is required.", nameof(scheduleUid)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.RecurringSchedules + "/" + Uri.EscapeDataString(scheduleUid);
            return SendScheduleDefinitionRequest(HttpMethod.Delete, endpoint, null, withRoutes, out resultResponse);
        }

        private JObject SendScheduleDefinitionRequest(HttpMethod method, string endpoint, JObject body,
            bool? withRoutes, out ResultResponse resultResponse)
        {
            var reply = Task.Run(() => SendScheduleDefinitionRequestAsync(method, endpoint, body, withRoutes))
                .GetAwaiter().GetResult();
            resultResponse = reply.Item2;
            return ReadV5JsonObject(reply.Item1, ref resultResponse);
        }

        private async Task<Tuple<string, ResultResponse>> SendScheduleDefinitionRequestAsync(HttpMethod method,
            string endpoint, JObject body, bool? withRoutes)
        {
            const string requestName = "Recurring schedule definition request";
            try
            {
                var parameters = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey))
                    parameters.ParametersCollection.Add("api_key", _mApiKey);
                if (withRoutes.HasValue)
                    parameters.ParametersCollection.Add("with_routes", withRoutes.Value ? "true" : "false");

                var path = new Uri(endpoint + parameters.Serialize()).PathAndQuery;
                var client = _routeExportClient ?? RouteExportClient.Value;
                using (var content = body == null ? null :
                    new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var request = method == HttpMethod.Post ? null : new HttpRequestMessage(method, path))
                using (var response = await (request == null
                    ? client.PostWithTimeoutAsync(path, content)
                    : client.SendAsync(request)).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                        var error = BuildErrorResponse(new HttpRequestException(requestName + " failed (HTTP " + status + ")."));
                        error.Code = (int)response.StatusCode;
                        return Tuple.Create<string, ResultResponse>(null, error);
                    }

                    var json = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return Tuple.Create<string, ResultResponse>(json, null);
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<string, ResultResponse>(null, BuildErrorResponse(new TimeoutException(
                    requestName + " was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<string, ResultResponse>(null, BuildErrorResponse(new HttpRequestException(
                    requestName + " failed.")));
            }
        }

        #endregion

        #region Recurring Schedule Lookup

        /// <summary>Gets a recurring schedule by its schedule UID.</summary>
        /// <param name="scheduleUid">A nonempty schedule UID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the ID, request or JSON is invalid.</param>
        /// <returns>The complete response object, including the data envelope and nested schedule values.</returns>
        public JObject GetSchedule(string scheduleUid, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(scheduleUid) || scheduleUid == "." || scheduleUid == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A schedule UID other than a dot segment is required.", nameof(scheduleUid)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.RecurringSchedules + "/" + Uri.EscapeDataString(scheduleUid);
            var json = GetStringResponseFromAPI(new GenericParameters(), endpoint, HttpMethodType.Get,
                out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Scheduled Route Copy Status

        /// <summary>Reads whether a scheduled route was copied without changing its schedule.</summary>
        /// <param name="routeId">A nonempty route ID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the ID, request or JSON is invalid.</param>
        /// <returns>The complete JSON value, preserving both boolean and status-object responses.</returns>
        /// <remarks>JSON null is retained as a null-valued token. An empty response returns null.</remarks>
        public JToken GetScheduledRouteCopyStatus(string routeId, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(routeId) || routeId == "." || routeId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A route ID other than a dot segment is required.", nameof(routeId)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.ScheduledRouteCopyStatus + "/" + Uri.EscapeDataString(routeId);
            var json = GetStringResponseFromAPI(new GenericParameters(), endpoint, HttpMethodType.Get,
                out resultResponse);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region POD Workflow Creation and Update

        /// <summary>Creates a proof-of-delivery workflow from the supplied JSON object.</summary>
        /// <param name="workflow">The workflow fields, sent without adding or removing values.</param>
        /// <param name="resultResponse">The error response when the input, request or JSON is invalid.</param>
        /// <returns>The complete response object, including the data envelope when supplied.</returns>
        public JObject CreatePodWorkflow(JObject workflow, out ResultResponse resultResponse)
        {
            return SendPodWorkflow(workflow, R4MEInfrastructureSettingsV5.PodWorkflows,
                HttpMethodType.Post, out resultResponse);
        }

        /// <summary>Updates a proof-of-delivery workflow identified by its returned workflow GUID.</summary>
        /// <param name="workflowGuid">A nonempty workflow GUID, encoded as one path segment.</param>
        /// <param name="workflow">The workflow fields, sent without adding or removing values.</param>
        /// <param name="resultResponse">The error response when the input, request or JSON is invalid.</param>
        /// <returns>The complete response object, including the data envelope when supplied.</returns>
        public JObject UpdatePodWorkflow(string workflowGuid, JObject workflow, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(workflowGuid) || workflowGuid == "." || workflowGuid == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A workflow GUID other than a dot segment is required.", nameof(workflowGuid)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.PodWorkflows + "/" + Uri.EscapeDataString(workflowGuid);
            return SendPodWorkflow(workflow, endpoint, HttpMethodType.Put, out resultResponse);
        }

        private JObject SendPodWorkflow(JObject workflow, string endpoint, HttpMethodType method,
            out ResultResponse resultResponse)
        {
            if (workflow == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(workflow)));
                return null;
            }

            string json;
            using (var content = new StringContent(workflow.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, method, content, true,
                    out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region POD Workflow Listing

        /// <summary>Retrieves one page of proof-of-delivery workflows.</summary>
        /// <param name="options">Optional paging, search and sorting fields. Null uses the server defaults.</param>
        /// <param name="resultResponse">The error response when a sort pair, request or JSON is invalid.</param>
        /// <returns>The complete object, including data, next_page_cursor and total_items_count when present.</returns>
        public JObject GetPodWorkflows(PodWorkflowListOptions options, out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (options?.PerPage != null)
                parameters.ParametersCollection.Add("per_page", options.PerPage.Value.ToString(CultureInfo.InvariantCulture));
            if (options?.Cursor != null)
                parameters.ParametersCollection.Add("cursor", options.Cursor);
            if (options?.SearchQuery != null)
                parameters.ParametersCollection.Add("search_query", options.SearchQuery);
            if (options?.OrderBy != null)
            {
                for (var index = 0; index < options.OrderBy.Length; index++)
                {
                    var pair = options.OrderBy[index];
                    if (pair == null || pair.Length != 2 || pair[0] == null || pair[1] == null)
                    {
                        resultResponse = BuildErrorResponse(new ArgumentException(
                            "Each sort order must contain a field and direction.", nameof(options)));
                        return null;
                    }

                    var prefix = "order_by[" + index.ToString(CultureInfo.InvariantCulture) + "]";
                    parameters.ParametersCollection.Add(prefix + "[0]", pair[0]);
                    parameters.ParametersCollection.Add(prefix + "[1]", pair[1]);
                }
            }

            var json = GetStringResponseFromAPI(parameters, R4MEInfrastructureSettingsV5.PodWorkflows,
                HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region POD Workflow Deletion

        /// <summary>Deletes a proof-of-delivery workflow by its returned workflow GUID.</summary>
        /// <param name="workflowGuid">A nonempty workflow GUID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the ID, request or JSON is invalid.</param>
        /// <returns>The complete response object, or null when the response is empty or JSON null.</returns>
        public JObject DeletePodWorkflow(string workflowGuid, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(workflowGuid) || workflowGuid == "." || workflowGuid == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A workflow GUID other than a dot segment is required.", nameof(workflowGuid)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.PodWorkflows + "/" + Uri.EscapeDataString(workflowGuid);
            string json;
            using (var empty = new ByteArrayContent(Array.Empty<byte>()))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, HttpMethodType.Delete,
                    empty, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region POD Workflow Lookup

        /// <summary>Retrieves a proof-of-delivery workflow by its returned workflow GUID.</summary>
        /// <param name="workflowGuid">A nonempty workflow GUID, encoded as one path segment.</param>
        /// <param name="resultResponse">The error response when the ID, request or JSON is invalid.</param>
        /// <returns>The complete response object, retaining the data envelope and nested actions.</returns>
        public JObject GetPodWorkflow(string workflowGuid, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(workflowGuid) || workflowGuid == "." || workflowGuid == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A workflow GUID other than a dot segment is required.", nameof(workflowGuid)));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.PodWorkflows + "/" + Uri.EscapeDataString(workflowGuid);
            var json = GetStringResponseFromAPI(new GenericParameters(), endpoint, HttpMethodType.Get,
                out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Avoidance Zones

        /// <summary>Retrieve V5 avoidance zones, optionally restricted to an area.</summary>
        /// <param name="options">Optional area filters. Null retrieves the unfiltered list.</param>
        /// <param name="resultResponse">The request or parsing error, if any.</param>
        /// <returns>The response containing the avoidance zone results.</returns>
        public AvoidanceZoneListResponse GetAvoidanceZones(AvoidanceZoneListOptions options,
            out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (options?.PositionLatitude != null)
                parameters.ParametersCollection.Add("position_lat", options.PositionLatitude.Value.ToString(CultureInfo.InvariantCulture));
            if (options?.PositionLongitude != null)
                parameters.ParametersCollection.Add("position_lng", options.PositionLongitude.Value.ToString(CultureInfo.InvariantCulture));
            if (options?.Distance != null)
                parameters.ParametersCollection.Add("distance", options.Distance.Value.ToString(CultureInfo.InvariantCulture));

            return GetJsonObjectFromAPI<AvoidanceZoneListResponse>(parameters,
                R4MEInfrastructureSettingsV5.AvoidanceZones, HttpMethodType.Get, out resultResponse);
        }

        #endregion

        #region Automatic Territories Job Creation

        /// <summary>Submits address points for automatic territory generation.</summary>
        /// <param name="addresses">Points supplied as id, lat and lng fields.</param>
        /// <param name="resultResponse">The error response when validation or submission fails.</param>
        /// <param name="mode">The clustering mode. The default is zero.</param>
        /// <param name="parameters">Parameters for the selected mode. Null sends an empty array.</param>
        /// <returns>The first acknowledgment, including the job ID when supplied by the API.</returns>
        public AutomaticTerritoriesJobResponse CreateAutomaticTerritoriesJob(JArray addresses,
            out ResultResponse resultResponse, int mode = 0, JArray parameters = null)
        {
            if (addresses == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(addresses)));
                return null;
            }

            var points = new JArray();
            foreach (var value in addresses)
            {
                if (!(value is JObject point) ||
                    (point["id"]?.Type != JTokenType.String && !IsAutomaticTerritoriesNumber(point["id"])) ||
                    !IsAutomaticTerritoriesNumber(point["lat"]) || !IsAutomaticTerritoriesNumber(point["lng"]))
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "Each address must contain a string or numeric id and finite numeric lat and lng.",
                        nameof(addresses)));
                    return null;
                }

                points.Add(new JObject { ["id"] = point["id"], ["lat"] = point["lat"], ["lng"] = point["lng"] });
            }

            var body = new JObject
            {
                ["addresses"] = points,
                ["mode"] = mode,
                ["params"] = parameters?.DeepClone() ?? new JArray()
            };
            var reply = Task.Run(() => CreateAutomaticTerritoriesJobAsync(body)).GetAwaiter().GetResult();
            resultResponse = reply.Item2;
            return reply.Item1;
        }

        private static bool IsAutomaticTerritoriesNumber(JToken token)
        {
            if (token?.Type == JTokenType.Integer) return true;
            if (token?.Type != JTokenType.Float) return false;

            var number = token.Value<double>();
            return !double.IsNaN(number) && !double.IsInfinity(number);
        }

        private async Task<Tuple<AutomaticTerritoriesJobResponse, ResultResponse>> CreateAutomaticTerritoriesJobAsync(
            JObject body)
        {
            const string requestName = "Automatic territories job creation request";
            try
            {
                var query = string.IsNullOrEmpty(_mApiKey) ? string.Empty : "?api_key=" + Uri.EscapeDataString(_mApiKey);
                var client = _automaticTerritoriesCreateClient ?? AutomaticTerritoriesCreateClient.Value;
                var path = new Uri(R4MEInfrastructureSettingsV5.AutomaticTerritories + query).PathAndQuery;

                using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var response = await client.PostWithTimeoutAsync(path, content).ConfigureAwait(false))
                {
                    var status = response.StatusCode;
                    if (status != HttpStatusCode.Accepted && status != HttpStatusCode.OK)
                    {
                        var code = ((int)status).ToString(CultureInfo.InvariantCulture);
                        return Tuple.Create<AutomaticTerritoriesJobResponse, ResultResponse>(null,
                            BuildErrorResponse(new HttpRequestException(requestName + " failed (HTTP " + code + ").")));
                    }

                    var rawBody = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    string jobId = null;
                    if (response.Headers.TryGetValues("X-job-id", out var ids))
                        foreach (var id in ids)
                        {
                            jobId = id;
                            break;
                        }
                    if (string.IsNullOrEmpty(jobId))
                        jobId = ReadAutomaticTerritoriesJobId(rawBody, status == HttpStatusCode.OK);

                    return Tuple.Create<AutomaticTerritoriesJobResponse, ResultResponse>(
                        new AutomaticTerritoriesJobResponse(status, jobId, response.Headers.Location?.OriginalString,
                            rawBody), null);
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<AutomaticTerritoriesJobResponse, ResultResponse>(null,
                    BuildErrorResponse(new JsonSerializationException(
                        "Automatic territories job creation returned an invalid acknowledgment.")));
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<AutomaticTerritoriesJobResponse, ResultResponse>(null,
                    BuildErrorResponse(new TimeoutException(requestName + " was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<AutomaticTerritoriesJobResponse, ResultResponse>(null,
                    BuildErrorResponse(new HttpRequestException(requestName + " failed.")));
            }
        }

        private static string ReadAutomaticTerritoriesJobId(string rawBody, bool requiresJson)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(rawBody)) throw new JsonSerializationException("Missing acknowledgment.");
                var response = JsonConvert.DeserializeObject<JObject>(rawBody,
                    new JsonSerializerSettings { DateParseHandling = DateParseHandling.None });
                var jobId = response?["job_id"];
                if (jobId == null || jobId.Type == JTokenType.Null) return null;
                if (jobId.Type != JTokenType.String) throw new JsonSerializationException("Expected a job ID string.");
                return jobId.Value<string>();
            }
            catch (JsonException) when (!requiresJson)
            {
                return null;
            }
        }

        #endregion

        #region Vehicle Capacity Profiles

        /// <summary>Creates a V5 vehicle capacity profile from the supplied JSON object.</summary>
        /// <param name="profile">Profile fields such as name, maximum loads and their units. The API validates field values.</param>
        /// <param name="resultResponse">The error response when the input, request or response JSON is invalid.</param>
        /// <returns>The complete response object, or null on failure, JSON null or an empty response.</returns>
        public JObject CreateVehicleCapacityProfile(JObject profile, out ResultResponse resultResponse)
        {
            if (profile == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(profile)));
                return null;
            }

            var response = Task.Run(() => CreateVehicleCapacityProfileCoreAsync(profile)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<JObject, ResultResponse>> CreateVehicleCapacityProfileCoreAsync(JObject profile)
        {
            try
            {
                var parameters = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);
                var uri = new Uri(R4MEInfrastructureSettingsV5.VehicleCapacityProfiles + parameters.Serialize());
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var content = new StringContent(profile.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, content)
                    .ConfigureAwait(false))
                {
                    var body = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create((JObject)null, ReadV5ResourceError(body, response.StatusCode));

                    var created = JsonConvert.DeserializeObject<JObject>(body, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                    return Tuple.Create(created, (ResultResponse)null);
                }
            }
            catch (Exception exception)
            {
                return Tuple.Create((JObject)null, BuildErrorResponse(exception));
            }
        }

        /// <summary>Updates the supplied fields of a V5 vehicle capacity profile.</summary>
        /// <param name="vehicleCapacityProfileId">The integer capacity profile ID, validated by the API.</param>
        /// <param name="changes">The JSON fields to update. Omitted fields remain omitted and explicit nulls are retained.</param>
        /// <param name="resultResponse">The error response when the input, request or response JSON is invalid.</param>
        /// <returns>The complete response object without unwrapping a resource or envelope.</returns>
        public JObject UpdateVehicleCapacityProfile(long vehicleCapacityProfileId, JObject changes,
            out ResultResponse resultResponse)
        {
            if (changes == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(changes)));
                return null;
            }

            var response = Task.Run(() => UpdateVehicleCapacityProfileCoreAsync(vehicleCapacityProfileId, changes))
                .GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<JObject, ResultResponse>> UpdateVehicleCapacityProfileCoreAsync(
            long vehicleCapacityProfileId, JObject changes)
        {
            try
            {
                var endpoint = R4MEInfrastructureSettingsV5.VehicleCapacityProfiles + "/" +
                    vehicleCapacityProfileId.ToString(CultureInfo.InvariantCulture);
                var uri = new Uri(endpoint + new GenericParameters().Serialize(_mApiKey));
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                // The generic PATCH helper uses json-patch+json; this operation requires application/json.
                using (var request = new HttpRequestMessage(new HttpMethod("PATCH"), new Uri(uri.PathAndQuery, UriKind.Relative))
                {
                    Content = new StringContent(changes.DeepClone().ToString(Formatting.None), Encoding.UTF8, "application/json")
                })
                using (var response = await holder.HttpClient.SendAsync(request).ConfigureAwait(false))
                {
                    var body = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (response.IsSuccessStatusCode)
                    {
                        var result = JsonConvert.DeserializeObject<JObject>(body, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(result, (ResultResponse)null);
                    }

                    ResultResponse error = null;
                    if (response.Content is StreamContent)
                    {
                        try
                        {
                            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(body)))
                                error = stream.ReadObject<ResultResponse>();
                        }
                        catch (Exception)
                        {
                            // Retain response text that does not match the existing error contract.
                        }
                    }
                    if (error?.Messages == null || error.Messages.Count == 0)
                    {
                        error = new ResultResponse
                        {
                            Code = (int)response.StatusCode,
                            Messages = new Dictionary<string, string[]>
                            {
                                { response.Content is StreamContent ? "Response" : "ErrorMessageContent", new[] { body } }
                            }
                        };
                    }
                    error.Status = false;
                    return Tuple.Create((JObject)null, error);
                }
            }
            catch (Exception exception)
            {
                return Tuple.Create((JObject)null, BuildErrorResponse(exception));
            }
        }

        /// <summary>Gets a vehicle capacity profile by its integer ID.</summary>
        /// <param name="vehicleCapacityProfileId">The capacity profile ID, validated by the API.</param>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete capacity profile JSON response without reshaping its fields or envelope.</returns>
        public JObject GetVehicleCapacityProfileById(long vehicleCapacityProfileId, out ResultResponse resultResponse)
        {
            var endpoint = R4MEInfrastructureSettingsV5.VehicleCapacityProfiles + "/" +
                vehicleCapacityProfileId.ToString(CultureInfo.InvariantCulture);
            var json = GetStringResponseFromAPI(new GenericParameters(), endpoint, HttpMethodType.Get,
                out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Vehicle Capacity Profile Listing

        /// <summary>Lists vehicle capacity profiles using the API's default page and filters.</summary>
        /// <param name="resultResponse">The error response when the request or response JSON is invalid.</param>
        /// <returns>The complete collection object, including data, links and meta without following pagination links.</returns>
        public JObject ListVehicleCapacityProfiles(out ResultResponse resultResponse)
        {
            var json = GetStringResponseFromAPI(new GenericParameters(),
                R4MEInfrastructureSettingsV5.VehicleCapacityProfiles, HttpMethodType.Get, out resultResponse);
            return ReadVehicleCapacityProfilesResponse(json, ref resultResponse);
        }

        /// <summary>Lists vehicle capacity profiles with optional pagination and search.</summary>
        /// <param name="options">Pagination and search options. Null uses server defaults.</param>
        /// <param name="resultResponse">The error response when the request fails or JSON is invalid.</param>
        /// <returns>The complete collection object, including data, links and meta.</returns>
        public JObject ListVehicleCapacityProfiles(VehicleCapacityProfileListOptions options,
            out ResultResponse resultResponse)
        {
            var request = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) request.ParametersCollection.Add("api_key", _mApiKey);

            if (options != null)
            {
                if (options.Page.HasValue)
                    request.ParametersCollection.Add("page", options.Page.Value.ToString(CultureInfo.InvariantCulture));
                if (options.PerPage.HasValue)
                    request.ParametersCollection.Add("per_page", options.PerPage.Value.ToString(CultureInfo.InvariantCulture));
                if (options.MergePages.HasValue)
                    request.ParametersCollection.Add("merge_pages", options.MergePages.Value ? "true" : "false");
                if (options.SearchQuery != null)
                {
                    var filters = new JObject { ["search_query"] = options.SearchQuery };
                    request.ParametersCollection.Add("filters", filters.ToString(Formatting.None));
                }
            }

            var json = GetJsonObjectFromAPI<string>(request, R4MEInfrastructureSettingsV5.VehicleCapacityProfiles,
                HttpMethodType.Get, null, true, out resultResponse, useParameterApiKey: true);
            return ReadVehicleCapacityProfilesResponse(json, ref resultResponse);
        }

        private static JObject ReadVehicleCapacityProfilesResponse(string json, ref ResultResponse resultResponse)
        {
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Vehicle Bulk Operations

        private static readonly Lazy<HttpClient> VehicleBulkClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(
                new Uri(R4MEInfrastructureSettingsV5.MainHost).GetLeftPart(UriPartial.Authority),
                allowAutoRedirect: false, useCookies: false));
        private readonly HttpClient _vehicleBulkClient;

        internal Route4MeManagerV5(string apiKey, Func<string, HttpClientHolder> acquireHttpClientHolder,
            HttpClient addressBookJobStatusClient, HttpClient routeExportClient,
            HttpClient automaticTerritoriesCreateClient, HttpClient vehicleBulkClient)
            : this(apiKey, acquireHttpClientHolder, addressBookJobStatusClient, routeExportClient,
                automaticTerritoriesCreateClient)
        {
            _vehicleBulkClient = vehicleBulkClient;
        }

        /// <summary>Submits an asynchronous update for explicit V5 vehicles.</summary>
        /// <param name="vehicles">Vehicle update objects with a 32-character hexadecimal vehicle_id on each object.</param>
        /// <param name="resultResponse">The error response when validation or the submission fails.</param>
        /// <returns>The HTTP 202 acknowledgment, including the response body and headers, or null on failure.</returns>
        public VehicleBulkUpdateResponse BulkUpdateVehicles(JArray vehicles, out ResultResponse resultResponse)
        {
            if (vehicles == null || vehicles.Count == 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Supply at least one vehicle update.", nameof(vehicles)));
                return null;
            }

            var updates = (JArray)vehicles.DeepClone();
            foreach (var update in updates)
            {
                var id = (update as JObject)?["vehicle_id"];
                var vehicleId = id?.Type == JTokenType.String ? (string)id : null;
                if (!IsVehicleBulkId(vehicleId))
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "Each vehicle update must contain a 32-character hexadecimal vehicle_id.", nameof(vehicles)));
                    return null;
                }
            }

            var body = new JObject { ["vehicles"] = updates };
            var result = Task.Run(() => SubmitVehicleBulkUpdateAsync(body)).GetAwaiter().GetResult();
            resultResponse = result.Item2;
            return result.Item1;
        }

        private async Task<Tuple<VehicleBulkUpdateResponse, ResultResponse>> SubmitVehicleBulkUpdateAsync(JObject body)
        {
            const string operation = "Vehicle bulk update request";
            try
            {
                var query = CreateVehicleBulkQuery();
                var endpoint = new Uri(R4MEInfrastructureSettingsV5.Vehicles + "/bulk/update" + query.Serialize());
                var client = _vehicleBulkClient ?? VehicleBulkClient.Value;
                using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8))
                {
                    content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    using (var response = await client.PostWithTimeoutAsync(endpoint.PathAndQuery, content).ConfigureAwait(false))
                    {
                        if (response.StatusCode != HttpStatusCode.Accepted)
                        {
                            var code = (int)response.StatusCode;
                            var error = BuildErrorResponse(new HttpRequestException(operation + " failed (HTTP " +
                                code.ToString(CultureInfo.InvariantCulture) + ")."));
                            error.Code = code;
                            return Tuple.Create<VehicleBulkUpdateResponse, ResultResponse>(null, error);
                        }

                        var rawBody = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var headers = response.Headers.AsEnumerable();
                        if (response.Content != null) headers = headers.Concat(response.Content.Headers);
                        var snapshot = headers.GroupBy(header => header.Key, StringComparer.OrdinalIgnoreCase)
                            .ToDictionary(group => group.Key,
                                group => (IReadOnlyList<string>)Array.AsReadOnly(group.SelectMany(header => header.Value).ToArray()),
                                StringComparer.OrdinalIgnoreCase);
                        var acknowledgment = new VehicleBulkUpdateResponse(response.StatusCode,
                            new ReadOnlyDictionary<string, IReadOnlyList<string>>(snapshot), rawBody);
                        return Tuple.Create(acknowledgment, (ResultResponse)null);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<VehicleBulkUpdateResponse, ResultResponse>(null,
                    BuildErrorResponse(new TimeoutException(operation + " was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<VehicleBulkUpdateResponse, ResultResponse>(null,
                    BuildErrorResponse(new HttpRequestException(operation + " failed.")));
            }
        }

        /// <summary>Submits a bulk deactivation request for the specified vehicles.</summary>
        /// <param name="vehicleIds">A nonempty array of 32-character hexadecimal vehicle IDs.</param>
        /// <param name="resultResponse">The error response when validation or submission fails.</param>
        /// <returns>The complete HTTP 202 JSON acknowledgment, or null on failure.</returns>
        /// <remarks>The server processes the request asynchronously after acknowledging it.</remarks>
        public JObject BulkDeactivateVehicles(string[] vehicleIds, out ResultResponse resultResponse)
        {
            return SubmitVehicleBulkOperation("deactivate", vehicleIds, out resultResponse);
        }

        /// <summary>Submits a bulk restoration request for the specified deleted vehicles.</summary>
        /// <param name="vehicleIds">A nonempty array of 32-character hexadecimal vehicle IDs.</param>
        /// <param name="resultResponse">The error response when validation or submission fails.</param>
        /// <returns>The complete HTTP 202 JSON acknowledgment, or null on failure.</returns>
        /// <remarks>The server processes the request asynchronously after acknowledging it.</remarks>
        public JObject BulkRestoreVehicles(string[] vehicleIds, out ResultResponse resultResponse)
        {
            return SubmitVehicleBulkOperation("restore", vehicleIds, out resultResponse);
        }

        /// <summary>Submits a bulk deletion request for the specified vehicles.</summary>
        /// <param name="vehicleIds">A nonempty array of 32-character hexadecimal vehicle IDs.</param>
        /// <param name="resultResponse">The error response when validation or submission fails.</param>
        /// <returns>The complete HTTP 202 JSON acknowledgment, or null on failure.</returns>
        /// <remarks>The server processes the request asynchronously after acknowledging it.</remarks>
        public JObject BulkDeleteVehicles(string[] vehicleIds, out ResultResponse resultResponse)
        {
            return SubmitVehicleBulkOperation("delete", vehicleIds, out resultResponse);
        }

        private JObject SubmitVehicleBulkOperation(string action, string[] vehicleIds, out ResultResponse resultResponse)
        {
            if (vehicleIds == null || vehicleIds.Length == 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Supply at least one vehicle ID.", nameof(vehicleIds)));
                return null;
            }

            var query = CreateVehicleBulkQuery();
            for (var index = 0; index < vehicleIds.Length; index++)
            {
                var vehicleId = vehicleIds[index];
                if (!IsVehicleBulkId(vehicleId))
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "Each vehicle ID must be a 32-character hexadecimal string.", nameof(vehicleIds)));
                    return null;
                }
                query.ParametersCollection.Add("vehicle_ids[" + index.ToString(CultureInfo.InvariantCulture) + "]",
                    vehicleId);
            }

            var result = Task.Run(() => SubmitVehicleBulkOperationAsync(action, query)).GetAwaiter().GetResult();
            resultResponse = result.Item2;
            return result.Item1;
        }

        private async Task<Tuple<JObject, ResultResponse>> SubmitVehicleBulkOperationAsync(string action,
            GenericParameters query)
        {
            const string operation = "Vehicle bulk request";
            const string invalidAcknowledgment = "Vehicle bulk request did not return a JSON acknowledgment.";
            try
            {
                var endpoint = new Uri(R4MEInfrastructureSettingsV5.Vehicles + "/bulk/" + action + query.Serialize());
                var client = _vehicleBulkClient ?? VehicleBulkClient.Value;
                using (var response = await client.PostWithTimeoutAsync(endpoint.PathAndQuery, null).ConfigureAwait(false))
                {
                    if (response.StatusCode != HttpStatusCode.Accepted)
                    {
                        var code = (int)response.StatusCode;
                        var error = BuildErrorResponse(new HttpRequestException(operation + " failed (HTTP " +
                            code.ToString(CultureInfo.InvariantCulture) + ")."));
                        error.Code = code;
                        return Tuple.Create<JObject, ResultResponse>(null, error);
                    }

                    var json = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var acknowledgment = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                    return acknowledgment == null
                        ? Tuple.Create<JObject, ResultResponse>(null,
                            BuildErrorResponse(new JsonSerializationException(invalidAcknowledgment)))
                        : Tuple.Create(acknowledgment, (ResultResponse)null);
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, ResultResponse>(null,
                    BuildErrorResponse(new JsonSerializationException(invalidAcknowledgment)));
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, ResultResponse>(null,
                    BuildErrorResponse(new TimeoutException(operation + " was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, ResultResponse>(null,
                    BuildErrorResponse(new HttpRequestException(operation + " failed.")));
            }
        }

        private GenericParameters CreateVehicleBulkQuery()
        {
            var query = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) query.ParametersCollection.Add("api_key", _mApiKey);
            return query;
        }

        private static bool IsVehicleBulkId(string vehicleId)
        {
            return vehicleId?.Length == 32 && Guid.TryParseExact(vehicleId, "N", out _);
        }

        #endregion

        #region Vehicles

        /// <summary>Lists V5 vehicles for an operational state.</summary>
        /// <param name="state">One of active, all, pending or deleted.</param>
        /// <param name="resultResponse">The error response when the state, request or JSON is invalid.</param>
        /// <returns>The complete response object, including its results array, or null when absent.</returns>
        public JObject GetVehiclesByState(string state, out ResultResponse resultResponse)
        {
            if (!IsVehicleListState(state))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Select a vehicle state of active, all, pending or deleted.", nameof(state)));
                return null;
            }

            var query = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) query.ParametersCollection.Add("api_key", _mApiKey);
            query.ParametersCollection.Add("show", state);
            return ReadVehicleList(query, R4MEInfrastructureSettingsV5.Vehicles, "Vehicle state", out resultResponse);
        }

        /// <summary>Reads a single page from the V5 vehicles pagination endpoint.</summary>
        /// <param name="page">The requested page, or null to use the server default.</param>
        /// <param name="perPage">The requested page size, or null to use the server default.</param>
        /// <param name="resultResponse">The error response when the request or response is invalid.</param>
        /// <param name="state">An optional scope of active, all, pending or deleted.</param>
        /// <param name="searchQuery">An optional vehicle alias search.</param>
        /// <param name="orderBy">Optional field and direction pairs in priority order.</param>
        /// <returns>The complete page object, including the results array, or null on failure or absent body.</returns>
        /// <example><code>var page = managerV5.GetPaginatedVehicles(1, 25, out var error, state: "active");</code></example>
        public JObject GetPaginatedVehicles(ulong? page, ulong? perPage, out ResultResponse resultResponse,
            string state = null, string searchQuery = null, IReadOnlyList<KeyValuePair<string, string>> orderBy = null)
        {
            if (!string.IsNullOrEmpty(state) && !IsVehicleListState(state))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Select a vehicle state of active, all, pending or deleted.", nameof(state)));
                return null;
            }

            var query = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) query.ParametersCollection.Add("api_key", _mApiKey);
            if (page.HasValue) query.ParametersCollection.Add("page", page.Value.ToString(CultureInfo.InvariantCulture));
            if (perPage.HasValue)
                query.ParametersCollection.Add("per_page", perPage.Value.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(state)) query.ParametersCollection.Add("show", state);
            if (!string.IsNullOrEmpty(searchQuery)) query.ParametersCollection.Add("search_query", searchQuery);
            if (orderBy != null)
            {
                for (var index = 0; index < orderBy.Count; index++)
                {
                    var order = orderBy[index];
                    var key = "order_by[" + index.ToString(CultureInfo.InvariantCulture) + "]";
                    query.ParametersCollection.Add(key + "[0]", order.Key ?? string.Empty);
                    query.ParametersCollection.Add(key + "[1]", order.Value ?? string.Empty);
                }
            }

            return ReadVehicleList(query, R4MEInfrastructureSettingsV5.Vehicles + "/paginate", "V5 vehicle page",
                out resultResponse);
        }

        private static bool IsVehicleListState(string state)
        {
            return state == "active" || state == "all" || state == "pending" || state == "deleted";
        }

        private JObject ReadVehicleList(GenericParameters query, string endpoint, string operation,
            out ResultResponse resultResponse)
        {
            var json = GetJsonObjectFromAPI<string>(query, endpoint,
                HttpMethodType.Get, null, true, out resultResponse, useParameterApiKey: true);
            if (resultResponse != null)
            {
                var code = resultResponse.Code;
                resultResponse = BuildErrorResponse(new HttpRequestException(operation + " request failed."));
                resultResponse.Code = code;
                return null;
            }

            if (json == null) return null;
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
                resultResponse = BuildErrorResponse(new JsonSerializationException(
                    operation + " response was not a JSON object."));
                return null;
            }
        }

        /// <summary>
        ///     Creates a vehicle
        /// </summary>
        /// <param name="vehicle">The VehicleV4Parameters type object as the request payload </param>
        /// <param name="resultResponse"> Failing response </param>
        /// <returns>The created vehicle </returns>
        public Vehicle CreateVehicle(Vehicle vehicle, out ResultResponse resultResponse)
        {
            return GetJsonObjectFromAPI<Vehicle>(
                vehicle,
                R4MEInfrastructureSettingsV5.Vehicles,
                HttpMethodType.Post,
                out resultResponse);
        }

        /// <summary>Synchronizes a pending vehicle from its existing telematics gateway connection.</summary>
        /// <param name="vehicle">The vehicle alias, gateway connection ID, gateway vehicle ID and optional vehicle details.</param>
        /// <param name="resultResponse">The input, request or JSON parsing error, if any.</param>
        /// <returns>The complete vehicle response, or null on failure, JSON null or an empty response.</returns>
        public JObject SyncPendingTelematicsData(JObject vehicle, out ResultResponse resultResponse)
        {
            if (vehicle == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(vehicle)));
                return null;
            }

            var request = (JObject)vehicle.DeepClone();
            foreach (var field in request.Properties())
            {
                if (IsPendingVehicleSyncField(field)) continue;
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "The request must contain only supported vehicle sync fields with their documented value types.",
                    nameof(vehicle)));
                return null;
            }

            var response = Task.Run(() => SyncPendingTelematicsDataCoreAsync(request)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private static bool IsPendingVehicleSyncField(JProperty field)
        {
            switch (field.Name)
            {
                case "vehicle_alias":
                case "vehicle_vin":
                case "vehicle_license_plate":
                case "vehicle_type_id":
                case "vehicle_make":
                case "vehicle_model":
                case "fuel_type":
                    return field.Value.Type == JTokenType.String || field.Value.Type == JTokenType.Null;
                case "vehicle_reg_state_id":
                case "vehicle_reg_country_id":
                case "vehicle_model_year":
                case "vehicle_year_acquired":
                case "r4m_telematics_gateway_connection_id":
                case "r4m_telematics_gateway_vehicle_id":
                case "external_telematics_vehicle_id":
                case "external_telematics_vehicle_ids":
                    return field.Value.Type == JTokenType.Integer || field.Value.Type == JTokenType.Null;
                default:
                    return false;
            }
        }

        private async Task<Tuple<JObject, ResultResponse>> SyncPendingTelematicsDataCoreAsync(JObject vehicle)
        {
            try
            {
                var parameters = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey))
                    parameters.ParametersCollection.Add("api_key", _mApiKey);
                var uri = new Uri(R4MEInfrastructureSettingsV5.Vehicles + "/sync/pending" + parameters.Serialize());
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var content = new StringContent(vehicle.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, content)
                    .ConfigureAwait(false))
                using (response.RequestMessage)
                {
                    var json = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create((JObject)null, ReadV5ResourceError(json, response.StatusCode));

                    var syncedVehicle = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                    return Tuple.Create(syncedVehicle, (ResultResponse)null);
                }
            }
            catch (Exception exception)
            {
                return Tuple.Create((JObject)null, BuildErrorResponse(exception));
            }
        }

        /// <summary>
        ///     Returns the VehiclesPaginated type object containing an array of the vehicles
        /// </summary>
        /// <param name="vehicleParams">The VehicleParameters type object as the query parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>An array of the vehicles</returns>
        public Vehicle[] GetPaginatedVehiclesList(VehicleParameters vehicleParams, out ResultResponse resultResponse)
        {
            return GetJsonObjectFromAPI<Vehicle[]>(
                vehicleParams,
                R4MEInfrastructureSettingsV5.Vehicles,
                HttpMethodType.Get,
                out resultResponse);
        }

        /// <summary>
        ///     Removes a vehicle from a user's account
        /// </summary>
        /// <param name="vehParams"> The VehicleParameters type object as the query parameters containing parameter VehicleId </param>
        /// <param name="errorString"> Failing response </param>
        /// <returns>The removed vehicle</returns>
        public Vehicle DeleteVehicle(string vehicleId, out ResultResponse resultResponse)
        {
            if ((vehicleId?.Length ?? 0) != 32)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The vehicle ID is not specified"}}
                    }
                };

                return null;
            }

            return GetJsonObjectFromAPI<Vehicle>(new GenericParameters(),
                R4MEInfrastructureSettingsV5.Vehicles + "/" + vehicleId,
                HttpMethodType.Delete,
                out resultResponse);
        }

        /// <summary>Submits a bulk request to activate vehicles asynchronously.</summary>
        /// <param name="vehicleIds">One or more vehicle IDs, each consisting of 32 hexadecimal characters.</param>
        /// <param name="resultResponse">The error response when the activation request is invalid or fails.</param>
        /// <returns>An HTTP 202 acceptance acknowledgment, or null on failure. Acceptance does not mean activation is complete.</returns>
        public ResultResponse ActivateVehicles(string[] vehicleIds, out ResultResponse resultResponse)
        {
            if (vehicleIds == null || vehicleIds.Length == 0 || Array.Exists(vehicleIds, id =>
                id == null || id.Length != 32 || !Guid.TryParseExact(id, "N", out _)))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Supply one or more vehicle IDs consisting of 32 hexadecimal characters.", nameof(vehicleIds)));
                return null;
            }

            var body = new JObject { ["vehicle_ids"] = new JArray(vehicleIds) };
            var response = Task.Run(() => ActivateVehiclesCoreAsync(body)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<ResultResponse, ResultResponse>> ActivateVehiclesCoreAsync(JObject body)
        {
            try
            {
                var parameters = new GenericParameters();
                if (!string.IsNullOrEmpty(_mApiKey))
                    parameters.ParametersCollection.Add("api_key", _mApiKey);
                var endpoint = R4MEInfrastructureSettingsV5.Vehicles + "/bulk/activate";
                var uri = new Uri(endpoint + parameters.Serialize());
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var response = await holder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, content)
                    .ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.Accepted)
                        return Tuple.Create(new ResultResponse { Status = true, Code = 202 }, (ResultResponse)null);

                    if (response.IsSuccessStatusCode)
                    {
                        var error = BuildErrorResponse(new HttpRequestException("Expected HTTP 202 for vehicle activation."));
                        error.Code = (int)response.StatusCode;
                        return Tuple.Create((ResultResponse)null, error);
                    }

                    var bodyText = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return Tuple.Create((ResultResponse)null, ReadV5ResourceError(bodyText, response.StatusCode));
                }
            }
            catch (Exception exception)
            {
                return Tuple.Create((ResultResponse)null, BuildErrorResponse(exception));
            }
        }

        /// <summary>Reads the status of a V5 vehicle job.</summary>
        /// <param name="jobId">The vehicle job ID.</param>
        /// <param name="statusCode">The HTTP status, or null if no response arrived.</param>
        /// <param name="resultResponse">The error response when input, the request or JSON parsing fails.</param>
        /// <returns>The complete status JSON, or null on failure or an empty response.</returns>
        public JObject GetVehicleJobStatus(string jobId, out HttpStatusCode? statusCode,
            out ResultResponse resultResponse)
        {
            return GetVehicleJob(jobId, "status", out statusCode, out resultResponse);
        }

        /// <summary>Reads the result of a V5 vehicle job.</summary>
        /// <param name="jobId">The vehicle job ID.</param>
        /// <param name="statusCode">The HTTP status, or null if no response arrived.</param>
        /// <param name="resultResponse">The error response when input, the request or JSON parsing fails.</param>
        /// <returns>The complete result JSON, or null on failure or an empty response.</returns>
        public JObject GetVehicleJobResult(string jobId, out HttpStatusCode? statusCode,
            out ResultResponse resultResponse)
        {
            return GetVehicleJob(jobId, "result", out statusCode, out resultResponse);
        }

        private JObject GetVehicleJob(string jobId, string operation, out HttpStatusCode? statusCode,
            out ResultResponse resultResponse)
        {
            statusCode = null;
            if (string.IsNullOrWhiteSpace(jobId) || jobId == "." || jobId == "..")
            {
                resultResponse = BuildErrorResponse(new ArgumentException("A vehicle job ID is required.", nameof(jobId)));
                return null;
            }

            string encodedId;
            try
            {
                encodedId = Uri.EscapeDataString(jobId);
            }
            catch (UriFormatException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.Vehicles + "/job-tracker/" + operation + "/" + encodedId;
            var response = Task.Run(() => SendV5ResourceAsync(HttpMethod.Get, endpoint))
                .GetAwaiter().GetResult();
            resultResponse = response.Item2;
            statusCode = response.Item3;
            return response.Item1;
        }

        /// <summary>Temporarily assigns a vehicle using a numeric member ID and Unix expiration seconds.</summary>
        /// <param name="request">The required assignment fields and optional assignment settings.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete JSON response, retaining an object envelope or a bare array.</returns>
        public JToken AssignVehicleToMember(VehicleAssignmentRequest request, out ResultResponse resultResponse)
        {
            if (request == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(request)));
                return null;
            }

            if (request.VehicleId == null || request.VehicleId.Length != 32 ||
                !Guid.TryParseExact(request.VehicleId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A vehicle ID consisting of 32 hexadecimal characters is required.", nameof(request)));
                return null;
            }

            if (!request.AssignedMemberId.HasValue || request.AssignedMemberId.Value < 0 ||
                !request.ExpiresAt.HasValue || request.ExpiresAt.Value < 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A nonnegative member ID and expiration time in Unix seconds are required.", nameof(request)));
                return null;
            }

            var body = new JObject
            {
                ["vehicle_id"] = request.VehicleId,
                ["assigned_member_id"] = request.AssignedMemberId.Value,
                ["expires_at"] = request.ExpiresAt.Value
            };
            if (request.VehicleLicensePlate != null) body["vehicle_license_plate"] = request.VehicleLicensePlate;
            if (request.AcceptingNewTasks.HasValue) body["accepting_new_tasks"] = request.AcceptingNewTasks.Value;
            if (request.ForceAssignment.HasValue) body["force-assignment"] = request.ForceAssignment.Value;

            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                var json = GetJsonObjectFromAPI<string>(new GenericParameters(),
                    R4MEInfrastructureSettingsV5.VehicleTemporary, HttpMethodType.Post, content, true,
                    out resultResponse);
                if (json == null) return null;

                try
                {
                    return JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal
                    });
                }
                catch (JsonException exception)
                {
                    resultResponse = BuildErrorResponse(exception);
                    return null;
                }
            }
        }

        /// <summary>
        ///     Creates temporary vehicle in the database.
        /// </summary>
        /// <param name="vehParams">Request parameters for creating a temporary vehicle</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>A result with an order ID</returns>
        public VehicleTemporary CreateTemporaryVehicle(VehicleTemporary vehParams, out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<VehicleTemporary>(
                vehParams,
                R4MEInfrastructureSettingsV5.VehicleTemporary,
                HttpMethodType.Post,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Execute a vehicle order
        /// </summary>
        /// <param name="vehOrderParams">Vehicle order parameters</param>
        /// <param name="resultResponse">Error response</param>
        /// <returns>Created vehicle order</returns>
        public VehicleOrderResponse ExecuteVehicleOrder(VehicleOrderParameters vehOrderParams,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<VehicleOrderWireResponse>(
                vehOrderParams,
                R4MEInfrastructureSettingsV5.VehicleExecuteOrder,
                HttpMethodType.Post,
                out resultResponse);

            return result == null ? null : new VehicleOrderResponse
            {
                VehicleId = result.VehicleId ?? result.LegacyVehicleId,
                OrderId = result.OrderId ?? result.LegacyOrderId
            };
        }

        [DataContract]
        private sealed class VehicleOrderWireResponse
        {
            [DataMember(Name = "vehicle_id")]
            public string VehicleId { get; set; }

            [DataMember(Name = "order_id")]
            public int? OrderId { get; set; }

            [DataMember(Name = "VehicleId")]
            public string LegacyVehicleId { get; set; }

            [DataMember(Name = "OrderId")]
            public int? LegacyOrderId { get; set; }
        }

        /// <summary>
        ///     Get latest vehicle locations by specified vehicle IDs.
        /// </summary>
        /// <param name="vehParams">Vehicle query parameters containing vehicle IDs.</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Data with vehicles</returns>
        public VehicleLocationResponse GetVehicleLocations(VehicleParameters vehParams,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<VehicleLocationWireResponse>(
                vehParams,
                R4MEInfrastructureSettingsV5.VehicleLocation,
                HttpMethodType.Get,
                out resultResponse);

            if (result == null) return null;
            return new VehicleLocationResponse
            {
                Data = result.Data == null ? null : Array.ConvertAll(result.Data, item => item?.ToVehicleLocation())
            };
        }

        // Keep the public model's standalone serialization unchanged while reading the endpoint's wire names.
        [DataContract]
        private sealed class VehicleLocationWireResponse
        {
            [DataMember(Name = "data")]
            public VehicleLocationWireItem[] Data { get; set; }
        }

        [DataContract]
        private sealed class VehicleLocationWireItem
        {
            private string _vehicleId;
            private long? _activityTimestamp;
            private double? _latitude;
            private double? _longitude;
            private bool _hasVehicleId;
            private bool _hasActivityTimestamp;
            private bool _hasLatitude;
            private bool _hasLongitude;

            [DataMember(Name = "vehicle_id")]
            public string VehicleId
            {
                get => _vehicleId;
                set { _vehicleId = value; _hasVehicleId = true; }
            }

            [DataMember(Name = "activity_timestamp")]
            public long? ActivityTimestamp
            {
                get => _activityTimestamp;
                set { _activityTimestamp = value; _hasActivityTimestamp = true; }
            }

            [DataMember(Name = "lat")]
            public double? Latitude
            {
                get => _latitude;
                set { _latitude = value; _hasLatitude = true; }
            }

            [DataMember(Name = "lng")]
            public double? Longitude
            {
                get => _longitude;
                set { _longitude = value; _hasLongitude = true; }
            }

            // The previous DataContract reader recognized these CLR property names on the unmarked public item.
            [DataMember(Name = "VehicleId")]
            public string LegacyVehicleId { get; set; }

            [DataMember(Name = "ActivityTimestamp")]
            public long? LegacyActivityTimestamp { get; set; }

            [DataMember(Name = "Latitude")]
            public double? LegacyLatitude { get; set; }

            [DataMember(Name = "Longitude")]
            public double? LegacyLongitude { get; set; }

            public VehicleLocationItem ToVehicleLocation()
            {
                return new VehicleLocationItem
                {
                    VehicleId = _hasVehicleId ? _vehicleId : LegacyVehicleId,
                    ActivityTimestamp = _hasActivityTimestamp ? _activityTimestamp : LegacyActivityTimestamp,
                    Latitude = _hasLatitude ? _latitude : LegacyLatitude,
                    Longitude = _hasLongitude ? _longitude : LegacyLongitude
                };
            }
        }

        /// <summary>
        ///     Get the Vehicle by specifying vehicle ID.
        /// </summary>
        /// <param name="vehicleId">Vehicle ID</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Vehicle object</returns>
        public Vehicle GetVehicleById(string vehicleId, out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<Vehicle>(
                new VehicleParameters(),
                R4MEInfrastructureSettingsV5.Vehicles + "/" + vehicleId,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Get the Vehicle track by specifying vehicle ID.
        /// </summary>
        /// <param name="vehicleId">Vehicle ID</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Vehicle track object</returns>
        public VehicleTrackResponse GetVehicleTrack(string vehicleId, out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<VehicleTrackResponse>(
                new VehicleParameters(),
                R4MEInfrastructureSettingsV5.Vehicles + "/" + vehicleId + "/" + "track",
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        /// <summary>Reads a vehicle track by numeric ID with optional start and end dates.</summary>
        /// <param name="vehicleId">The numeric ID for the vehicle track.</param>
        /// <param name="startDate">Optional first calendar date in the request.</param>
        /// <param name="endDate">Optional last calendar date in the request.</param>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete track response, or null on failure or an empty/null response.</returns>
        public JObject GetVehicleTrackByDate(long vehicleId, DateTime? startDate, DateTime? endDate,
            out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            if (startDate.HasValue)
                parameters.ParametersCollection.Add("start", startDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (endDate.HasValue)
                parameters.ParametersCollection.Add("end", endDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

            var endpoint = R4MEInfrastructureSettingsV5.Vehicles + "/" +
                vehicleId.ToString(CultureInfo.InvariantCulture) + "/track";
            var json = GetStringResponseFromAPI(parameters, endpoint, HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>Reads the published V5 device tracking history for an explicit vehicle ID.</summary>
        /// <param name="vehicleId">The nonblank vehicle ID, encoded as one query value.</param>
        /// <param name="resultResponse">A fixed error description for invalid input or request failure.</param>
        /// <returns>The original bytes for a complete HTTP response, or null when none is available.</returns>
        public byte[] GetDeviceTrackingHistory(string vehicleId, out ResultResponse resultResponse)
        {
            if (string.IsNullOrWhiteSpace(vehicleId) || string.IsNullOrWhiteSpace(_mApiKey))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A vehicle ID and Route4Me API key are required."));
                return null;
            }

            var result = Task.Run(() => GetDeviceTrackingHistoryAsync(vehicleId)).GetAwaiter().GetResult();
            resultResponse = result.Item2;
            return result.Item1;
        }

        private async Task<Tuple<byte[], ResultResponse>> GetDeviceTrackingHistoryAsync(string vehicleId)
        {
            try
            {
                var url = R4MEInfrastructureSettingsV5.MainHost + "/gps?api_key=" +
                    Uri.EscapeDataString(_mApiKey) + "&format=json&vehicle_id=" + Uri.EscapeDataString(vehicleId);
                var client = _routeExportClient ?? RouteExportClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                using (var response = await client.SendAsync(request).ConfigureAwait(false))
                {
                    var body = response.Content == null ? Array.Empty<byte>() :
                        await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (response.StatusCode == HttpStatusCode.OK)
                        return Tuple.Create(body, (ResultResponse)null);

                    var status = (int)response.StatusCode;
                    var error = BuildErrorResponse(new HttpRequestException("Device tracking history request failed (HTTP " +
                        status.ToString(CultureInfo.InvariantCulture) + ")."));
                    error.Code = status;
                    return Tuple.Create(body, error);
                }
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create((byte[])null, BuildErrorResponse(new TimeoutException(
                    "Device tracking history request was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create((byte[])null, BuildErrorResponse(new HttpRequestException(
                    "Device tracking history request failed.")));
            }
        }

        /// <summary>Exports a member's tracking history in JSON format.</summary>
        /// <param name="memberId">The member ID, formatted as an invariant integer.</param>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete JSON export, including all data rows and additional fields.</returns>
        public JObject ExportMemberTrackingHistory(long memberId, out ResultResponse resultResponse)
        {
            var parameters = new GenericParameters();
            parameters.ParametersCollection.Add("format", "json");
            parameters.ParametersCollection.Add("member_id", memberId.ToString(CultureInfo.InvariantCulture));
            var json = GetStringResponseFromAPI(parameters, R4MEInfrastructureSettingsV5.MemberTrackingHistoryExport,
                HttpMethodType.Get, out resultResponse);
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>
        ///     Get the vehicle profiles, with optional pagination.
        /// </summary>
        /// <param name="profileParams">Vehicle profile request parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>The data including list of the vehicle profiles.</returns>
        public VehicleProfilesResponse GetVehicleProfiles(VehicleProfileParameters profileParams,
            out ResultResponse resultResponse)
        {
            if (profileParams == null || profileParams.WithPagination)
                return GetJsonObjectFromAPI<VehicleProfilesResponse>(profileParams,
                    R4MEInfrastructureSettingsV5.VehicleProfiles, HttpMethodType.Get, out resultResponse);

            var json = GetStringResponseFromAPI(profileParams, R4MEInfrastructureSettingsV5.VehicleProfiles,
                HttpMethodType.Get, out resultResponse);
            if (json == null) return null;

            try
            {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    // The nonpaginated API returns an array. Retain the existing model and
                    // DataContract parser, including compatibility with object envelopes.
                    if (json.TrimStart().StartsWith("[", StringComparison.Ordinal))
                        return new VehicleProfilesResponse { Data = stream.ReadObject<VehicleProfile[]>() };
                    return stream.ReadObject<VehicleProfilesResponse>();
                }
            }
            catch (Exception exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>
        ///     Create a vehicle profile.
        /// </summary>
        /// <param name="vehicleProfileParams">Vehicle profile body parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Created vehicle profile</returns>
        public VehicleProfile CreateVehicleProfile(VehicleProfile vehicleProfileParams,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<VehicleProfile>(
                vehicleProfileParams,
                R4MEInfrastructureSettingsV5.VehicleProfiles,
                HttpMethodType.Post,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Remove a vehicle profile from database.
        ///     TO DO: adjust response structure.
        /// </summary>
        /// <param name="vehicleProfileParams">Vehicle profile parameter containing a vehicle profile ID </param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Removed vehicle profile</returns>
        public object DeleteVehicleProfile(VehicleProfileParameters vehicleProfileParams,
            out ResultResponse resultResponse)
        {
            if ((vehicleProfileParams?.VehicleProfileId ?? 0) < 1)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The vehicle ID is not specified"}}
                    }
                };

                return null;
            }

            var result = GetJsonObjectFromAPI<object>(new GenericParameters(),
                R4MEInfrastructureSettingsV5.VehicleProfiles + "/" + vehicleProfileParams.VehicleProfileId,
                HttpMethodType.Delete,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Get vehicle profile by ID.
        /// </summary>
        /// <param name="vehicleProfileParams">Vehicle profile parameter containing a vehicle profile ID </param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Vehicle profile</returns>
        public VehicleProfile GetVehicleProfileById(VehicleProfileParameters vehicleProfileParams,
            out ResultResponse resultResponse)
        {
            if ((vehicleProfileParams?.VehicleProfileId ?? 0) < 1)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The vehicle ID is not specified"}}
                    }
                };

                return null;
            }

            var result = GetJsonObjectFromAPI<VehicleProfile>(
                new VehicleParameters(),
                R4MEInfrastructureSettingsV5.VehicleProfiles + "/" + vehicleProfileParams.VehicleProfileId,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Get vehicle by license plate.
        /// </summary>
        /// <param name="vehicleProfileParams">Vehicle parameter containing vehicle license plate</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Vehicle</returns>
        public VehicleResponse GetVehicleByLicensePlate(VehicleParameters vehicleParams,
            out ResultResponse resultResponse)
        {
            if ((vehicleParams?.VehicleLicensePlate?.Length ?? 0) < 1)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The vehicle license plate is not specified"}}
                    }
                };

                return null;
            }

            var json = GetStringResponseFromAPI(
                vehicleParams,
                R4MEInfrastructureSettingsV5.VehicleLicense,
                HttpMethodType.Get,
                out resultResponse);

            if (json == null) return null;
            try
            {
                var bytes = Encoding.UTF8.GetBytes(json);
                using (var stream = new MemoryStream(bytes))
                {
                    // Keep the original serializer and wrapped response semantics.
                    var result = stream.ReadObject<VehicleResponse>();
                    if (result == null || result.Data != null || !HasBareVehicleLicenseFields(bytes))
                        return result;

                    stream.Position = 0;
                    result.Data = new DataVehicle { Vehicle = stream.ReadObject<VehicleReduced>() };
                    return result;
                }
            }
            catch (Exception exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        private static bool HasBareVehicleLicenseFields(byte[] json)
        {
            // Use the same JSON reader and quotas as DataContractJsonSerializer.
            // Inspect names only: values still reach the typed reader unchanged.
            using (var reader = System.Runtime.Serialization.Json.JsonReaderWriterFactory.CreateJsonReader(
                json, System.Xml.XmlDictionaryReaderQuotas.Max))
            {
                reader.MoveToContent();
                if (reader.GetAttribute("type") != "object") return false;
                reader.ReadStartElement();
                var hasVehicleField = false;
                while (reader.MoveToContent() == System.Xml.XmlNodeType.Element)
                {
                    // An explicit legacy envelope, including data:null, takes precedence.
                    if (reader.LocalName == "data") return false;
                    switch (reader.LocalName)
                    {
                        case "vehicle_id":
                        case "vehicle_alias":
                        case "vehicle_vin":
                        case "vehicle_license_plate":
                        case "vehicle_make":
                        case "vehicle_model_year":
                        case "vehicle_model":
                        case "vehicle_year_acquired":
                        case "vehicle_cost_new":
                        case "purchased_new":
                        case "license_start_date":
                        case "license_end_date":
                        case "is_operational":
                            hasVehicleField = true;
                            break;
                    }
                    reader.Skip();
                }
                return hasVehicleField;
            }
        }

        /// <summary>Searches the specified vehicles by location and retains each complete response row.</summary>
        /// <param name="searchParams">Vehicle IDs and the latitude/longitude used for the search.</param>
        /// <param name="resultResponse">The error response when validation, the request or response parsing fails.</param>
        /// <returns>Rows containing vehicle, vehicleLocation, distance and any additional response fields.</returns>
        public JObject[] SearchVehiclesByLocation(VehicleSearchParameters searchParams, out ResultResponse resultResponse)
        {
            if (searchParams?.VehicleIDs == null || !searchParams.Latitude.HasValue || !searchParams.Longitude.HasValue)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "VehicleIDs, Latitude and Longitude are required.", nameof(searchParams)));
                return null;
            }
            if (double.IsNaN(searchParams.Latitude.Value) || double.IsInfinity(searchParams.Latitude.Value) ||
                double.IsNaN(searchParams.Longitude.Value) || double.IsInfinity(searchParams.Longitude.Value))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Latitude and Longitude must be finite numbers.", nameof(searchParams)));
                return null;
            }
            foreach (var id in searchParams.VehicleIDs)
                if (id == null || id.Length != 32 || !Guid.TryParseExact(id, "N", out _))
                {
                    resultResponse = BuildErrorResponse(new ArgumentException(
                        "Each vehicle ID must be a 32-character hexadecimal string.", nameof(searchParams)));
                    return null;
                }

            var body = new JObject
            {
                ["vehicle_ids"] = new JArray(searchParams.VehicleIDs),
                ["lat"] = searchParams.Latitude.Value,
                ["lng"] = searchParams.Longitude.Value
            };
            string json;
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), R4MEInfrastructureSettingsV5.VehicleSearch,
                    HttpMethodType.Post, content, true, out resultResponse);
            }
            if (json == null) return null;
            try
            {
                return JsonConvert.DeserializeObject<JObject[]>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        /// <summary>
        ///     Search vehicles by sending request body.
        /// </summary>
        /// <param name="searchParams">Search parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>An array of the found vehicles</returns>
        [ObsoleteAttribute("This method is deprecated until resolving the response issue.")]
        public Vehicle[] SearchVehicles(VehicleSearchParameters searchParams, out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<Vehicle[]>(
                searchParams,
                R4MEInfrastructureSettingsV5.VehicleSearch,
                HttpMethodType.Post,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Update a vehicle
        /// </summary>
        /// <param name="vehicleParams">Vehicle body parameters</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Updated vehicle </returns>
        public Vehicle UpdateVehicle(Vehicle vehicleParams, out ResultResponse resultResponse)
        {
            if ((vehicleParams?.VehicleId?.Length ?? 0) != 32)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The vehicle ID is not specified"}}
                    }
                };

                return null;
            }

            var updateBodyJsonString = R4MeUtils.SerializeObjectToJson(vehicleParams, false);

            var content = new StringContent(updateBodyJsonString, Encoding.UTF8, "application/json");

            var genParams = new RouteParametersQuery();

            var result = GetJsonObjectFromAPI<Vehicle>(
                genParams,
                R4MEInfrastructureSettingsV5.Vehicles + "/" + vehicleParams.VehicleId,
                HttpMethodType.Patch,
                content,
                out resultResponse);

            return result;
        }

        /// <summary>Updates only the supplied vehicle-profile fields using an application/json PATCH body.</summary>
        /// <param name="vehicleProfileId">The integer profile ID, validated by the API.</param>
        /// <param name="changes">The fields to send. Omitted fields are not added; explicit nulls are retained.</param>
        /// <param name="resultResponse">The error response when the input, request or response JSON is invalid.</param>
        /// <returns>The complete updated vehicle-profile JSON object, or null on failure or an empty/null response.</returns>
        public JObject PatchVehicleProfile(long vehicleProfileId, JObject changes, out ResultResponse resultResponse)
        {
            if (changes == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(changes)));
                return null;
            }

            var response = Task.Run(() => PatchVehicleProfileCoreAsync(vehicleProfileId, changes)).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private async Task<Tuple<JObject, ResultResponse>> PatchVehicleProfileCoreAsync(long vehicleProfileId, JObject changes)
        {
            try
            {
                var endpoint = R4MEInfrastructureSettingsV5.VehicleProfiles + "/" +
                    vehicleProfileId.ToString(CultureInfo.InvariantCulture);
                var uri = new Uri(endpoint + new GenericParameters().Serialize(_mApiKey));
                using (var holder = _acquireHttpClientHolder(uri.GetLeftPart(UriPartial.Authority)))
                using (var request = new HttpRequestMessage(new HttpMethod("PATCH"), new Uri(uri.PathAndQuery, UriKind.Relative))
                {
                    Content = new StringContent(changes.DeepClone().ToString(Formatting.None), Encoding.UTF8, "application/json")
                })
                using (var response = await holder.HttpClient.SendAsync(request).ConfigureAwait(false))
                {
                    var body = response.Content == null ? string.Empty :
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (response.IsSuccessStatusCode)
                    {
                        var result = JsonConvert.DeserializeObject<JObject>(body, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        });
                        return Tuple.Create(result, (ResultResponse)null);
                    }

                    ResultResponse error = null;
                    if (response.Content is StreamContent)
                    {
                        try
                        {
                            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(body)))
                                error = stream.ReadObject<ResultResponse>();
                        }
                        catch (Exception)
                        {
                            // Keep response text that does not match the existing error contract.
                        }
                    }
                    if (error?.Messages == null || error.Messages.Count == 0)
                    {
                        error = new ResultResponse
                        {
                            Code = (int)response.StatusCode,
                            Messages = new Dictionary<string, string[]>
                            {
                                { response.Content is StreamContent ? "Response" : "ErrorMessageContent", new[] { body } }
                            }
                        };
                    }
                    error.Status = false;
                    return Tuple.Create((JObject)null, error);
                }
            }
            catch (Exception exception)
            {
                return Tuple.Create((JObject)null, BuildErrorResponse(exception));
            }
        }

        /// <summary>
        ///     Update a vehicle profile.
        /// </summary>
        /// <param name="profileParams">Vehicle profile object as body payload</param>
        /// <param name="resultResponse">Failing response</param>
        /// <returns>Updated vehicle profile</returns>
        public VehicleProfile UpdateVehicleProfile(VehicleProfile profileParams, out ResultResponse resultResponse)
        {
            if ((profileParams?.VehicleProfileId ?? 0) < 1)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The vehicle profile ID is not specified"}}
                    }
                };

                return null;
            }

            var updateBodyJsonString = R4MeUtils.SerializeObjectToJson(profileParams, false);

            var content = new StringContent(updateBodyJsonString, Encoding.UTF8, "application/json");

            var genParams = new RouteParametersQuery();

            var result = GetJsonObjectFromAPI<VehicleProfile>(
                genParams,
                R4MEInfrastructureSettingsV5.VehicleProfiles + "/" + profileParams.VehicleProfileId,
                HttpMethodType.Patch,
                content,
                out resultResponse);

            return result;
        }

        #endregion

        #region Vehicle Capacity Profile Deletion

        /// <summary>Deletes a vehicle capacity profile by its integer ID.</summary>
        /// <param name="vehicleCapacityProfileId">The capacity profile ID, validated by the API.</param>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete returned capacity profile JSON, without inferring a status or reshaping an envelope.</returns>
        public JObject DeleteVehicleCapacityProfile(long vehicleCapacityProfileId, out ResultResponse resultResponse)
        {
            var endpoint = R4MEInfrastructureSettingsV5.VehicleCapacityProfiles + "/" +
                vehicleCapacityProfileId.ToString(CultureInfo.InvariantCulture);
            string json;
            // Explicit empty content prevents the shared DELETE transport from inventing a JSON body.
            using (var content = new ByteArrayContent(Array.Empty<byte>()))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, HttpMethodType.Delete,
                    content, true, out resultResponse);
            }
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
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Territories

        /// <summary>Lists V5 territories and any requested address and order details.</summary>
        /// <param name="parameters">Optional filters. Null uses the server defaults.</param>
        /// <param name="resultResponse">The error response when the request or response parsing fails.</param>
        /// <returns>The complete territory response as a JSON object or array, or null on failure or an absent response.</returns>
        public JToken ListTerritories(TerritoryListParameters parameters, out ResultResponse resultResponse)
        {
            var request = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) request.ParametersCollection.Add("api_key", _mApiKey);
            if (parameters != null)
            {
                if (parameters.Latitude.HasValue)
                    request.ParametersCollection.Add("lat", parameters.Latitude.Value.ToString("R", CultureInfo.InvariantCulture));
                if (parameters.Longitude.HasValue)
                    request.ParametersCollection.Add("lng", parameters.Longitude.Value.ToString("R", CultureInfo.InvariantCulture));
                if (parameters.Date != null) request.ParametersCollection.Add("date", parameters.Date);
                if (parameters.ScheduledStart != null)
                    request.ParametersCollection.Add("scheduled_start", parameters.ScheduledStart);
                if (parameters.ScheduledEnd != null)
                    request.ParametersCollection.Add("scheduled_end", parameters.ScheduledEnd);
                if (parameters.IncludeAddresses.HasValue)
                    request.ParametersCollection.Add("addresses", parameters.IncludeAddresses.Value ? "1" : "0");
                if (parameters.IncludeOrders.HasValue)
                    request.ParametersCollection.Add("orders", parameters.IncludeOrders.Value ? "1" : "0");
                if (parameters.IncludeAddressCount.HasValue)
                    request.ParametersCollection.Add("addresses_count", parameters.IncludeAddressCount.Value ? "1" : "0");
                if (parameters.IncludeOrderCount.HasValue)
                    request.ParametersCollection.Add("orders_count", parameters.IncludeOrderCount.Value ? "1" : "0");
            }

            try
            {
                var json = GetJsonObjectFromAPI<string>(request, R4MEInfrastructureSettingsV5.Territories,
                    HttpMethodType.Get, null, true, out resultResponse, useParameterApiKey: true);
                if (resultResponse != null)
                {
                    resultResponse = BuildErrorResponse(new HttpRequestException("V5 territory list request failed."));
                    return null;
                }
                if (string.IsNullOrWhiteSpace(json)) return null;

                var response = JsonConvert.DeserializeObject<JToken>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
                if (response == null || response.Type == JTokenType.Null) return null;
                if (response is JObject || response is JArray) return response;
            }
            catch (UriFormatException)
            {
                resultResponse = BuildErrorResponse(new HttpRequestException("V5 territory list request failed."));
                return null;
            }
            catch (JsonException)
            {
                // Use the same error for malformed JSON and an unexpected root type.
            }

            resultResponse = BuildErrorResponse(new JsonSerializationException(
                "V5 territory list response was not a JSON object or array."));
            return null;
        }

        #endregion

        #region Facilities

        /// <summary>Lists facilities with optional search, pagination, status filtering and sorting.</summary>
        /// <param name="options">Optional search text, pagination, status and sort fields.</param>
        /// <param name="resultResponse">The error response when the request fails or JSON is invalid.</param>
        /// <returns>The complete facility collection, including its pagination information.</returns>
        public JObject GetFacilities(FacilityListOptions options, out ResultResponse resultResponse)
        {
            var request = new GenericParameters();
            if (options != null)
            {
                if (options.SearchQuery != null) request.ParametersCollection.Add("search_query", options.SearchQuery);
                if (options.Page.HasValue)
                    request.ParametersCollection.Add("page", options.Page.Value.ToString(CultureInfo.InvariantCulture));
                if (options.PerPage.HasValue)
                    request.ParametersCollection.Add("per_page", options.PerPage.Value.ToString(CultureInfo.InvariantCulture));
                if (options.Status.HasValue)
                    request.ParametersCollection.Add("filters[status]", options.Status.Value.ToString(CultureInfo.InvariantCulture));
                if (options.OrderBy != null)
                {
                    foreach (var sort in options.OrderBy)
                        request.ParametersCollection.Add($"order_by[{sort.Key}]", sort.Value);
                }
            }

            var json = GetStringResponseFromAPI(request, R4MEInfrastructureSettingsV5.Facilities, HttpMethodType.Get,
                out resultResponse);
            return ReadFacilityResponse<JObject>(json, ref resultResponse);
        }

        /// <summary>Gets a facility by its 32-character hexadecimal ID.</summary>
        /// <param name="facilityId">The facility ID returned by the API.</param>
        /// <param name="resultResponse">The error response when the ID is invalid, the request fails or JSON is invalid.</param>
        /// <returns>The complete facility JSON object, or null on failure, JSON null or an empty response.</returns>
        public JObject GetFacility(string facilityId, out ResultResponse resultResponse)
        {
            var endpoint = GetFacilityEndpoint(facilityId, out resultResponse);
            if (endpoint == null) return null;

            var json = GetStringResponseFromAPI(new GenericParameters(), endpoint, HttpMethodType.Get, out resultResponse);
            return ReadFacilityResponse<JObject>(json, ref resultResponse);
        }

        /// <summary>Lists the available V5 facility types.</summary>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete array of facility type objects, or null on failure or an empty or JSON-null response.</returns>
        public JObject[] GetFacilityTypes(out ResultResponse resultResponse)
        {
            return GetFacilityTypeResponse<JObject[]>(R4MEInfrastructureSettingsV5.FacilityTypes, out resultResponse);
        }

        /// <summary>Gets a V5 facility type by its numeric ID.</summary>
        /// <param name="facilityTypeId">The facility_type_id returned by the API.</param>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete facility type object, or null on failure or an empty or JSON-null response.</returns>
        public JObject GetFacilityType(long facilityTypeId, out ResultResponse resultResponse)
        {
            var endpoint = R4MEInfrastructureSettingsV5.FacilityTypes + "/" +
                facilityTypeId.ToString(CultureInfo.InvariantCulture);
            return GetFacilityTypeResponse<JObject>(endpoint, out resultResponse);
        }

        /// <summary>Lists facility types through the /facilities/types compatibility endpoint.</summary>
        /// <param name="resultResponse">The error response when the request or JSON parsing fails.</param>
        /// <returns>The complete object containing the types under data, or null when unavailable.</returns>
        public JObject GetLegacyFacilityTypes(out ResultResponse resultResponse)
        {
            return GetLegacyFacilityTypeResponse(R4MEInfrastructureSettingsV5.LegacyFacilityTypes, out resultResponse);
        }

        /// <summary>Gets a facility type through the /facilities/types/{id} compatibility endpoint.</summary>
        /// <param name="facilityTypeId">The non-negative facility_type_id to retrieve.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete facility type object, or null when unavailable.</returns>
        public JObject GetLegacyFacilityType(long facilityTypeId, out ResultResponse resultResponse)
        {
            if (facilityTypeId < 0)
            {
                resultResponse = BuildErrorResponse(new ArgumentOutOfRangeException(nameof(facilityTypeId),
                    "A non-negative facility type ID is required."));
                return null;
            }

            var endpoint = R4MEInfrastructureSettingsV5.LegacyFacilityTypes + "/" +
                facilityTypeId.ToString(CultureInfo.InvariantCulture);
            return GetLegacyFacilityTypeResponse(endpoint, out resultResponse);
        }

        private JObject GetLegacyFacilityTypeResponse(string endpoint, out ResultResponse resultResponse)
        {
            var result = GetFacilityTypeResponse<JObject>(endpoint, out resultResponse);
            if (resultResponse != null)
            {
                var code = resultResponse.Code;
                var exitCode = resultResponse.ExitCode;
                resultResponse = BuildErrorResponse(new HttpRequestException("Legacy facility type request failed."));
                resultResponse.Code = code;
                resultResponse.ExitCode = exitCode;
            }

            return result;
        }

        private T GetFacilityTypeResponse<T>(string endpoint, out ResultResponse resultResponse) where T : class
        {
            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);

            var json = GetJsonObjectFromAPI<string>(parameters, endpoint, HttpMethodType.Get, null, true,
                out resultResponse, useParameterApiKey: true);
            return ReadFacilityResponse<T>(json, ref resultResponse);
        }

        /// <summary>Creates a facility.</summary>
        /// <param name="facility">The facility alias, address, coordinates and facility types, with any optional fields.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete created facility object, or null on failure or an empty or JSON-null response.</returns>
        /// <example>
        /// <code>
        /// var facility = new JObject
        /// {
        ///     ["facility_alias"] = "North Depot",
        ///     ["address"] = "123 Main Street",
        ///     ["coordinates"] = new JObject { ["lat"] = 40.71, ["lng"] = -74.01 },
        ///     ["facility_types"] = new JArray(new JObject { ["facility_type_id"] = 123, ["is_default"] = true })
        /// };
        /// var created = manager.CreateFacility(facility, out var error);
        /// </code>
        /// </example>
        public JObject CreateFacility(JObject facility, out ResultResponse resultResponse)
        {
            if (facility == null ||
                facility["facility_alias"]?.Type != JTokenType.String ||
                facility["address"]?.Type != JTokenType.String ||
                facility["coordinates"]?.Type != JTokenType.Object ||
                facility["facility_types"]?.Type != JTokenType.Array)
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "Facility creation requires facility_alias and address strings, a coordinates object and a facility_types array.",
                    nameof(facility)));
                return null;
            }

            var parameters = new GenericParameters();
            if (!string.IsNullOrEmpty(_mApiKey)) parameters.ParametersCollection.Add("api_key", _mApiKey);
            string json;
            using (var content = new StringContent(facility.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(parameters, R4MEInfrastructureSettingsV5.Facilities,
                    HttpMethodType.Post, content, true, out resultResponse, useParameterApiKey: true);
            }
            return ReadFacilityResponse<JObject>(json, ref resultResponse);
        }

        /// <summary>Updates a facility by its 32-character hexadecimal ID.</summary>
        /// <param name="facilityId">The facility ID returned by the API.</param>
        /// <param name="facility">The facility update payload, including all fields required by the API.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete updated facility JSON object, or null on failure or an empty/null response.</returns>
        public JObject UpdateFacility(string facilityId, JObject facility, out ResultResponse resultResponse)
        {
            var endpoint = GetFacilityEndpoint(facilityId, out resultResponse);
            if (endpoint == null) return null;
            if (facility == null)
            {
                resultResponse = BuildErrorResponse(new ArgumentNullException(nameof(facility)));
                return null;
            }

            string json;
            using (var content = new StringContent(facility.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, HttpMethodType.Put,
                    content, true, out resultResponse);
            }
            return ReadFacilityResponse<JObject>(json, ref resultResponse);
        }

        /// <summary>Deletes a facility by its 32-character hexadecimal ID.</summary>
        /// <param name="facilityId">The facility ID returned by the API.</param>
        /// <param name="resultResponse">The error response when validation, the request or JSON parsing fails.</param>
        /// <returns>The complete facility rows returned by the API, or null on failure or an empty/null response.</returns>
        public JObject[] DeleteFacility(string facilityId, out ResultResponse resultResponse)
        {
            var endpoint = GetFacilityEndpoint(facilityId, out resultResponse);
            if (endpoint == null) return null;

            string json;
            // A zero-length content prevents the shared transport from serializing a parameter object.
            using (var content = new ByteArrayContent(Array.Empty<byte>()))
            {
                json = GetJsonObjectFromAPI<string>(new GenericParameters(), endpoint, HttpMethodType.Delete,
                    content, true, out resultResponse);
            }
            return ReadFacilityResponse<JObject[]>(json, ref resultResponse);
        }

        private static string GetFacilityEndpoint(string facilityId, out ResultResponse resultResponse)
        {
            if (facilityId == null || facilityId.Length != 32 || !Guid.TryParseExact(facilityId, "N", out _))
            {
                resultResponse = BuildErrorResponse(new ArgumentException(
                    "A 32-character hexadecimal facility ID is required.", nameof(facilityId)));
                return null;
            }

            resultResponse = null;
            return R4MEInfrastructureSettingsV5.Facilities + "/" + Uri.EscapeDataString(facilityId);
        }

        private static T ReadFacilityResponse<T>(string json, ref ResultResponse resultResponse) where T : class
        {
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<T>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        #endregion

        #region Teleamtics Platform

        /// <summary>Lists a page of connections from the production V5 telematics API.</summary>
        /// <param name="parameters">Optional token filter and page settings. Null leaves defaults to the API.</param>
        /// <param name="resultResponse">The error response when validation, the request or response parsing fails.</param>
        /// <returns>Complete connection JSON rows, or null on failure or an empty/null response.</returns>
        /// <remarks>Connection rows can contain confidential account and vendor fields. Do not log the response.
        /// A supplied connection token requires a nonblank manager API key and uses a bodyless request
        /// without redirects or cookies and fixed diagnostics.</remarks>
        public JObject[] ListTelematicsConnections(TelematicsConnectionListParameters parameters, out ResultResponse resultResponse)
        {
            var request = new GenericParameters();
            if (parameters != null)
            {
                if (parameters.Page.HasValue && parameters.Page.Value < 1)
                {
                    resultResponse = BuildErrorResponse(new ArgumentOutOfRangeException(nameof(parameters), "Page must be at least 1."));
                    return null;
                }
                if (parameters.PerPage.HasValue && (parameters.PerPage.Value < 1 || parameters.PerPage.Value > 100))
                {
                    resultResponse = BuildErrorResponse(new ArgumentOutOfRangeException(nameof(parameters), "PerPage must be between 1 and 100."));
                    return null;
                }
                if (parameters.Page.HasValue)
                    request.ParametersCollection.Add("page", parameters.Page.Value.ToString(CultureInfo.InvariantCulture));
                if (parameters.PerPage.HasValue)
                    request.ParametersCollection.Add("per_page", parameters.PerPage.Value.ToString(CultureInfo.InvariantCulture));

                if (parameters.ConnectionToken != null)
                {
                    if (string.IsNullOrWhiteSpace(_mApiKey))
                    {
                        resultResponse = BuildErrorResponse(new ArgumentException(
                            "An API key is required for a token-filtered telematics connection lookup."));
                        return null;
                    }
                    request.ParametersCollection.Add("connection_token", parameters.ConnectionToken);
                    request.ParametersCollection.Add("api_key", _mApiKey);
                    var response = Task.Run(() => ListTelematicsConnectionsByTokenAsync(request))
                        .GetAwaiter().GetResult();
                    resultResponse = response.Item2;
                    return response.Item1;
                }
            }

            var json = GetStringResponseFromAPI(request, R4MEInfrastructureSettingsV5.TelematicsConnections,
                HttpMethodType.Get, out resultResponse);
            if (json == null) return null;

            try
            {
                return JsonConvert.DeserializeObject<JObject[]>(json, new JsonSerializerSettings
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                });
            }
            catch (JsonException exception)
            {
                resultResponse = BuildErrorResponse(exception);
                return null;
            }
        }

        private async Task<Tuple<JObject[], ResultResponse>> ListTelematicsConnectionsByTokenAsync(
            GenericParameters parameters)
        {
            try
            {
                var client = _routeExportClient ?? RouteExportClient.Value;
                using (var request = new HttpRequestMessage(HttpMethod.Get,
                    R4MEInfrastructureSettingsV5.TelematicsConnections + parameters.Serialize()))
                {
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    using (var response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        if (response.StatusCode != HttpStatusCode.OK)
                        {
                            var status = (int)response.StatusCode;
                            var error = BuildErrorResponse(new HttpRequestException(
                                "Telematics connection lookup failed (HTTP " +
                                status.ToString(CultureInfo.InvariantCulture) + ")."));
                            error.Code = status;
                            return Tuple.Create((JObject[])null, error);
                        }

                        var json = response.Content == null ? null :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (string.IsNullOrWhiteSpace(json))
                            return Tuple.Create<JObject[], ResultResponse>(null, null);
                        return Tuple.Create(JsonConvert.DeserializeObject<JObject[]>(json, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        }), (ResultResponse)null);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create((JObject[])null, BuildErrorResponse(new JsonException(
                    "Telematics connection lookup response was not a JSON object array.")));
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create((JObject[])null, BuildErrorResponse(new TimeoutException(
                    "Telematics connection lookup was canceled or timed out.")));
            }
            catch (Exception)
            {
                return Tuple.Create((JObject[])null, BuildErrorResponse(new HttpRequestException(
                    "Telematics connection lookup failed.")));
            }
        }

        #region Connection

        /// <summary>
        ///     Get all registered telematics connections.
        /// </summary>
        /// <param name="resultResponse">Error response</param>
        /// <returns>An array of the Connection type objects</returns>
        public Connection[] GetTelematicsConnections(out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<Connection[]>(
                new GenericParameters(),
                R4MEInfrastructureSettingsV5.TelematicsConnection,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Get a telematics connection by specified access token
        /// </summary>
        /// <param name="connectionParams">
        ///     The telematics query paramaters
        ///     as ConnectionPaameters type object
        /// </param>
        /// <param name="resultResponse">Error response</param>
        /// <returns>A connection type object</returns>
        public Connection GetTelematicsConnectionByToken(ConnectionParameters connectionParams,
            out ResultResponse resultResponse)
        {
            if (connectionParams == null)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The connection parameters are not specified"}}
                    }
                };
                return null;
            }

            var result = GetJsonObjectFromAPI<Connection>(
                new GenericParameters(),
                R4MEInfrastructureSettingsV5.TelematicsConnection + "/" + connectionParams.ConnectionToken,
                HttpMethodType.Get,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Register a telematics connection.
        /// </summary>
        /// <param name="connectionParams">
        ///     The telematics query paramaters
        ///     as ConnectionPaameters type object
        /// </param>
        /// <param name="resultResponse">Error response</param>
        /// <returns>A connection type object</returns>
        public Connection RegisterTelematicsConnection(ConnectionParameters connectionParams,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<Connection>(
                connectionParams,
                R4MEInfrastructureSettingsV5.TelematicsConnection,
                HttpMethodType.Post,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Delete telematics connection account by specified access token.
        /// </summary>
        /// <param name="connectionParams">
        ///     The telematics query paramaters
        ///     as ConnectionPaameters type object
        /// </param>
        /// <param name="resultResponse">Error response</param>
        /// <returns>Removed teleamtics connection</returns>
        public Connection DeleteTelematicsConnection(ConnectionParameters connectionParams,
            out ResultResponse resultResponse)
        {
            if ((connectionParams?.ConnectionToken ?? "").Length < 1)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The connection token is not specified"}}
                    }
                };

                return null;
            }

            var result = GetJsonObjectFromAPI<Connection>(new GenericParameters(),
                R4MEInfrastructureSettingsV5.TelematicsConnection + "/" + connectionParams.ConnectionToken,
                HttpMethodType.Delete,
                out resultResponse);

            return result;
        }

        /// <summary>
        ///     Update telemetics connection's account
        /// </summary>
        /// <param name="connectionParams">
        ///     The telematics query paramaters
        ///     as ConnectionPaameters type object
        /// </param>
        /// <param name="resultResponse">Error response</param>
        /// <returns>Updated teleamtics connection</returns>
        public Connection UpdateTelematicsConnection(ConnectionParameters connectionParams,
            out ResultResponse resultResponse)
        {
            if ((connectionParams?.ConnectionToken ?? "").Length < 1)
            {
                resultResponse = new ResultResponse
                {
                    Status = false,
                    Messages = new Dictionary<string, string[]>
                    {
                        {"Error", new[] {"The connection token is not specified"}}
                    }
                };

                return null;
            }

            var result = GetJsonObjectFromAPI<Connection>(
                connectionParams,
                R4MEInfrastructureSettingsV5.TelematicsConnection + "/" + connectionParams.ConnectionToken,
                HttpMethodType.Put,
                out resultResponse);

            return result;
        }

        #endregion

        #endregion

        #region Generic Methods

        public string GetStringResponseFromAPI(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            out ResultResponse resultResponse)
        {
            var result = GetJsonObjectFromAPI<string>(optimizationParameters,
                url,
                httpMethod,
                true,
                out resultResponse);

            return result;
        }


        public T GetJsonObjectFromAPI<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            out ResultResponse resultResponse)
            where T : class
        {
            var result = GetJsonObjectFromAPI<T>(optimizationParameters,
                url,
                httpMethod,
                false,
                out resultResponse);

            return result;
        }

        public T GetJsonObjectFromAPI<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            HttpContent httpContent,
            out ResultResponse resultResponse)
            where T : class
        {
            var result = GetJsonObjectFromAPI<T>(optimizationParameters,
                url,
                httpMethod,
                httpContent,
                false,
                out resultResponse);

            return result;
        }

        internal T GetJsonObjectFromAPI<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            bool isString,
            out ResultResponse resultResponse,
            bool parseWithNewtonJson = false,
            string[] mandatoryFields = null)
            where T : class
        {
            var result = GetJsonObjectFromAPI<T>(optimizationParameters,
                url,
                httpMethod,
                null,
                isString,
                out resultResponse,
                parseWithNewtonJson,
                mandatoryFields);

            return result;
        }

        private Task<Tuple<T, ResultResponse>> GetJsonObjectFromAPIAsync<T>(GenericParameters optimizationParameters,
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

        private async Task<Tuple<T, ResultResponse>> GetJsonObjectFromAPIAsync<T>(
            GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            HttpContent httpContent,
            bool isString)
            where T : class
        {
            //out string errorMessage return this parameter in the tuple

            var result = default(T);
            var resultResponse = default(ResultResponse);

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
                        case HttpMethodType.Patch:
                        case HttpMethodType.Delete:
                        {
                            var isPut = httpMethod == HttpMethodType.Put;
                            var isPatch = httpMethod == HttpMethodType.Patch;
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
                            else if (isPatch)
                            {
                                content.Headers.ContentType = new MediaTypeHeaderValue("application/json-patch+json");
                                response = await httpClientHolder.HttpClient.PatchAsync(uri.PathAndQuery, content).ConfigureAwait(false);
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
                                response = await httpClientHolder.HttpClient.PostAsync(uri.PathAndQuery, content)
                                    .ConfigureAwait(false);
                            }

                            // Check if successful
                            if (response.Content is StreamContent)
                            {
                                var streamTask = await ((StreamContent) response.Content).ReadAsStreamAsync().ConfigureAwait(false);

                                result = isString ? streamTask.ReadString() as T : streamTask.ReadObject<T>();
                            }
                            else if (response.Content
                                .GetType().ToString().ToLower()
                                .Contains("httpconnectionresponsecontent"))
                            {
                                var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                                if (isString)
                                {
                                    result = stream.ReadString() as T;
                                }
                                else
                                {
                                    result = stream.ReadObject<T>();
                                }
                            }
                            else
                            {
                                var streamTask = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);

                                string errorMessageContent = null;

                                if (response.Content.GetType() != typeof(StreamContent))
                                    errorMessageContent = await response.Content.ReadAsStringAsync().ConfigureAwait(false);


                                try
                                {
                                    resultResponse = streamTask.ReadObject<ResultResponse>();
                                }
                                catch // (Exception e)
                                {
                                    resultResponse = default;
                                }

                                if (resultResponse != null && resultResponse.Messages != null &&
                                    resultResponse.Messages.Count > 0)
                                {
                                    //foreach (String error in errorResponse.Errors)
                                    //{
                                    //    if (errorMessage.Length > 0)
                                    //        errorMessage += "; ";
                                    //    errorMessage += error;
                                    //}
                                }
                                else if (errorMessageContent != null)
                                {
                                    resultResponse = new ResultResponse
                                    {
                                        Status = false,
                                        Messages = new Dictionary<string, string[]>
                                        {
                                            {"ErrorMessageContent", new[] {errorMessageContent}}
                                        }
                                    };
                                }
                                else
                                {
                                    var responseStream = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                                    var responseString = responseStream;

                                    resultResponse = new ResultResponse
                                    {
                                        Status = false,
                                        Messages = new Dictionary<string, string[]>
                                        {
                                            {"Response", new[] {responseString}}
                                        }
                                    };
                                }
                            }

                            break;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                resultResponse = BuildErrorResponse(e);
                result = default;
            }

            return new Tuple<T, ResultResponse>(result, resultResponse);
        }


        private T GetJsonObjectFromAPI<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            HttpContent httpContent,
            bool isString,
            out ResultResponse resultResponse,
            bool parseWithNewtonJson = false,
            string[] mandatoryFields = null,
            string additionalQuery = null,
            string patchMediaType = "application/json-patch+json",
            bool useParameterApiKey = false)
            where T : class
        {
            var response = Task.Run(() =>
            {
                var value = GetJsonObjectFromAPICore<T>(optimizationParameters, url, httpMethod,
                    httpContent, isString, out var error, parseWithNewtonJson, mandatoryFields, additionalQuery,
                    patchMediaType, useParameterApiKey);
                return Tuple.Create(value, error);
            }).GetAwaiter().GetResult();
            resultResponse = response.Item2;
            return response.Item1;
        }

        private T GetJsonObjectFromAPICore<T>(GenericParameters optimizationParameters,
            string url,
            HttpMethodType httpMethod,
            HttpContent httpContent,
            bool isString,
            out ResultResponse resultResponse,
            bool parseWithNewtonJson,
            string[] mandatoryFields,
            string additionalQuery,
            string patchMediaType,
            bool useParameterApiKey)
            where T : class
        {
            var result = default(T);
            resultResponse = default;

            var parametersURI = optimizationParameters.Serialize(useParameterApiKey ? null : _mApiKey);
            if (!string.IsNullOrEmpty(additionalQuery))
                parametersURI += (parametersURI.Length > 1 ? "&" : string.Empty) + additionalQuery;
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
                            var response = httpClientHolder.HttpClient.GetStreamAsync(uri.PathAndQuery);
                            response.Wait();

                            if (response.IsCompleted)
                            {
                                using (var stream = response.Result)
                                {
                                    if (isString)
                                    {
                                        result = stream.ReadString() as T;
                                    }
                                    else
                                    {
                                        result = parseWithNewtonJson
                                            ? stream.ReadObjectNew<T>()
                                            : stream.ReadObject<T>();
                                    }
                                }
                            }

                            break;
                        }
                        case HttpMethodType.Post:
                        case HttpMethodType.Put:
                        case HttpMethodType.Patch:
                        case HttpMethodType.Delete:
                        {
                            var isPut = httpMethod == HttpMethodType.Put;
                            var isPatch = httpMethod == HttpMethodType.Patch;
                            var isDelete = httpMethod == HttpMethodType.Delete;
                            HttpContent content = null;
                            if (httpContent != null)
                            {
                                content = httpContent;
                            }
                            else
                            {
                                var jsonString = (mandatoryFields?.Length ?? 0) > 0
                                    ? R4MeUtils.SerializeObjectToJson(optimizationParameters, mandatoryFields)
                                    : R4MeUtils.SerializeObjectToJson(optimizationParameters);
                                content = new StringContent(jsonString);
                                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                            }

                            Task<HttpResponseMessage> response = null;
                            if (isPut)
                            {
                                response = httpClientHolder.HttpClient.PutAsync(uri.PathAndQuery, content);
                            }
                            else if (isPatch)
                            {
                                content.Headers.ContentType = new MediaTypeHeaderValue(patchMediaType);
                                response = httpClientHolder.HttpClient.PatchAsync(uri.PathAndQuery, content);
                            }
                            else if (isDelete)
                            {
                                var request = new HttpRequestMessage
                                {
                                    Content = content,
                                    Method = HttpMethod.Delete,
                                    RequestUri = new Uri(uri.PathAndQuery, UriKind.Relative)
                                };
                                response = httpClientHolder.HttpClient.SendAsync(request);
                            }
                            else
                            {
                                response = httpClientHolder.HttpClient.PostWithTimeoutAsync(uri.PathAndQuery, content);
                            }

                            // Wait for response
                            response.Wait();

                            // Check if successful
                            if (response.IsCompleted &&
                                response.Result.IsSuccessStatusCode &&
                                response.Result.Content is StreamContent)
                            {
                                var streamTask = ((StreamContent) response.Result.Content).ReadAsStreamAsync();
                                streamTask.Wait();

                                if (streamTask.IsCompleted)
                                {
                                    if (isString)
                                    {
                                        result = streamTask.Result.ReadString() as T;
                                    }
                                    else
                                    {
                                        result = parseWithNewtonJson
                                            ? streamTask.Result.ReadObjectNew<T>()
                                            : streamTask.Result.ReadObject<T>();
                                    }
                                }
                            }
                            else if (response.IsCompleted &&
                                     response.Result.IsSuccessStatusCode &&
                                     response.Result.Content
                                         .GetType().ToString().ToLower()
                                         .Contains("httpconnectionresponsecontent"))
                            {
                                var streamTask2 = response.Result.Content.ReadAsStreamAsync();
                                streamTask2.Wait();

                                if (streamTask2.IsCompleted)
                                {
                                    var content2 = response.Result.Content;

                                    if (isString)
                                    {
                                        result = content2.ReadAsStreamAsync().Result.ReadString() as T;
                                    }
                                    else
                                    {
                                        result = parseWithNewtonJson
                                            ? content2.ReadAsStreamAsync().Result.ReadObjectNew<T>()
                                            : content2.ReadAsStreamAsync().Result.ReadObject<T>();
                                    }
                                }
                            }
                            else
                            {
                                Task<Stream> streamTask = null;
                                Task<string> errorMessageContent = null;

                                if (response.Result.Content.GetType() == typeof(StreamContent))
                                    streamTask = ((StreamContent) response.Result.Content).ReadAsStreamAsync();
                                else
                                    errorMessageContent = response.Result.Content.ReadAsStringAsync();
                                //var streamTask = response.Result.Content.GetType() ==typeof(StreamContent) 
                                //    ? ((StreamContent)response.Result.Content).ReadAsStreamAsync() 
                                //    : response.Result.Content.ReadAsStringAsync();

                                streamTask?.Wait();
                                errorMessageContent?.Wait();

                                try
                                {
                                    resultResponse = streamTask.Result.ReadObject<ResultResponse>();
                                }
                                catch // (Exception e)
                                {
                                    resultResponse = default;
                                }


                                if (resultResponse != null && resultResponse.Messages != null &&
                                    resultResponse.Messages.Count > 0)
                                {
                                    //foreach (var error in resultResponse.Messages)
                                    //{
                                    //    if (errorMessage.Length > 0)
                                    //        errorMessage += "; ";
                                    //    errorMessage += error.Key + ":" + error.Value;
                                    //}
                                }
                                else if (errorMessageContent != null)
                                {
                                    resultResponse = new ResultResponse
                                    {
                                        Status = false,
                                        Messages = new Dictionary<string, string[]>
                                        {
                                            {"ErrorMessageContent", new[] {errorMessageContent.Result}}
                                        }
                                    };
                                }
                                else
                                {
                                    var responseStream = response.Result.Content.ReadAsStringAsync();
                                    responseStream.Wait();
                                    var responseString = responseStream.Result;

                                    resultResponse = new ResultResponse
                                    {
                                        Status = false,
                                        Messages = new Dictionary<string, string[]>
                                        {
                                            {"Response", new[] {responseString}}
                                        }
                                    };
                                }
                            }

                            break;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                resultResponse = BuildErrorResponse(e);
                result = default;
            }

            return result;
        }

        internal static ResultResponse BuildErrorResponse(Exception exception)
        {
            var response = new ResultResponse { Status = false };
            if (exception.Message != null)
                response.Messages = new Dictionary<string, string[]> { { "Error", new[] { exception.Message } } };
            if (exception.InnerException?.Message != null)
            {
                if (response.Messages == null) response.Messages = new Dictionary<string, string[]>();
                response.Messages["InnerException Error"] = new[] { exception.InnerException.Message };
            }

            return response;
        }

        #endregion
    }
}
