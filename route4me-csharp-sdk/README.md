# Route4Me Route Optimization SaaS C# SDK (.net core framework)

### Create a V5 custom note type

`Route4MeManagerV5.CreateCustomNoteType` sends `POST /modules/api/v5.0/custom-note-type` with the manager's API key in the query and `{ "type": ..., "values": [...] }` in the JSON body, as shown by the [official cURL request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/CustomNoteTypes/add_new_note_custom_type_data.json). Invoke this explicitly in a test account to add a type:

```csharp
var response = route4MeV5.CreateCustomNoteType("Delivery condition", new[] { "Intact", "Needs review" }, out var error);
if (error != null)
    Console.WriteLine("The request failed.");
else if (response != null)
    Console.WriteLine("The server returned a custom note type response.");
```

The method returns the complete JSON object. The [published schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/custom-note-type.json) describes `result` and `affected`, while the [published cURL response](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/CustomNoteTypes/add_new_note_custom_type_RESPONSE.json) contains `type` and `values`. These fields remain distinct; the SDK does not infer a success flag or affected count from either shape. Empty or JSON-null responses return null, and request or parsing failures set `error`.

Type text and value order, duplicates, empty strings, empty arrays and nulls are sent unchanged for server validation; the caller's array is not modified. The existing V4 `AddCustomNoteType`, V5 list method and sample runner defaults are unchanged.

### List V5 custom note types

`Route4MeManagerV5.GetAllCustomNoteTypes` returns the bare array described by the [V5 custom note type contract](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/custom-note-type.json). The request uses `GET /modules/api/v5.0/custom-note-type` with the manager's API key and no body.

```csharp
var manager = new Route4MeSDK.Route4MeManagerV5(apiKey);
var noteTypes = manager.GetAllCustomNoteTypes(out var error);
if (error == null && noteTypes != null)
    foreach (var noteType in noteTypes)
        if (noteType != null)
            Console.WriteLine($"{noteType.NoteCustomTypeId}: {noteType.NoteCustomType}");
```

The V5 response model retains nullable 64-bit IDs and string value arrays. Request or parsing failures return `null` and set `error`; an empty list remains an empty array. The existing `Route4MeManager.GetAllCustomNoteTypes` and its legacy response model remain unchanged.

### Read and create custom types for V5 notes

`GetNoteCustomTypes` sends the [published bodyless GET](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Notes/get_note_custom_types.sh) to `/modules/api/v5.0/notes/custom-types`. It returns the complete object with `status`, `code`, `data` and additional fields:

```csharp
var collection = route4MeV5.GetNoteCustomTypes(out var error);
if (error == null && collection?["data"] is Newtonsoft.Json.Linq.JArray types)
    Console.WriteLine($"Note types returned: {types.Count}");
```

`CreateNoteCustomType` uses [POST to the same endpoint](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Notes/create_note_custom_type.sh) with the caller's JSON body. Invoke creation explicitly in a test account:

```csharp
var request = new Newtonsoft.Json.Linq.JObject
{
    ["note_custom_type"] = "Delivery condition",
    ["note_custom_type_values"] = new Newtonsoft.Json.Linq.JArray("Intact", "Needs review"),
    ["note_custom_field_type"] = 1
};
var collection = route4MeV5.CreateNoteCustomType(request, out var error);
if (error == null && collection?["data"] is Newtonsoft.Json.Linq.JArray types)
    Console.WriteLine($"Note types returned: {types.Count}");
```

The [published request](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/QueryTypes/V5/Notes/NoteCustomTypeStoreRequest.cs) uses `note_custom_type` and `note_custom_type_values`; the optional `note_custom_field_type` supports values 1–4 in the cited SDK. Supply a non-null object; the API validates individual fields. The SDK sends supplied values and omissions unchanged and leaves the caller's object untouched. Both methods retain the full response, including `note_custom_field_type` within rows, literal date strings and nulls. Empty or JSON-null responses return null without an error; request or parsing failures populate `error`.

These methods use the notes API's collection envelope. The existing `GetAllCustomNoteTypes` and `CreateCustomNoteType` methods continue to use `/modules/api/v5.0/custom-note-type` with their established contracts.

### Authenticate a legacy member with JSON

`Route4MeManager.AuthenticateLegacyMemberJson` sends the legacy JSON `POST https://api.route4me.com/actions/authenticate.php`. It sends the manager's API key in the query and `strEmail`, `strPassword` and `format: "json"` in the JSON body. [Node.js request](https://github.com/route4me/route4me-nodejs-sdk/blob/16eea06670dda25fd48e630a18daf045b59c3d93/src/resources/members.js#L363) and [Python request](https://github.com/route4me/route4me-python-sdk/blob/ba72e2f1bc3a0e63f921b3ab6212cccac027b6fc/route4me/members.py#L84)

```csharp
var authentication = route4Me.AuthenticateLegacyMemberJson(memberEmail, memberPassword, out var error);
```

The full response can contain a session GUID, API key and member settings. Check the returned `status` before treating the member as authenticated. Keep the inputs and the response out of logs. An empty successful response returns null with an empty error string. [Response schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/Members_authenticate_response.json)

### Register a legacy member with JSON

`Route4MeManager.RegisterLegacyMemberJson` sends `POST https://api.route4me.com/actions/register_action.php`, with the configured API key and the explicit plan in the query. The JSON field names follow the published Node client. Supply explicit terms and password-confirmation values and set `format` to the string `json`. [Published Node request](https://github.com/route4me/route4me-nodejs-sdk/blob/16eea06670dda25fd48e630a18daf045b59c3d93/src/resources/members.js#L419)

```csharp
var account = new Newtonsoft.Json.Linq.JObject
{
    ["strIndustry"] = industry,
    ["strFirstName"] = firstName,
    ["strLastName"] = lastName,
    ["strEmail"] = email,
    ["device_type"] = deviceType,
    ["strPassword_1"] = password,
    ["strPassword_2"] = passwordConfirmation,
    ["chkTerms"] = termsDecision,
    ["format"] = "json"
};
var registration = route4Me.RegisterLegacyMemberJson(plan, account, out var error);
```

The full response preserves `status`, the string `session_id` and additional fields. Check the returned status to determine whether signup succeeded. Keep the input and response out of logs. An empty successful response returns null with an empty error string. [Published response shape](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Members/new_account_registration_RESPONSE.json)

### Request expiry of one explicit legacy member session

`Route4MeManager.ExpireMemberSession` implements the variant published in the [Linux](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Members/member_session_expire.sh) and [Windows](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Members/member_session_expire.bat) examples and [Go SDK](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/users/session_expiration.go): bodyless `GET https://api.route4me.com/datafeed/session/expire_session.php` with the configured API key, explicit `session_guid`, positive `user_id` and `format=json` in the query. Despite the GET verb, this requests a session-ending action. Invoke it only for the intended session in a test account:

```csharp
var responseBytes = route4Me.ExpireMemberSession(testSessionGuid, testUserId, out var error);
if (!string.IsNullOrEmpty(error))
    Console.WriteLine("Session expiry request failed.");
else if (responseBytes != null)
    Console.WriteLine("An HTTP 200 response was received.");
```

The nonblank session text is sent unchanged, encoded as one query value, and `user_id` accepts a positive `long`. Only HTTP 200 returns bytes; an empty body produces an empty array. Bytes are not decoded or treated as confirmation that the session expired. Other statuses and transport failures return null with fixed errors. The request uses normal TLS, the existing 30-minute client timeout, and no cookies, redirects, retries or preliminary validation calls. Treat the session input and response bytes as confidential and do not log them or the request URL. The existing `ValidateSession` method continues to use its distinct `member_id` query and typed response.

### Bulk-create team users with a historical query option

`Route4MeManagerV5.BulkCreateTeamMembersLegacy` follows the [published historical bulk contract](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/team-management.json) and [Node implementation](https://github.com/route4me/route4me-nodejs-sdk/blob/c36b7e77a67168ad5d75a146567631833bcef875/src/resources/team-management.js): `POST https://wh.route4me.com/modules/api/v5.0/team/bulk-insert`, a JSON body containing only `users`, and `api_key` plus optional `conflicts` in the query. Invoke this explicitly in a test account, with `testUsers` holding the caller's intended `JArray` of user objects:

```csharp
var receipt = route4MeV5.BulkCreateTeamMembersLegacy(testUsers, out var error, conflicts: "fail");
if (error != null)
    Console.WriteLine("Team bulk creation request failed.");
else if (receipt != null)
    Console.WriteLine($"Response rows received: {receipt.Count}");
```

The conflict rule accepts `fail`, `overwrite` or `skip`; null omits it and leaves the published server default of `fail`. The users array is required, may be empty for server validation, and is serialized without changing its values or parent. Supplied false, zero, null and nested fields remain unchanged. The complete HTTP 200 array is returned; empty or JSON-null bodies return null without an error. Other statuses and invalid responses return null with fixed errors. Requests use normal TLS, a five-minute deadline including response buffering, and no cookies, redirects, retries or endpoint fallback. Treat payloads and receipts as confidential.

The original typed `BulkCreateTeamMembers` remains unchanged. `BulkCreateTeamMembersRaw` separately uses `/team/users/bulk-insert` with `conflicts` in its JSON body; the SDK does not treat these paths or option locations as aliases.

### Read a complete legacy session-validation receipt

`Route4MeManager.ValidateMemberSession` sends the [published bodyless GET](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Members/validate_member_session.sh) to `https://api.route4me.com/datafeed/session/validate_session.php`. Supply the intended session and positive `long` member ID explicitly; the configured API key, `session_guid`, `member_id` and `format=json` are encoded query values. For a test account:

```csharp
var receipt = route4Me.ValidateMemberSession(testSessionGuid, testMemberId, out var error);
if (!string.IsNullOrEmpty(error))
    Console.WriteLine("Session validation request failed.");
else if (receipt != null)
    Console.WriteLine("A session validation receipt was received.");
```

The complete `JObject` retains the [published](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/Member_validation_session_response.json) `authenticated` Boolean, textual `session_id` and additional fields. Inspect `authenticated` in the application: receiving HTTP 200 does not establish authentication, and false remains false. Empty or JSON-null HTTP 200 bodies return null without an error. Other statuses, invalid object responses and transport failures return null with fixed errors. Requests use normal TLS, the existing 30-minute timeout, and no cookies, redirects or retries. Inputs, request URLs and receipts can contain confidential information; do not log or print them. The existing typed `ValidateSession` API remains unchanged.

### Register a legacy member with URL-encoded fields

`Route4MeManager.RegisterLegacyMemberForm` sends `POST https://api.route4me.com/actions/register_action.php` with the supplied plan in both the query and the URL-encoded form. A configured API key is included in the query. Supply the form fields you intend to send, including your own terms decision and password confirmation. Pass `format=json` to request a JSON response. [Published Java request](https://github.com/route4me/route4me-java-sdk/blob/40e714958b7eddff351ec92de58939f24fb47974/src/main/java/com/route4me/sdk/services/users/UsersManager.java#L53) and [form fields](https://github.com/route4me/route4me-java-sdk/blob/40e714958b7eddff351ec92de58939f24fb47974/src/main/java/com/route4me/sdk/services/users/UserRegistration.java)

```csharp
var fields = new System.Collections.Generic.Dictionary<string, string>
{
    ["format"] = "json",
    ["strEmail"] = email,
    ["strFirstName"] = firstName,
    ["strLastName"] = lastName,
    ["industry"] = industry,
    ["strPhone"] = phone,
    ["strPassword_1"] = password,
    ["strPassword_2"] = passwordConfirmation,
    ["chkTerms"] = termsDecision
};
var registration = route4Me.RegisterLegacyMemberForm(plan, fields, out var error);
```

Null form values are omitted and empty strings are sent as supplied. Check the returned `status` to determine whether signup succeeded. Keep the input and response out of logs.

### Read V5 API configuration

`Route4MeManagerV5.GetAuthHistoryApiConfiguration` follows the [official configuration request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/MemberAuthentications/member_get_capabilities.bat): bodyless `GET https://wh.route4me.com/modules/api/v5.0/auth-history/apiconf`, authenticated with the manager's API key in the query.

```csharp
var configuration = route4MeV5.GetAuthHistoryApiConfiguration(out var error);
if (error == null && configuration != null)
    Console.WriteLine("API configuration received.");
```

The complete `JObject` retains the [documented](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/member-authentications.json) `api_capabilities` and `api_preferences` objects, additional fields, explicit false and null values, and date-like strings. The example prints no configuration values. Empty or JSON-null responses return null without an error; request and parsing failures return null and set `error`. The existing legacy `GetMemberCapabilities` and V5 member-settings lookup remain separate operations.

### Read V5 member configuration settings

`Route4MeManagerV5.GetMemberConfigurationSettings` uses the client's API key for the [published GET operation](https://integrate.route4me.com/reference/list-member-configuration-settings), matching the [API-key-only cURL example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/MemberConfigurationSettings/get_config_settings.bat).

```csharp
var settings = route4MeV5.GetMemberConfigurationSettings(
    new Route4MeSDK.QueryTypes.V5.MemberConfigurationSettingsOptions
    {
        ConfigKey = "EXAMPLE_SETTING"
    }, out var error);
if (error == null && settings != null)
    Console.WriteLine("Configuration settings received.");
```

`Mcs` and `ConfigKey` are optional strings; `ConfigKey` accepts up to 64 characters according to the API contract. Null filters are omitted and explicit empty strings are sent for API validation. Passing null options omits both filters. Organization-wide retrieval with `organization_api_key` is not exposed by this method.

The full response is returned as a `JObject`. Current documentation uses `status` while the published cURL response uses `result`; both remain separate wire fields, with the `data` rows and additional values preserved. Request and parsing failures return `null` and set `error`; JSON `null` or an empty response returns `null` without an error. The example deliberately avoids logging returned settings or values.

### List or update V4 member configuration settings

`Route4MeManager.GetConfigurationData(null, out var error)` lists all settings using `GET /api.v4/configuration-settings.php`. Pass `MemberConfigurationParameters` with a `ConfigKey` to read one setting. Check the response's `Result` and read its `Data` for the returned entries.

`Route4MeManager.UpdateConfigurationKey` sends `ConfigKey` and `ConfigValue` as JSON using `PUT /api.v4/configuration-settings.php`. The response contains the result and the number of affected entries. [Published Go SDK operations](https://github.com/route4me/route4me-go-sdk/blob/725323655d28f11dfdd58fa0ae76a93db9989994/users/users.go#L172-L180).

```csharp
var update = new Route4MeSDK.QueryTypes.MemberConfigurationParameters
{
    ConfigKey = "EXAMPLE_SETTING", // Replace with an existing setting in a test account.
    ConfigValue = "example"
};
var result = route4Me.UpdateConfigurationKey(update, out var error);
if (string.IsNullOrEmpty(error) && result?.Result == "OK")
    Console.WriteLine($"Updated settings: {result.Affected}");
```

### HTTP client compatibility

The package includes `netstandard2.0` and `netcoreapp3.1` assemblies with the same public API. NuGet selects the latter for .NET Core 3.1 and .NET 5 or later; .NET Framework and earlier compatible runtimes continue to use the .NET Standard assembly.

On Windows, Linux and macOS with .NET Core 3.1 or modern .NET, the shared client uses a one-minute pooled connection lifetime so later requests can resolve DNS again. Active requests finish before their connection is retired. The HTTP client's request timeout remains 30 minutes. The .NET Standard assembly retains the existing `ServicePoint` lease setting; earlier .NET Core runtimes using that fallback do not gain pooled connection renewal.

The .NET Core 3.1 native-handler opt-out is respected. Mobile, browser, unrecognized platforms and platforms that report no `SocketsHttpHandler` support keep their default HTTP handler. Building the library from source continues to work with the .NET Core 3.1 SDK.


### Search optimization profiles

`Route4MeManagerV5.SearchOptimizationProfiles` sends the [documented GET request](https://integrate.route4me.com/reference/list-optimization-profiles) to `/modules/api/v5.0/optimization-profiles` with an `application/json` body containing `query_search`. The manager's API key remains a query parameter:

```csharp
var profiles = route4MeV5.SearchOptimizationProfiles("Test profile", out var error);
if (error == null && profiles?["items"] is Newtonsoft.Json.Linq.JArray items)
    Console.WriteLine($"Matching profiles returned: {items.Count}");
```

Pass null to send an empty object with `query_search` omitted; an empty string is sent explicitly. The response retains the complete JSON object, including profile rows, additional fields, nulls and date-like strings. Empty or JSON-null responses return null without an error. HTTP, transport and parsing failures return null and set `error`. This method makes one request, uses the existing GET client timeout, and disposes its request and response. It adds no paging controls or alternate endpoint. The existing `GetOptimizationProfiles` method continues to send its bodyless request.

This operation requires an HTTP handler that supports GET request bodies. The [.NET Framework HTTP handler](https://github.com/microsoft/referencesource/blob/main/System/net/System/Net/Http/HttpClientHandler.cs) uses `HttpWebRequest`, which rejects GET bodies; this method returns an error on that runtime. The bodyless list remains available there.

### List optimization profiles

`Route4MeManagerV5.GetOptimizationProfiles` sends the default, bodyless `GET /modules/api/v5.0/optimization-profiles` request from the [current list contract](https://integrate.route4me.com/reference/list-optimization-profiles). It uses the manager's API key and leaves filtering and defaults to the service.

```csharp
var profiles = route4MeV5.GetOptimizationProfiles(out var error);
if (error == null && profiles?.Items != null)
    foreach (var profile in profiles.Items)
        if (profile != null)
            Console.WriteLine($"{profile["optimization_profile_id"]}: {profile["profile_name"]}");
```

`Items` retains complete profile JSON rows, including nested settings, additional fields and date-like strings. Empty arrays, missing or null `items`, and null rows retain their meanings. Request or parsing failures return `null` and set `error`; JSON `null` or an empty response returns `null` without an error.

### List V5 avoidance zones

`Route4MeManagerV5.GetAvoidanceZones` retrieves the `results` envelope from the [published V5 avoidance endpoint](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/avoidance-zones.json). Pass `null` for all zones, or provide the optional area filters:

```csharp
var manager = new Route4MeSDK.Route4MeManagerV5(apiKey);
var response = manager.GetAvoidanceZones(
    new Route4MeSDK.QueryTypes.V5.AvoidanceZoneListOptions
    {
        PositionLatitude = 38.204727m,
        PositionLongitude = -85.202452m,
        Distance = 1000m
    }, out var error);
if (error == null && response?.Results != null)
    foreach (var zone in response.Results)
        if (zone != null)
            Console.WriteLine($"{zone.TerritoryId}: {zone.TerritoryName} ({zone.Territory?.Type})");
```

Unset filters are omitted so the service controls its defaults. Shape data retains the API's coordinate and radius strings; member IDs use nullable 64-bit integers. Request or parsing failures return `null` and set `error`. The existing `Route4MeManager.GetAvoidanceZones` continues to use the legacy endpoint and response type.

### Search address book contacts with pagination

`Route4MeManagerV5.GetAddressBookContactsPaginatedByBody` sends search, field selection, filters, sorting and pagination as JSON to the [published POST pagination endpoint](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/AddressBook/search_addresses_paginated.bat). The [current request documentation](https://integrate.route4me.com/reference/search-addresses-paginated) also supports a top-level `query`, independently of `filter.query`.

```csharp
var manager = new Route4MeSDK.Route4MeManagerV5(apiKey);
var page = manager.GetAddressBookContactsPaginatedByBody(
    new Route4MeSDK.QueryTypes.V5.AddressBookPaginationRequest
    {
        Query = "Main Street",
        Fields = new[] { "address_id", "address_1" },
        Filter = new Newtonsoft.Json.Linq.JObject
        {
            ["display"] = "all",
            ["is_assigned"] = false
        },
        OrderBy = new[] { new[] { "address_1", "asc" } },
        Page = 1,
        PerPage = 10
    }, out var error);
if (page?.Results != null)
{
    Console.WriteLine($"Page {page.CurrentPage} of {page.LastPage}; total {page.Total}");
    foreach (var contact in page.Results)
        Console.WriteLine(contact["address_1"]);
}
```

Unset properties are omitted; a null request sends `{}`. Empty arrays, explicit false/zero filter values and nested geographic filters retain their JSON shapes. The request object is not changed. The result uses the same `AddressBookContactsPage` as GET pagination, retaining contact JSON rows and page metadata. Request or parsing failures return `null` and set `error`.

### Search selected legacy address-book fields by routing status

`Route4MeManager.SearchAddressBookLocationsByDisplay` sends the [published GET request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Addressbook/Addressbook_search_with_display.sh) to `/api.v4/address_book.php` with selected fields and an explicit `all`, `routed` or `unrouted` display filter.

```csharp
var search = new Route4MeSDK.QueryTypes.AddressBookParameters
{
    Query = "Example",
    Fields = "first_name,address_email",
    Display = "routed",
    Offset = 0,
    Limit = 10
};
var result = route4Me.SearchAddressBookLocationsByDisplay(search, out var error);
if (string.IsNullOrEmpty(error) && result?["results"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Search returned {rows.Count} rows.");
```

Supply a comma-separated list of fields. Null search text, offset and limit leave those options unset. The complete JSON object retains the selected-field rows, field names, total and additional values. An empty or JSON-null response returns null. If you want full contact records, use `GetAddressBookContacts` with the `Display` parameter.

### Search legacy address-book groups by filter

`Route4MeManager.SearchAddressBookGroups` sends the [published JSON POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Addressbook/AddressBookGroup/search_addressbook_group.sh) to `/api.v4/address_book.php`. The example uses search criteria from a test account.

```csharp
var options = new Newtonsoft.Json.Linq.JObject
{
    ["fields"] = new Newtonsoft.Json.Linq.JArray("address_id", "address_group"),
    ["offset"] = 0,
    ["limit"] = 10,
    ["filter"] = new Newtonsoft.Json.Linq.JObject { ["query"] = "Example", ["display"] = "all" }
};
var page = route4Me.SearchAddressBookGroups(options, out var error);
if (string.IsNullOrEmpty(error) && page?["results"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Search returned {rows.Count} rows.");
```

The optional `appVersion` argument sends the `app_version` query parameter used by the cURL example. Leave it null to omit the query value, as in the [PHP search method](https://github.com/route4me/route4me-php-sdk/blob/cae844c1b64852447acc6c50fe08b0c09ab909b6/src/Route4Me/AddressBookGroup.php#L73). The SDK sends the supplied fields, pagination and filter as written. The [complete response](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Addressbook/AddressBookGroup/search_addressbook_group_RESPONSE.json) retains result rows, total, field names and any extra values.

### Update one V5 address book contact

`Route4MeManagerV5.UpdateAddressBookContactById` sends the [documented contact write payload](https://integrate.route4me.com/reference/update-address) to the contact's ID path. Include the required address and coordinates, even when changing another field.

```csharp
var contact = new Newtonsoft.Json.Linq.JObject
{
    ["address_1"] = "717 5th Ave, New York, NY",
    ["cached_lat"] = 40.7669692m,
    ["cached_lng"] = -73.9693864m,
    ["eligible_pickup"] = false,
    ["service_time"] = 0,
    ["customer_id"] = Newtonsoft.Json.Linq.JValue.CreateNull()
};
var updated = route4MeV5.UpdateAddressBookContactById(87640564, contact, out var error);
if (updated != null)
    Console.WriteLine(updated["address_id"]);
```

Replace the ID, address and coordinates with the intended contact's values. Missing `address_1`, `cached_lat` or `cached_lng` properties are rejected locally; the API validates their values. Caller JSON is unchanged, including explicit false, zero, null and nested fields. The result is the complete contact JSON object, including facilities and additional fields. Failures return `null` and set `error`.

### Queue an address-book export by selected areas

`Route4MeManagerV5.ExportAddressBookContactsByAreas` sends the selected areas and any additional filter fields to the [published V5 export endpoint](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/AddressBook/export_addresses_by_areas.sh). Use a test-account area while trying the example.

```csharp
var queued = route4MeV5.ExportAddressBookContactsByAreas(selectedAreasFilter, out var error);
if (error == null && queued != null)
    Console.WriteLine($"Export request status: {(int)queued.StatusCode}");
```

Pass a `JObject` named `selectedAreasFilter` with a nonempty `selected_areas` array, following the [published filter example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/AddressBook/export_addresses_by_areas_data.json). HTTP 202 acknowledges queuing. The original status-checker header is available in `Location`.

### Check an asynchronous address-book job

`Route4MeManagerV5.GetAddressBookJobStatus` requests the published status endpoint once using the job ID. A pending HTTP 200 response can include the running time in seconds. A completed HTTP 303 response exposes its original result location without following it. The complete response body is available in `RawBody`.

```csharp
var status = route4MeV5.GetAddressBookJobStatus(jobId, out var error);
if (error == null && status != null)
    Console.WriteLine($"Address-book job status: {(int)status.StatusCode}");
```

[Job status request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/AddressBook/get_address_job_status.sh) and [response schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/address-book.json).

### Read an asynchronous address-book job result

`Route4MeManagerV5.GetAddressBookJobResult` sends the [official result request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/AddressBook/get_address_job_result.sh): bodyless `GET /modules/api/v5.0/address-book/addresses/job-tracker/result/{job_id}` with the manager's API key. Supply the unescaped job ID from the operation that created the job:

```csharp
var result = route4MeV5.GetAddressBookJobResult(jobId, out var error);
if (error == null && result != null)
    Console.WriteLine("Address-book job result received.");
```

The full `JObject` preserves the published `status` value and any additional result fields. False remains false; empty or JSON-null responses return null without an inferred status. Blank or dot-segment IDs, request failures and parsing failures set `error`. The method makes one result request and does not poll job status or follow a job-status workflow.

### Run the V5 address book examples

The examples in `Route4MeSDKTest/Examples/API5/AddressBookContact` use the existing V5 methods. Set `actualApiKey` in that project's local `appsettings.json`, then select one method in `Route4MeSDKTest/Program.cs`:

```csharp
string executeOption = nameof(Route4MeExamples.BatchCreateAdressBookContacts);
object[] executeParams = null;
```

Edit the two contacts in `BatchCreateAdressBookContacts.cs` before running. This sends `data` to the [batch-create endpoint](https://integrate.route4me.com/reference/create-addresses) and saves both contacts in your account; rerunning creates another batch. The response confirms success through `status` and does not return created contact IDs.

```csharp
string executeOption = nameof(Route4MeExamples.GetAddressBookContactsByIds);
object[] executeParams = { new[] { 123, 456 } };
```

Replace the IDs with existing contacts from your account. The lookup sends `address_ids` to the [current POST `/addresses/show` endpoint](https://integrate.route4me.com/reference/get-addresses) and prints the typed response. Use contacts with empty or date-only schedule blacklists: the API also permits nested date-range arrays, but this SDK's `string[] ScheduleBlacklist` cannot represent those entries and the lookup reports a parsing error. This example preserves that existing limitation.

Run `dotnet run --project Route4MeSDKTest.csproj` from `route4me-csharp-sdk/Route4MeSDKTest`, where the runner reads `appsettings.json`. The lookup does not modify contacts. These examples do not use the legacy temporary-upload or save-geocoded workflow.

### Read complete address book contacts by ID

`Route4MeManagerV5.GetAddressBookContactsByIdsRaw` uses the same [POST `/modules/api/v5.0/address-book/addresses/show` operation](https://integrate.route4me.com/reference/get-addresses) and returns its complete JSON object. Use this variant when contacts can contain mixed blacklist dates and date ranges, or when you need additional response fields:

```csharp
var contacts = route4MeV5.GetAddressBookContactsByIdsRaw(new long[] { 123, 456 }, out var error);
if (error == null && contacts?["results"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Received {rows.Count} contact rows.");
```

Replace the IDs with contacts from your account. The method sends `address_ids` as JSON numbers, retaining 64-bit values, ordering and duplicates. A null array omits the optional field, while an empty array sends `[]`; the API validates the supplied values. Neither form is interpreted as a request for all contacts.

The result retains `results`, `total`, facilities, custom fields and additional JSON values. Mixed `schedule_blacklist` date strings and nested ranges remain intact, and date-like strings stay strings. JSON null or an empty response returns null without an error; request or parsing failures return null and set `error`. The existing typed `GetAddressBookContactsByIds(int[], out ResultResponse)` and its public models remain unchanged.

### Upload file bytes through the legacy API

`Route4MeManager.UploadFile` sends the [published multipart POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/File%20uploading/upload_file.sh) to `https://api.route4me.com/actions/upload/upload.php`. The query contains only `api_key` and `format=json`; the body contains one file part named `strFilename`.

Use a test account and test file bytes for this upload operation:

```csharp
var upload = route4Me.UploadFile(testFileBytes, "test-addresses.csv", out var error);
if (string.IsNullOrEmpty(error) && upload?["status"]?.Type == Newtonsoft.Json.Linq.JTokenType.Boolean)
    Console.WriteLine($"Upload status: {(bool)upload["status"]}");
```

Supply a nonempty byte array and a file basename without directory separators, quotes or line breaks; blank and dot-segment names are rejected. The SDK does not read a local file, copy the byte array or modify its contents. Keep the array unchanged until the call returns. The upload uses the established five-minute POST deadline and disposes its request content and response.

The complete `JObject` preserves the [published upload response](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/File%20uploading/upload_file_response_sample.txt): `status`, `upload_id`, `type`, `uploaded_url`, `encodings`, `default_map` and any additional fields. Date-like strings remain strings. A returned `status: false` remains a response value. Empty or JSON-null responses return null with an empty error string; input, request and parsing failures return null with a fixed error description. File preview, file geocoding and V5 team-file upload are separate operations.

### Preview a legacy uploaded file

`Route4MeManager.GetFilePreview` reads an existing legacy upload using the [published GET request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/File%20uploading/preview_file.sh) to `/actions/upload/csv-xls-preview.php`. It sends the manager's API key, the case-sensitive `strUploadID` query field, and `format=json`. Supply the ID returned by the legacy file upload endpoint:

```csharp
var preview = route4Me.GetFilePreview(uploadId, out var error);
if (string.IsNullOrEmpty(error) && preview?["sample_csv_data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Preview rows returned: {rows.Count}");
```

The complete `JObject` preserves the [published preview response](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/File%20uploading/preview_file_response_sample.json): `csv_header`, `sample_csv_data`, `sample_parsed_data`, `address_count` and any additional fields. Date-like strings remain strings. JSON null or an empty body returns null with an empty error string; failures return null with a fixed error description. This method does not read a local file or submit an upload or geocoding request.

### Geocode one address with detailed results

`Route4MeManager.GeocodeAddressDetailed` follows the [published single-address lookup](https://github.com/route4me/route4me-java-sdk/blob/40e714958b7eddff351ec92de58939f24fb47974/src/main/java/com/route4me/sdk/services/geocoding/GeocodingManager.java#L105): `GET https://api.route4me.com/api/address.php`, with encoded `api_key` and singular `address`, plus `format=json` and `detailed=true`. Use a test account and an address you intend to geocode:

```csharp
var matches = route4Me.GeocodeAddressDetailed(testAddress, out var error);
if (string.IsNullOrEmpty(error) && matches != null)
    Console.WriteLine($"Geocoding matches returned: {matches.Count}");
```

The returned `JArray` preserves every result and additional fields, including the [published row fields](https://github.com/route4me/route4me-java-sdk/blob/40e714958b7eddff351ec92de58939f24fb47974/src/main/java/com/route4me/sdk/services/routing/Geocodings.java): `key`, `name`, `bbox`, `lat`, `lng`, `confidence`, `type`, `postalCode`, `countryRegion`, `coordinates`, `curbside_coordinates` and `rooftop_coordinates`. Date-like strings, nulls and zero values retain their meanings. Empty arrays stay empty; JSON null or an empty body returns null with an empty error string. Missing address text, request failures and malformed JSON return null with a fixed error description. Avoid printing addresses, coordinates, credentials or raw responses. Existing `Geocoding`, `BatchGeocoding` and file-geocoding methods keep their own endpoints and behavior.

### Geocode a legacy uploaded file

`Route4MeManager.GeocodeUploadedFile` sends the [published bodyless POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/File%20uploading/upload_file_geocoding.sh) to `/actions/upload/csv-xls-geocode.php`, with only the manager's `api_key` and the case-sensitive `strUploadID` query field. Supply an existing upload from a test account that you intend to geocode:

```csharp
var result = route4Me.GeocodeUploadedFile(testUploadId, out var error);
if (string.IsNullOrEmpty(error) && result != null)
    Console.WriteLine("The geocoding response was returned.");
```

The full `JObject` preserves the [published response](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/UseCase/PlanningRoute50000Vehicles/upload_file_geocoding_RESPONSE.json), including `optimization_problem_id`, `address_count`, `status` and additional fields. Date-like strings, false values and nulls retain their meanings. The method uses the established five-minute POST timeout, adds no `format` parameter and reads no local file. It does not send multipart data, supply column mappings, poll or save the returned addresses. Empty or JSON-null responses return null with an empty error string; request or parsing failures return null with a fixed error description.

### Look up a Rapid Street record by ID

`GetRapidStreetAddress` retrieves a single record from `GET https://rapid.route4me.com/street_data/{id}/`. Supply a positive 64-bit record ID. The SDK sends the manager's API key in the query and returns the full JSON object. [Published Rapid Street request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Geocoding/get_street_address_single.sh)

```csharp
var street = route4Me.GetRapidStreetAddress(streetId, out var streetError);
if (string.IsNullOrEmpty(streetError) && street?["street_name"] is Newtonsoft.Json.Linq.JValue streetName)
    Console.WriteLine(streetName);
```

JSON null and empty responses return null. Invalid IDs, request failures and invalid JSON set `streetError`.

### List Rapid Street records

`GetRapidStreets(out error)` returns the complete JSON array from the general Rapid Street listing. To limit the response to one page, pass a positive offset and limit. The page starts at the supplied offset and the SDK sends those values in that order. [Published general request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Geocoding/get_street_addresses_all.sh) and [published page request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Geocoding/get_street_addresses_limit.sh)

```csharp
var page = route4Me.GetRapidStreets(offset: 5, limit: 10, errorString: out var streetError);
if (string.IsNullOrEmpty(streetError) && page != null)
    Console.WriteLine($"Street records returned: {page.Count}");
```

An empty array stays empty. JSON null and an empty response body return null. Input, request and parsing failures set `streetError`.

### List Rapid Street records by ZIP code

`GetRapidStreetsByZipcode` retrieves the complete JSON array from `GET https://rapid.route4me.com/street_data/zipcode/{zipCode}/`. Pass the ZIP code as text to preserve leading zeros. The SDK encodes it as one path segment and sends the manager's API key in the query. [Published Rapid Street ZIP request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Geocoding/get_street_addresses_zip_all.sh)

```csharp
var streets = route4Me.GetRapidStreetsByZipcode("00601", out var zipError);
if (string.IsNullOrEmpty(zipError) && streets != null)
    Console.WriteLine($"Street records returned: {streets.Count}");
```

An empty array stays empty. JSON null and an empty response body return null. Input, request and parsing failures set `zipError`.

### Look up Rapid Street records by ZIP code and house number

`GetRapidStreetsByZipcodeAndHouseNumber` returns the complete JSON array from `GET https://rapid.route4me.com/street_data/service/{zipCode}/{houseNumber}/`. Pass both values as text to preserve leading zeros. The SDK encodes them as separate path segments and sends the manager's API key in the query. [Published Rapid Street house lookup](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Geocoding/get_street_addresses_zip_house_all.sh)

```csharp
var matches = route4Me.GetRapidStreetsByZipcodeAndHouseNumber("00601", "17", out var houseError);
if (string.IsNullOrEmpty(houseError) && matches != null)
    Console.WriteLine($"Matching street records: {matches.Count}");
```

An empty array stays empty. JSON null and an empty response body return null. Input, request and parsing failures set `houseError`.

### Run the legacy save-geocoded address example

`Route4MeExamples.SaveGeocodedAddressesToDatabase` calls the existing legacy SDK method with an already available temporary optimization ID containing geocoded addresses. The [official cURL request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Addressbook/save_geocoded_addresses.sh) sends `POST /api/address_book/save_geocoded.php` with the API key in the query and a JSON string `optimization_problem_id` in the body, matching this SDK method.

Use a test account and a temporary set of addresses you intend to save. Set `actualApiKey` in the example project's local `appsettings.json`, then select the method in `Route4MeSDKTest/Program.cs` and replace the empty string with that temporary ID:

```csharp
string executeOption = nameof(Route4MeExamples.SaveGeocodedAddressesToDatabase);
object[] executeParams = { "" };
```

Run `dotnet run --project Route4MeSDKTest.csproj` from `route4me-csharp-sdk/Route4MeSDKTest`. Missing IDs and the all-zero placeholder from the cURL fixture cause the example to return without a request. It does not upload or geocode addresses, discover a temporary ID, or retry a save. Its output reports the existing method's true/false result or request failure without printing the ID, addresses, credentials or raw error text. A false result, including an absent response, does not confirm a save. The SDK request, API behavior and runner's default selection are unchanged.

### Send file bytes with a legacy geocoding request

`Route4MeManager.UploadFileForGeocoding` follows the [published multipart request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/File%20uploading/upload_file_for_geocoding.sh): POST to `https://api.route4me.com/actions/upload/csv-xls-geocode.php`, with encoded `api_key` and `strUploadID` query values and one file part named `strFilename`. It adds no `format` parameter. Use an existing upload ID, file bytes and account reserved for testing:

```csharp
var body = route4Me.UploadFileForGeocoding(testUploadId, testFileBytes, "test-addresses.csv",
    out var statusCode, out var error);
if (body != null && statusCode.HasValue)
    Console.WriteLine($"HTTP {(int)statusCode.Value}; response bytes: {body.Length}");
else
    Console.WriteLine("A complete geocoding response was not returned.");
```

The [official Python operation](https://github.com/route4me/route4me-python-sdk/blob/200aa4a649907a4799d42239f7c25a1d2e0c784a/route4me/file_uploading.py) returns raw response bytes. This method likewise returns the complete body without JSON parsing, text decoding or an assumed response shape. Empty bodies remain empty arrays. Non-success HTTP responses retain their body and status and set a fixed `error`; 2xx responses have an empty error string, without interpreting any application-level status in the body. Treat response contents as potentially sensitive and do not print them.

`statusCode` is nullable: invalid input or a request that fails before returning a response leaves it null. The existing client's redirect behavior applies, so the value describes the response returned by that client. No polling or follow-up API operation is added. The five-minute POST deadline includes sending and response buffering, and the method disposes its request content and response.

Supply a nonblank upload ID, nonempty bytes and a basename without directory separators, quotes or line breaks. The SDK reads no local file and does not copy or modify the supplied byte array; keep it unchanged until the call returns. This multipart operation is separate from ordinary file upload and geocoding by upload ID alone.

### What does the Route4Me SDK permit me to do?
This SDK makes it easier for you use the Route4Me API, which creates optimally sequenced driving routes for many drivers. 

### Who can use the Route4Me SDK (and API)? 
The service is typically used by organizations who must route many drivers to many destinations. In addition to route optimization for new (future) routes, the API can also be used to analyze historical routes, and to distribute routes to field personnel.

### Who is prohibited from using the Route4Me SDK (and API)?
The Route4Me SDK and API cannot be resold or used in a product or system that competes directly with Route4Me. This means that developers cannot resell route optimization services to other businesses or developers. However, developers can integrate our route optimization SDK/API into their software applications. Developers and startups are also permitted to use our software for internal purposes (i.e. a same day delivery startup).


### How does the API/SDK Integration Work?
A Route4Me customer, integrator, or partner incorporates the Route4Me SDK or API into their code base.
Route4Me permits any paying subscriber to interact with every part of its system using it’s API.
The API is RESTful, which means that it’s web based and can be accessed by other programs and machines
The API/SDK should be used to automate the route planning process, or to generate many routes with minimal manual intervention


### Detect stops from a trace

`Route4MeManager.DetectStops` sends the [published JSON POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Stops/Stops_detect_stops.sh) to the Route4Me OA stop-detection endpoint. Use a synthetic trace in a test account following the [public request example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Stops/Stops_detect_stops_data.json).

```csharp
var result = route4Me.DetectStops(testDetectionOptions, out var error);
if (string.IsNullOrEmpty(error) && result?["stops"] is Newtonsoft.Json.Linq.JArray stops)
    Console.WriteLine($"Detected stops returned: {stops.Count}");
```

The SDK sends the trace and any supplied settings, such as `vehicle_median_int` and `max_distance`, as written. The API validates the request. The full result preserves the returned points, timestamps, stop durations, and additional values. Request failures populate `error`. Empty or JSON-null responses return null.

### Do optimized routes automatically appear inside my Route4Me account?
Every Route4Me SDK instance needs a unique API key. The API key can be retrieved inside your Route4Me.com account, inside the Settings tab called API. When a route is planned, it appears inside the corresponding Route4Me account. Because Route4Me web and mobile accounts are synchronized, the routes will appear in both environments at the same time.

### Can I test the SDK with other addresses without a valid API Key?
No. The sample API key only permits you to optimize routes with the sample address coordinates that are part of this SDK.

### Does the SDK have rate limits?
The number of requests you can make per second is limited by your current subscription plan. Typically, there are different rate limits for these core features:
Address Geocoding & Address Reverse Geocoding
Route Optimization & Management
Viewing a Route

### What is the recommended architecture for the Route4Me SDK?
There are two typical integration strategies that we recommend.  Using this SDK, you can make optimization requests and then the SDK polls the Route4Me API to detect state changes as the optimization progresses. Alternatively, you can provide a webhook/callback url, and the API will notify that callback URL every time there is a state change.

### I don't need route management or mobile capabilities. Is there a lower level Route4Me API just for the optimization engine?
Yes. Please contact support@route4me.com to learn about the low-level RESTful API.

### How fast is the route Route4Me Optimization Web Service?
Most routes having less than 200 destinations are optimized in 1 second or less.

### Can I disable optimization when planning routes?
Yes. You can send routes with optimization disabled if you want to conveniently see them on a map, or distribute them to your drivers in the order you prefer.

### Can the API be used for aerial vehicles such as drones or self-driving cars?
Yes. The API can accept lat/lng and an unlimited amount of per-address metadata. The metadata will be preserved as passthrough data by our API, so that the receiving device will have access to critical data when our API invokes a webhook callback to the device.

### Are all my optimized routes stored permanently stored in the Route4Me database?
Yes. All routes are permanently stored in the database and are no longer accessible to you after your subscription is terminated.


### Can I incorporate your API into my mobile application?
Route4Me’s route planning and optimization technology can only be added into applications that do not directly compete with Route4Me. 
This means the application’s primary capabilities must be unrelated to route optimization, route planning, or navigation.

### Can I pay you to develop a custom algorithm?
Yes

### Can I use your API and resell it to my customers?
White-labeling and private-labeling Route4Me is possible but the deal’s licensing terms vary considerably based on customer count, route count, and the level of support that Route4Me should provide to your customers.

### Does the API/SDK have TMS or EDI, or EDI translator capabilities?
Route4Me is currently working on these features but they are not currently available for sale.

### Can the API/SDK send notifications back to our system using callbacks, notifications, pushes, or webhooks?

Because Route4Me processes all routes asynchronously, Route4Me will conveniently notify the endpoint you specify as the route optimization job progresses through each state of the optimization. Every stage of the route optimization process has a unique stage id.

### Does the Route4Me API and SDK work in my country?
Route4Me.com, as well as all of Route4Me’s mobile applications use the Route4Me SDK’s and API.
Since Route4Me works globally, this means that all of Route4Me’s capabilities are available using the SDK’s in every country 


### Will the Route4Me API/SDK work in my program on the Mac, PC, or Linux?
Customers are encouraged to select their preferred operating system environment. The Route4Me API/SDK will function on any operating system that supports the preferred programming language of the customer. At this point in time, almost every supported SDK can run on any operating system.


### Does the Route4Me API/SDK require me to buy my own servers?
Route4Me has its own computing infrastructure that you can access using the API and SDKs. Customers typically have to run the SDK code on their own computers and/or servers to access this infrastructure.

### Does Route4Me have an on-premise solution?
Route4Me does not currently lease or sell servers, and does not have on-premise appliance solution. This would only be possible in exceptionally unique scenarios.


### Does the Route4Me API/SDK require me to have my own programmers?
The time required to integrate the SDK can be as little as 1 hour or may take several weeks, depending on the number of features being incorporated into the customer’s application and how much integration testing will be done by the client. A programmer’s involvement is almost always required to use Route4Me’s technology when accessing it through the API.


### Installation and Usage

1. Add reference to Route4MeSDKLibrary.dll
2. Use the class Route4MeSDK.Route4MeManager for accessing the Route4ME API
3. Use methods Route4MeManager.GetRoute(), Route4MeManager.UpdateOptimization() etc. to access the main functionality of Route4Me API.
4. Use generic methods Route4MeManager.GetStringResponseFromAPI() and Route4MeManager.GetJsonObjectFromAPI<T>() for accessing any Route4Me API functionally via custom defined classes (see example in Route4MeSDKTest.SingleDriverRoundTripGeneric.cs)

### Look up a destination by label code

`Route4MeManagerV5.GetDestinationByLabelCode` uses the [published label-code lookup](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/RouteDestinations/get_destination_by_label_code.bat): `GET /modules/api/v5.0/route-destinations/sorting?label_code=...`.

```csharp
var destination = route4MeV5.GetDestinationByLabelCode("label_5", out var error);
if (destination != null)
    Console.WriteLine($"Route: {destination["route_name"]}, stop: {destination["sequence_no"]}");
```

Pass the unescaped label code. The result is a single `Newtonsoft.Json.Linq.JObject` retaining the [destination, route, driver, vehicle, and tracking fields](https://github.com/route4me/route4me-net-core/blob/8e08f8eb8253a8473cc7f340e1ea148041ed237a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/RouteDestinations/SortingFilteringResource.cs), nullable values, and additional server fields. Date-like strings remain strings. Missing label codes and request or parsing failures return `null` and set `error`.

### Read the current route status

`Route4MeManagerV5.GetRouteStatus` retrieves `GET /modules/api/v5.0/route-status/{routeId}` using the [official route-status operation](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/Managers/RouteStatusManagerV5.cs#L30).

```csharp
var status = route4MeV5.GetRouteStatus(routeId, out var error);
if (status != null)
    Console.WriteLine($"{status.RouteId}: {status.Status}, started at {status.StartedAt}");
```

The [response](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/RouteStatus.json) includes the optimization ID, nullable coordinates, and nullable 64-bit Unix epoch times. `Status` remains a string so additional server statuses can be read. Supply the unescaped route ID; the method encodes it as one path segment. Request failures return `null` and set `error`.

### Set the status of route stops

`Route4MeManagerV5.SetRouteStopStatus` sends the [published JSON POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Routes/update_route_stop_status.sh) to `/modules/api/v5.0/route-stop-status`. Select destination IDs from a test account whose stop statuses you intend to change:

```csharp
long[] destinationIds = testDestinationIds;
var response = route4MeV5.SetRouteStopStatus(destinationIds, "Completed", out var error);
if (error == null && response?["status"]?.Type == Newtonsoft.Json.Linq.JTokenType.Boolean)
    Console.WriteLine($"API reported success: {(bool)response["status"]}");
```

The [published status values](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/RouteAddressStatus.json) are exactly `Skipped`, `Completed`, `Failed` and `Empty`. The request contains only the supplied `destination_ids` array and `status`. IDs remain 64-bit JSON integers in their original order, including duplicates; the input array is unchanged. A null array or an unsupported status returns an error before transport. Empty arrays and individual ID values are passed to the API for validation.

The full response object preserves `status` and any additional metadata, including false and null values. Empty or JSON-null responses return null without inventing a success value; request failures and malformed JSON return null and set `error`. This method follows the [published Node operation](https://github.com/route4me/route4me-nodejs-sdk/blob/16eea06670dda25fd48e630a18daf045b59c3d93/src/resources/routes.js#L758). Existing visit flags and route-level status methods keep their own request contracts.

### Set routes to planned status

`Route4MeManagerV5.SetPlannedRouteStatus` sends the [published POST request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RouteStatus/set_planned_route_status.sh) with a JSON `route_ids` array. Call it with routes whose status you intend to change:

```csharp
var result = route4MeV5.SetPlannedRouteStatus(routeIdsToMarkPlanned, out var error);
if (error == null && result?.Data != null)
    foreach (var status in result.Data)
        if (status != null)
            Console.WriteLine($"{status.RouteId}: {status.Status}");
```

The `string[]` input is left unchanged. The returned `PlannedRouteStatusResponse.Data` contains the existing `RouteStatusResponse` model, including nullable coordinates and 64-bit Unix timestamps. A null input array returns an error before sending a request; empty arrays and individual ID values are sent for API validation. HTTP, transport and parsing failures return `null` and set `error`. This example does not change the sample runner's defaults.

### Submit an explicit legacy route geometry document

The [published C SDK contract](https://github.com/route4me/route4me-c-sdk/blob/7a5a775371033ca70697de8db2f928d966cf4dde/include/route4me.h) defines three JSON POST requests to `https://api.route4me.com/api.v4/route.php`. Each sends the configured API key and explicit route ID in the query:

| Method | Additional query fields |
| --- | --- |
| `GetRoutePathPointsViaPost` | `route_path_output=Points` |
| `GetRouteCompressedPathPointsViaPost` | `route_path_output=Points`, `compress_path_points=true` |
| `GetRouteDirectionsViaPost` | `directions=1` |

These POST operations forward a caller-supplied route document and are **not guaranteed to be read-only**. Use an intended test-account route and document. Choose the required operation explicitly; the SDK does not generate route fields or infer a body from the route ID:

```csharp
var routeDocument = Newtonsoft.Json.Linq.JObject.Parse(
    System.IO.File.ReadAllText(testRouteDocumentPath));
var receipt = route4Me.GetRouteDirectionsViaPost(testRouteId, routeDocument, out var error);
if (!string.IsNullOrEmpty(error))
    Console.WriteLine("The route geometry POST request failed.");
else if (receipt != null)
    Console.WriteLine("A route geometry receipt was returned.");
```

The complete response object retains coordinate arrays, opaque encoded paths, directions and additional fields. Encoded paths are not decoded; date-like strings remain strings, and nested nulls, false values and numeric IDs are preserved. The supplied JSON object and its parent remain unchanged. A null document is rejected; an explicit empty object is forwarded for service validation.

The [implementation of the published POST variants](https://github.com/route4me/route4me-c-sdk/blob/7a5a775371033ca70697de8db2f928d966cf4dde/src/route4me.c#L1541) distinguishes recomputation as PUT. Existing `GetRoute`, `GetRouteCompressedPathPoints` and `RecomputeRouteDirections` retain their requests and behavior. Each new POST uses a five-minute deadline covering response buffering, without redirects, cookies or application retries. Empty or JSON-null successful replies return null. Failures return fixed diagnostics; do not print route documents or response payloads.

### Find route insertion positions

`Route4MeManagerV5.FindRouteInsertionPositions` sends the [documented synchronous lookup](https://integrate.route4me.com/reference/lookup-for-new-destination) to `POST /modules/api/v5.0/routes/lookup-for-new-destination`. It returns suggested insertion positions without changing routes. Use an API key and existing route from an account reserved for testing:

```csharp
var request = new Newtonsoft.Json.Linq.JObject
{
    ["lat"] = 0m,
    ["lng"] = 0m, // Replace both coordinates with the test destination.
    ["route_ids"] = new Newtonsoft.Json.Linq.JArray(testRouteId),
    ["insert_mode"] = "optimal_after_last_visited",
    ["recommend_by"] = "distance"
};
var options = route4MeV5.FindRouteInsertionPositions(request, out var error);
if (error == null && options != null)
    Console.WriteLine($"Insertion options returned: {options.Count}");
```

The request requires finite numeric `lat` and `lng`, including zero. Supply `scheduled_for` as `YYYY-MM-DD` when not supplying `route_ids`. Optional controls are `insert_mode` (`optimal_anywhere`, `optimal_after_last_visited`, `end_of_route`, `beginning_of_route`), `recommend_by` (`distance`, `duration`), integer `lookup_results_limit` and numeric `max_increase_percent_allowed`. Unset controls remain omitted so the service can apply its defaults; supplied nulls, zero values and additional fields are preserved, with detailed validation left to the API. The caller's JSON is not changed. This is the operation used by the [published sibling SDK](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/Managers/RouteManagerV5.cs#L553).

The complete `JArray` retains route identifiers, recommended stop numbers, old and new time/distance values, nullable increases and time violations, and additional fields. Date-like strings remain strings. Empty arrays stay empty; empty or JSON-null responses return null without an error. Invalid required coordinates, request failures and malformed JSON return null and set `error`. Avoid printing coordinates, route details or the response payload. The existing methods that add destinations remain separate.

### Read the complete fallback route datatable response

`GetRouteDataTableWithoutElasticSearchRaw` sends the existing `RouteFilterParameters` JSON body to `POST https://wh.route4me.com/modules/api/v5.0/routes/fallback/datatable`. This is the [published fallback operation](https://github.com/route4me/route4me-php-sdk/blob/cae844c1b64852447acc6c50fe08b0c09ab909b6/src/Route4Me/V5/Routes/AddonRoutesApi/Route.php#L221). Use a manager configured for a test account:

```csharp
var filters = new Route4MeSDK.QueryTypes.V5.RouteFilterParameters
{
    Page = 1,
    PerPage = 10,
    Directions = false,
    Notes = false
};
var receipt = route4MeV5.GetRouteDataTableWithoutElasticSearchRaw(filters, out var error);
if (error != null)
    Console.WriteLine("The fallback datatable request failed.");
else if (receipt is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Routes returned: {rows.Count}");
else if (receipt is Newtonsoft.Json.Linq.JObject envelope && envelope["data"] is Newtonsoft.Json.Linq.JArray data)
    Console.WriteLine($"Routes returned: {data.Count}");
```

The complete `JToken` preserves both a bare route array and the `data` envelope used by the [published .NET fallback reader](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/Managers/RouteManagerV5.cs#L251). Additional fields, numeric IDs, false values and nested nulls are retained; date-like text remains text. The method does not extract routes or infer a success flag. Empty and JSON-null responses return null; request and JSON parsing failures set `error`.

Filter serialization follows the existing typed method, including its omission and default rules. The caller's filters and additional query collection are unchanged; authentication uses the configured manager key. The request does not follow redirects or use cookies and has a five-minute deadline covering response buffering. Failures return fixed diagnostics; HTTP failures retain the numeric status in `error.Code`, without copying response bodies or exception details. The existing typed fallback, historical naming and ElasticSearch methods retain their behavior. Avoid printing route data.

### Read a page of V5 route directions

`Route4MeManagerV5.GetRouteDirections` uses the [documented V5 directions endpoint](https://integrate.route4me.com/reference/list-route-directions), `GET /modules/api/v5.0/routes/{route_id}/directions`:

```csharp
var page = route4MeV5.GetRouteDirections(routeId,
    new Route4MeSDK.QueryTypes.V5.RouteDirectionsParameters { Cursor = 0, Limit = 100 }, out var error);
if (error == null && page != null)
    Console.WriteLine($"Rows: {page.Data?.Length ?? 0}; cursor: {page.Cursor}");
```

Supply an existing route's 32-character hexadecimal ID. Pass null parameters or leave a property null to use service defaults. An explicit cursor must be at least zero, and the limit must be from 1 through 300. `RouteDirectionsResponse` exposes the nullable 64-bit cursor and complete `JObject` rows, retaining direction text, destination identifiers, coordinates, status strings, depot flags and additional fields. Date-like strings remain strings. This method returns one page without fetching more pages; the example prints only the row count and cursor. The existing V4 `GetRoute` directions flag keeps its current behavior.

### Update or roll back a V5 route status

`UpdateRouteStatus` posts the status, coordinates and event time to `/modules/api/v5.0/route-status/{routeId}`. `RollbackRouteStatus` requests the previous status through `GET /modules/api/v5.0/route-status/{routeId}/rollback`. Both operations return `RouteStatusResponse`. [Published route-status examples](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/RouteStatus.md).

```csharp
var routeId = "0123456789ABCDEF0123456789ABCDEF"; // Replace with a test route ID.
var status = route4MeV5.UpdateRouteStatus(routeId, new Route4MeSDK.QueryTypes.V5.RouteStatusUpdateRequest
{
    Status = "started",
    Latitude = 38.251698,
    Longitude = -85.757308,
    EventTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
}, out var error);
```

For a rollback, call `route4MeV5.RollbackRouteStatus(routeId, out var error)`. The server determines which transitions and rollbacks are allowed.

### Delete a route's schedule assignment

`DeleteRouteSchedule` sends the [official bodyless DELETE request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RouteSchedules/delete_route_schedule.sh) to `/modules/api/v5.0/recurring-routes/route-schedules/{route_id}`, using the manager's API key. Choose a route in your test account whose schedule assignment you intend to remove:

```csharp
var result = route4MeV5.DeleteRouteSchedule(routeId, out var error);
if (error == null && result != null)
    Console.WriteLine("Schedule deletion response received.");
```

The complete `JObject` preserves the returned `status`, optional status metadata and additional fields. The published bare Boolean response is returned as `{"status":true}` or `{"status":false}`. Empty or JSON-null responses return null. Invalid route IDs and request or parsing failures set `error`. [Published recurring routes schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/recurring-routes.json)

### Delete a route's schedule items

`Route4MeManagerV5.DeleteRouteScheduleItems` sends the [published bodyless DELETE](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RouteSchedules/delete_route_schedule_items.sh) to `/modules/api/v5.0/recurring-routes/route-schedules/{routeId}/items`. Select an existing route in a test account whose schedule items you intend to delete:

```csharp
var response = route4MeV5.DeleteRouteScheduleItems(testRouteId, out var error);
if (error == null && response != null)
    Console.WriteLine("The API returned a schedule-items deletion response.");
```

The route ID is encoded as one path segment. The request sends only the manager's API key as a query value and no payload bytes. The full `JObject` preserves either the [published schema's `data` array envelope](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/recurring-routes.json) or the [sibling SDK's status object](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/Managers/SchedulesManagerV5.cs#L469), including additional fields and explicit false or null values. Inspect that response to determine the API's reported outcome; the SDK does not infer success from an empty body. Empty or JSON-null responses return null without an error. Invalid IDs, request failures and malformed JSON return null and set `error`.

`DeleteRouteSchedule` continues to call the separate assignment-deletion path without `/items`.

### Preview a route's recurring schedule

`Route4MeManagerV5.GetRouteSchedulePreview` sends the bodyless `GET /modules/api/v5.0/recurring-routes/route-schedules/{route_id}/preview` request from the [official cURL example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RecurringRoutes/get_route_schedule_preview.sh), with `start` and `end` in the query and the manager's API key:

```csharp
var preview = route4MeV5.GetRouteSchedulePreview(routeId, "2030-01-01", "2030-01-31", out var error);
if (error == null && preview != null)
    Console.WriteLine("Schedule preview received.");
```

Set `routeId` to an existing route ID and supply dates as `YYYY-MM-DD`. Date strings are passed unchanged; null omits that query parameter, and empty strings are sent for server validation. The returned `JObject` preserves the [published preview structure](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Schedules/RouteSchedulePreview.cs): `version` and `dates` entries with `date`, `scheduled`, `created` and `excluded`, together with nulls and additional fields. It reads the preview without assigning a schedule or creating route copies.

Empty or JSON-null responses return null. Invalid route IDs, request failures and malformed JSON set `error`.

### Update an existing recurring schedule

`Route4MeManagerV5.UpdateSchedule` sends the [published schedule update](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RouteSchedules/update_schedule.sh) to `PUT /modules/api/v5.0/recurring-routes/schedules/{scheduleUid}`. Use a schedule from a test account and supply the recurrence changes you intend to make:

```csharp
var changes = new Newtonsoft.Json.Linq.JObject
{
    ["name"] = "Test recurrence",
    ["schedule_blacklist"] = new Newtonsoft.Json.Linq.JArray(),
    ["schedule"] = testScheduleJson,
    ["timezone"] = "America/New_York"
};
var result = route4MeV5.UpdateSchedule(testScheduleUid, changes, out var error);
if (error == null && result?["data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Schedule records returned: {rows.Count}");
```

`testScheduleJson` is a JSON **string**, as in the [current official request body](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RouteSchedules/update_schedule_data.json). The method sends all supplied fields unchanged, preserving omission, explicit nulls, zero values and the caller's schedule representation, including arrays. It does not add defaults, remove fields or modify the input object; the API validates the supplied values. The complete response retains the [published `data` array](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Schedules/ScheduleList.cs), nested schedule values and additional fields. Empty or JSON-null responses return null; invalid input, request failures and malformed JSON set `error`.

`UpdateRouteSchedule` remains the separate operation for changing a route's assignment at `/recurring-routes/route-schedules/{routeId}`.

### Create a recurring master route

`Route4MeManagerV5.CreateRecurringMasterRoute` sends the [published JSON POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RecurringRoutes/create_master_route.sh) to `/modules/api/v5.0/recurring-routes/master-routes`. Use an existing route and associated member and vehicle from a test account, with recurrence settings you intend to create:

```csharp
var request = new Newtonsoft.Json.Linq.JObject
{
    ["route_id"] = testRouteId,
    ["route_name"] = "Test recurring route",
    ["member_id"] = testMemberId,
    ["vehicle_id"] = testVehicleId,
    ["name"] = "Test recurrence",
    ["schedule_blacklist"] = new Newtonsoft.Json.Linq.JArray(),
    ["schedule"] = testScheduleJson,
    ["timezone"] = "America/New_York",
    ["advance_interval"] = testAdvanceInterval,
    ["advance_schedule_interval_days"] = testAdvanceScheduleIntervalDays,
    ["sync"] = false
};
var result = route4MeV5.CreateRecurringMasterRoute(request, out var error);
if (error == null && result != null)
    Console.WriteLine("The API returned a recurring master-route creation response.");
```

`testScheduleJson` is a JSON **string**, as shown in the [published request body](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RecurringRoutes/create_master_route_data.json). The method sends the caller's object unchanged, including explicit false, zero, null, omitted fields and the supplied schedule representation; the API validates individual fields. The full response retains the [published `status` and `data` object](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Schedules/CreateMasterRouteResponse.cs), nested schedule data and additional fields. Empty or JSON-null responses return null, while input, request and JSON errors set `error`. No polling or other API operation follows the POST.

The separate `/modules/api/v5.0/routes/master-route` operation accepts route parameters and addresses; this recurring-route method does not call that endpoint.

### Create a route schedule assignment

`Route4MeManagerV5.CreateRouteSchedule` sends the [published JSON POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RecurringRoutes/create_route_schedule.sh) to `/modules/api/v5.0/recurring-routes/route-schedules`. Select an existing route and schedule in your test account that you intend to associate:

```csharp
var request = new Newtonsoft.Json.Linq.JObject
{
    ["route_id"] = routeIdInTestAccount,
    ["schedule_uid"] = scheduleUidInTestAccount
};
var result = route4MeV5.CreateRouteSchedule(request, out var error);
if (error == null && result?["data"] is Newtonsoft.Json.Linq.JArray assignments)
    Console.WriteLine($"Schedule assignments returned: {assignments.Count}");
```

The two ID fields must be JSON strings; the API validates their values. The [published request type](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Schedules/RouteSchedule.cs) also supports an integer `member_id` and string `vehicle_id`. Only supplied fields are sent, retaining explicit null, zero, false and nested values without modifying the caller's object. The complete `JObject` response preserves its `data` array, additional fields and date-like strings. Empty or JSON-null responses return null without inventing a success value; request failures and invalid JSON return null and set `error`. Avoid printing the request, returned route details or account information.

### List V5 route schedule assignments

`Route4MeManagerV5.GetRouteSchedulesList` sends the bodyless `GET /modules/api/v5.0/recurring-routes/route-schedules` request from the [current official cURL example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RouteSchedules/list_route_schedules.sh), using only the manager's API key:

```csharp
var schedules = route4MeV5.GetRouteSchedulesList(out var error);
if (error == null && schedules?["data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Route schedule assignments returned: {rows.Count}");
```

The complete `JObject` retains the [published `data` envelope](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Schedules/RouteScheduleList.cs). Each assignment can include `member_id`, `schedule_uid`, `route_id` and `vehicle_id`; additional fields, nulls and date strings remain intact. This method supplies no filter or pagination parameters and makes one request. Empty arrays remain empty, while empty or JSON-null responses return null. Request and parsing failures set `error`.

### Read a route's recurring schedule assignment

`Route4MeManagerV5.GetRouteSchedule` sends the bodyless `GET /modules/api/v5.0/recurring-routes/route-schedules/{route_id}` request from the [official cURL example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RecurringRoutes/get_route_schedule.sh), using the manager's API key:

```csharp
var routeSchedule = route4MeV5.GetRouteSchedule(routeId, out var error);
if (error == null && routeSchedule != null)
    Console.WriteLine("Route schedule response received.");
```

Set `routeId` to an existing route ID from your account. The complete `JObject` retains the [documented `data` envelope](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Schedules/RouteScheduleResponse.cs): route ID and name, assigned schedule UID, member ID, vehicle ID and the nested schedule definition. `GetSchedule` instead looks up a schedule definition by its UID. This method preserves nulls, date strings and additional fields without unwrapping either the assignment or nested schedule.

Empty or JSON-null responses return null. Invalid IDs, request failures and malformed JSON set `error`. This read does not assign or modify a schedule and does not change other route methods or sample runner defaults.

### Replace the custom data for a V5 route

Supply every key you want the route to retain. The API removes omitted keys and clears the map when you pass an empty dictionary. Use a test route for this example. [Published cURL request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Routes/update_route_custom_data.sh) · [Replacement behavior](https://github.com/route4me/route4me-python-sdk/blob/200aa4a649907a4799d42239f7c25a1d2e0c784a/route4me/routes_v5.py)

```csharp
var completeCustomData = new System.Collections.Generic.Dictionary<string, string>
{
    ["service_level"] = "standard",
    ["purchase_order"] = "PO-42"
};
var saved = route4MeV5.ReplaceRouteCustomData(testRouteId, completeCustomData, out var error);
```

To use the clearing form documented by the companion .NET SDK, call `ClearRouteCustomData` with the route ID and an explicit field name. This sends a single property with a JSON null value to the same endpoint and returns the complete response. [Published single-null clearing contract](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/Managers/RouteCustomDataManagerV5.cs#L143)

```csharp
var receipt = route4MeV5.ClearRouteCustomData(testRouteId, testFieldName, out var clearError);
```

### Read route status history

`Route4MeManagerV5.GetRouteStatusHistory` retrieves `GET /modules/api/v5.0/route-status/{routeId}/history`, as used by the [official Python SDK](https://github.com/route4me/route4me-python-sdk/blob/ba72e2f1bc3a0e63f921b3ab6212cccac027b6fc/route4me/route_status.py#L39).

```csharp
var history = route4MeV5.GetRouteStatusHistory(routeId, out var error);
if (history?.Data != null)
{
    foreach (var entry in history.Data)
        if (entry != null)
            Console.WriteLine($"{entry.Timestamp}: {entry.Status}, member {entry.MemberId}");
}
```

The [history response](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/RouteStatusHistory.json) retains its `data` envelope and server row order. IDs and statuses are strings; member IDs and epoch times are nullable 64-bit integers, and coordinates are nullable numbers. Pass the unescaped route ID. An empty `data` array remains empty; request failures return `null` and set `error`.

### Update a legacy route address with an addresses array

`Route4MeManager.UpdateRouteAddressWithAddresses` follows the [Linux](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Addresses/update_route_address_with_addresses.sh) and [Windows](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Addresses/update_route_address_with_addresses.bat) requests: `PUT https://api.route4me.com/api.v4/address.php` with `api_key`, `route_id` and `route_destination_id` in the query, and caller-supplied JSON. Supply the intended route, positive `long` destination ID, and address changes explicitly in a test account:

```csharp
var changes = new Newtonsoft.Json.Linq.JObject { ["addresses"] = testAddressChanges };
var responseBytes = route4Me.UpdateRouteAddressWithAddresses(
    testRouteId, testDestinationId, changes, out var error);
if (!string.IsNullOrEmpty(error))
    Console.WriteLine("Address update request failed.");
else if (responseBytes != null)
    Console.WriteLine("An HTTP success response was received.");
```

`testAddressChanges` is the caller's `JArray`. The request requires an explicit `addresses` array; empty arrays are allowed for server validation. Optional `parameters`, shown by the [published PHP method](https://github.com/route4me/route4me-php-sdk/blob/cae844c1b64852447acc6c50fe08b0c09ab909b6/src/Route4Me/Route.php), and all other supplied properties retain their presence and values. The SDK does not add fields or change the caller's object.

Successful response bytes are returned without JSON parsing or inferring which addresses changed; an empty body returns an empty byte array. HTTP errors and transport failures return null with fixed errors. This uses the existing 30-minute PUT timeout, normal TLS, and no cookies, redirects, retries or endpoint fallback. Keep request data, URLs and response bytes confidential. The typed `UpdateRouteDestination(Address, ...)` retains its separate flat request and typed response.

### Move addresses through the legacy route endpoint

`Route4MeManager.MoveAddressesFromRoute` sends the caller-supplied JSON object to `PUT https://api.route4me.com/api.v4/route.php` with the manager's API key and the explicit route ID in the query. The service validates the supplied address changes. [Published Python example](https://github.com/route4me/route4me-python-sdk/blob/ba72e2f1bc3a0e63f921b3ab6212cccac027b6fc/examples/addresses/move_destination_to_route.py) and [Go request contract](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/routing/move_route_addresses_json.go)

```csharp
using Newtonsoft.Json.Linq;

var changes = new JObject
{
    ["addresses"] = new JArray(
        new JObject { ["route_destination_id"] = testDepotId, ["is_depot"] = true },
        new JObject { ["route_destination_id"] = testDestinationId, ["sequence_no"] = 1, ["is_depot"] = false })
};
var route = route4Me.MoveAddressesFromRoute(testRouteId, changes, out var moveError);
```

The full route object preserves returned fields and explicit Boolean values. Empty or JSON-null successful bodies return null. Input, HTTP, transport and parsing failures set a fixed error description.

### Set a visit through the legacy API address endpoint

`SetLegacyApiAddressVisited` sends a bodyless `PUT https://api.route4me.com/api/address/update_address_visited.php`. The query contains the API key, route, address and member IDs, and `is_visited=1` to mark or `is_visited=0` to clear. The method returns the original HTTP 2xx response bytes. [Linux request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Addresses/mark_address_as_visited.sh) and [C++ request](https://github.com/route4me/route4me-cpp-sdk/blob/08500536fbfadf5622b22f7a553e469dc676d1a2/src/route4me.cpp#L511)

```csharp
var receipt = route4Me.SetLegacyApiAddressVisited(testRouteId, testAddressId, testMemberId, isVisited, out var error);
```

### Mark an address visited through the legacy route action

`MarkLegacyRouteAddressVisited` sends `PUT https://www.route4me.com/api/route/mark_address_visited.php` with an empty JSON object body. Its query contains the API key, route, address and member IDs, `is_visited=1`, and `format=json`. It returns the complete HTTP 200 response object so callers can inspect the server's `status`. [Published Go request](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/routing/routing.go)

```csharp
var receipt = route4Me.MarkLegacyRouteAddressVisited(testRouteId, testAddressId, testMemberId, out var error);
```

### Remove one destination through the legacy route endpoint

`Route4MeManager.RemoveRouteDestinationViaRoute` follows the published [Linux](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route/remove_route_destination_by_id.sh) and [Windows](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Route/remove_route_destination_by_id.bat) requests: bodyless `DELETE https://api.route4me.com/api.v4/route.php`, with `api_key`, `route_id`, `route_destination_id` and `format=json` in the query. Supply an explicit route ID and a positive `long` destination ID from a test account that you intend to remove:

```csharp
var receipt = route4Me.RemoveRouteDestinationViaRoute(testRouteId, testDestinationId, out var error);
if (!string.IsNullOrEmpty(error))
    Console.WriteLine("Destination deletion request failed.");
else if (receipt != null)
    Console.WriteLine("Destination deletion receipt received.");
```

The full `JObject` retains the server's `deleted` Boolean and any additional fields, as established by the [published Go response](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/routing/routing.go). A false value remains false; HTTP success does not create or change a deletion result. Empty or JSON-null successful bodies return null. Invalid input, HTTP, transport and parsing failures return null with a fixed error description. The existing address-endpoint `RemoveRouteDestination`, bulk action and V5 deletion methods retain their separate contracts.

### Read a legacy address through the WWW route endpoint

`Route4MeManager.GetLegacyRouteAddressViaRoute` sends a bodyless `GET https://www.route4me.com/api.v4/route.php` with the manager's API key, route ID and positive 64-bit destination ID. It returns the original HTTP 2xx response bytes, including an empty array for an empty body. [Published C request](https://github.com/route4me/route4me-c-sdk/blob/21e3ba0d7b98a5d7c65fe40cc8313fc1b5607222/src/route4me.c#L364)

```csharp
var body = route4Me.GetLegacyRouteAddressViaRoute(testRouteId, testDestinationId, out var error);
```

### Delete route destinations through the legacy bulk action

This operation deletes destinations. Use only IDs from a test account that you intend to remove. `Route4MeManager.DeleteRouteDestinations` sends the [published POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route/delete_route_destinations_action.sh) to `https://api.route4me.com/actions/route/delete_route_destination.php`:

```csharp
var response = route4Me.DeleteRouteDestinations(testDestinationIds, out var error);
if (string.IsNullOrEmpty(error) && response != null)
    Console.WriteLine("Destination deletion response received.");
```

Supply a nonempty `long[]` of numeric destination IDs. The method preserves their order and duplicates, formats them independently of the current culture and sends one multipart text field, `route_destination_ids`, containing comma-separated values. Only `api_key` and `format=json` are in the query. The API validates the ID values. This follows the [published PHP operation](https://github.com/route4me/route4me-php-sdk/blob/cae844c1b64852447acc6c50fe08b0c09ab909b6/src/Route4Me/Address.php#L213); the existing single-destination and optimization-destination DELETE methods retain their separate contracts.

The result is the complete JSON value as a `JToken`; no response fields, success flag or deleted count are inferred. Objects, arrays, primitive values and JSON null retain their meaning, and date-like strings remain strings. An empty body returns a null reference without an error. Input, HTTP, transport and parsing failures return null with a fixed error description. The request uses the established five-minute POST deadline and disposes its multipart content and response.

### Mark one V5 route destination as visited

`Route4MeManagerV5.MarkRouteDestinationVisited` follows the [published single-stop request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/RouteDestinations/mark_address_as_visited.bat): `PUT /modules/api/v5.0/route-destinations` with API-key authentication and JSON containing `route_id`, `route_destination_id`, `is_visited=true`, `lat` and `lng`. Use an intended destination in a test account:

```csharp
var destination = route4MeV5.MarkRouteDestinationVisited(routeIdInTestAccount,
    destinationIdInTestAccount, visitLatitude, visitLongitude, out var error);
if (error == null && destination != null)
    Console.WriteLine("Destination update returned.");
```

Pass the destination ID as `long` and the visit coordinates as `decimal`; zero and fractional values are preserved as JSON numbers. The method returns the complete destination `JObject`, retaining additional fields, nulls and date-like strings. Empty or JSON-null responses return null without inferring success; request or parsing failures return null and set `error`. This operation marks one stop visited. Bulk updates, clearing visited status and the separate `/mark_visited` operation are outside this example. Existing legacy methods retain their behavior.

### Read the complete legacy route address

`Route4MeManager.GetLegacyRouteAddress` sends a bodyless `GET https://api.route4me.com/api.v4/address.php` with the manager's API key, route ID and positive 64-bit destination ID. Omit `includeNotes` to leave the query flag unset, pass `true` for `notes=1`, or pass `false` for `notes=0`. The complete JSON object retains returned address fields, notes, manifest data and additional properties. [Java address request](https://github.com/route4me/route4me-java-sdk/blob/40e714958b7eddff351ec92de58939f24fb47974/src/main/java/com/route4me/sdk/services/routing/RoutingManager.java#L128) and [Node notes option](https://github.com/route4me/route4me-nodejs-sdk/blob/16eea06670dda25fd48e630a18daf045b59c3d93/src/resources/addresses.js#L51)

```csharp
var address = route4Me.GetLegacyRouteAddress(testRouteId, testDestinationId, out var error, includeNotes: true);
```

### Read a V5 route destination

`Route4MeManagerV5.GetDestination` retrieves a destination by its numeric ID. It sends `GET /modules/api/v5.0/route-destinations/{Id}`. [Published schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/route-destinations.json).

```csharp
long destinationId = 12345; // Replace with an existing route destination ID.
var destination = route4MeV5.GetDestination(destinationId, out var error);
if (destination != null)
    Console.WriteLine($"{destination["route_destination_id"]}: {destination["destination_name"]}");
```

The result is a `Newtonsoft.Json.Linq.JObject` with the API's field names and values, including nested fields, explicit nulls, and date-like strings. HTTP, transport, and JSON parsing failures return `null` and set `error`.

### Create and update V5 customers

`CreateCustomer` sends the [customer creation request](https://integrate.route4me.com/reference/create-customer), `POST /modules/api/v5.0/customers`. Supply the required string `name` and integer `accountable_person_id`:

```csharp
var customer = new Newtonsoft.Json.Linq.JObject
{
    ["name"] = "Delivery customer",
    ["accountable_person_id"] = accountablePersonId,
    ["status"] = 1
};
var created = route4MeV5.CreateCustomer(customer, out var error);
if (error == null && created != null)
    Console.WriteLine("Customer created.");
```

Use an existing member's ID for `accountablePersonId`. Each successful creation adds a new customer. The [update request](https://integrate.route4me.com/reference/update-customer) uses `PUT /modules/api/v5.0/customers/{customer_id}` and accepts partial fields:

```csharp
var changes = new Newtonsoft.Json.Linq.JObject
{
    ["external_id"] = Newtonsoft.Json.Linq.JValue.CreateNull(),
    ["status"] = 0
};
var updated = route4MeV5.UpdateCustomer(customerId, changes, out var error);
if (error == null && updated != null)
    Console.WriteLine("Customer updated.");
```

Set `customerId` to the existing customer's 32-character hexadecimal ID. Update does not require the creation fields; an empty object is passed to the API for validation. Both methods leave the caller's JSON unchanged and preserve explicit null, zero, false and nested values. Customer `status` is an integer (`0` or `1`). The returned `JObject` retains the complete customer resource, including contacts, contracts, facility details and additional fields; date-like strings remain strings. Validation, request or parsing failures return null and set `error`; an empty response or JSON null returns null without an error.

### Retrieve a V5 customer by ID

`GetCustomerById` sends `GET /modules/api/v5.0/customers/{customer_id}` with the SDK's API key. Pass the 32-character hexadecimal ID returned by Route4Me. The method returns the complete customer JSON object. [Customer API reference](https://integrate.route4me.com/reference/get-customer).

```csharp
var customerId = "0123456789ABCDEF0123456789ABCDEF"; // Replace with an existing customer ID.
var customer = route4MeV5.GetCustomerById(customerId, out var error);
if (customer != null)
    Console.WriteLine(customer["name"]);
```

### Delete a V5 customer by ID

`DeleteCustomer` sends the [documented bodyless DELETE request](https://integrate.route4me.com/reference/delete-customer) to `/modules/api/v5.0/customers/{customer_id}`. Set `customerId` to the 32-character hexadecimal ID of the customer you intend to remove, then invoke this explicitly:

```csharp
var deleted = route4MeV5.DeleteCustomer(customerId, out var error);
if (error == null && deleted?.Status == true)
    Console.WriteLine("Customer deleted.");
```

Only HTTP 204 confirms deletion. The returned `ResultResponse` has `Status = true` and `Code = 204`; `error` is null. Invalid IDs, request failures and unexpected success statuses return null and set `error`. The method does not infer success from an empty response or retry the deletion. This example does not change the sample runner's defaults.

### Predict optimization duration

`GetOptimizationPrediction` posts the existing `OptimizationParameters` to `/api.v4/predict-optimization-time.php`, as used by the [official C# SDK](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/Route4MeManager.cs#L230) and [Java SDK](https://github.com/route4me/route4me-java-sdk/blob/40e714958b7eddff351ec92de58939f24fb47974/src/main/java/com/route4me/sdk/services/routing/predict/optimization/time/PredictOptimizationTimeManager.java#L28). Supply the route parameters and addresses you want to evaluate.

```csharp
var prediction = route4Me.GetOptimizationPrediction(optimizationParameters, out string error);
if (prediction?.TimePrediction != null)
{
    foreach (var action in prediction.TimePrediction)
        Console.WriteLine($"{action.Model}: {action.Value} {action.Unit}");
}
```

The response retains the API's model names and time units. Duration values are nullable 64-bit integers. Request failures return `null` and set `error`.

### Add an optimization destination or get its route ID

The `Route4MeSDKTest` console project includes `AddOptimizationDestinations` and `GetRouteId`. Configure the example runner's existing `actualApiKey` setting. In `Route4MeSDKTest/Program.cs`, set `executeOption` and `executeParams` to one of the following pairs and run the console project.

```csharp
string executeOption = nameof(Route4MeExamples.GetRouteId);
object[] executeParams = { "OPTIMIZATION_PROBLEM_ID" };
```

```csharp
string executeOption = nameof(Route4MeExamples.AddOptimizationDestinations);
object[] executeParams = { "OPTIMIZATION_PROBLEM_ID", "717 5th Ave, New York, NY", 40.7669692, -73.9693864 };
```

Replace the placeholder with an existing optimization ID. The second example adds the supplied stop to that optimization and prints the destination IDs. Use a test optimization when trying it.

### List V5 vehicle capacity profiles

`ListVehicleCapacityProfiles` sends the bodyless `GET /modules/api/v5.0/vehicle-capacity-profiles` request from the [official cURL example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Vehicles/list_vehicle_capacity_profiles.sh), using only the manager's API key:

```csharp
var capacityProfiles = route4MeV5.ListVehicleCapacityProfiles(out var error);
if (error == null && capacityProfiles?["data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Capacity profile rows returned: {rows.Count}");
```

The overload below supplies a page, a page size and a search filter. Set `MergePages = true` to request server-side page merging. Unset options use the server defaults. [Vehicle API schema](https://github.com/route4me/route4me-json-schemas/blob/master/API5/vehicles.json)

```csharp
var filteredProfiles = route4MeV5.ListVehicleCapacityProfiles(
    new Route4MeSDK.QueryTypes.V5.VehicleCapacityProfileListOptions
    {
        Page = 2,
        PerPage = 25,
        SearchQuery = "Refrigerated"
    },
    out var filteredError);
if (filteredError == null && filteredProfiles?["data"] is Newtonsoft.Json.Linq.JArray filteredRows)
    Console.WriteLine($"Capacity profiles on this page: {filteredRows.Count}");
```

Both overloads return the complete `JObject`, including `data`, `links`, `meta`, nulls, date strings and additional fields. Each call makes one request. Empty or JSON-null responses return null without an error. Request or JSON parsing failures set the error result. [Published collection response](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Vehicles/VehicleCapacityProfilesResponse.cs)

### Retrieve a V5 vehicle capacity profile

`GetVehicleCapacityProfileById` uses the [documented GET /modules/api/v5.0/vehicle-capacity-profiles/{id}](https://integrate.route4me.com/reference/get-vehicle-capacity-profile) endpoint with this client's API key. Replace `42` with an existing capacity profile ID:

```csharp
var capacityProfile = route4MeV5.GetVehicleCapacityProfileById(42L, out var error);
if (error == null && capacityProfile != null)
    Console.WriteLine("Capacity profile received.");
```

The returned `JObject` preserves the full response, including nullable capacity limits, units, timestamps and additional fields. The current reference describes a bare resource; a `data` envelope returned by the service is also retained as received. Date-like strings stay strings, and decimal values retain their precision. The integer ID is formatted independently of the caller's culture; the API validates its value. Request failures and malformed or non-object JSON return null and set `error`; an empty response or JSON null returns null without an error.

Capacity profiles describe volume, weight, item and revenue limits. The existing `GetVehicleProfileById` method and vehicle-profile models continue to use the separate `/vehicle-profiles` resource.

### List, create, retrieve, update or delete V5 vehicle profiles

The `Route4MeSDKTest` console project includes five vehicle-profile examples. Configure its existing `actualApiKey` setting and choose one example in `Program.cs`. Set `executeOption` and `executeParams` to the matching pair, then run the console project from the `Route4MeSDKTest` directory.

| `executeOption` | `executeParams` |
| --- | --- |
| `nameof(Route4MeExamples.GetVehicleProfiles)` | `null` |
| `nameof(Route4MeExamples.CreateVehicleProfile)` | `new object[] { "Example profile" }` |
| `nameof(Route4MeExamples.GetVehicleProfileById)` | `new object[] { 42 }` |
| `nameof(Route4MeExamples.UpdateVehicleProfileName)` | `new object[] { 42L, "Updated profile name" }` |
| `nameof(Route4MeExamples.DeleteVehicleProfile)` | `new object[] { 42 }` |

For retrieval, update or deletion, replace `42` with the ID of a test vehicle profile. The create example prints the new ID. Update and deletion act on the ID you supply.

The listing example requests the first page of ten profiles from the [current vehicle-profile listing endpoint](https://integrate.route4me.com/reference/list-vehicle-profiles). It prints the pagination summary and each profile's ID and name, and handles empty results and request failures. It does not change any profiles.

The name update example calls `PatchVehicleProfile(long vehicleProfileId, JObject changes, out ResultResponse error)` with only `name`, using the [documented PATCH /modules/api/v5.0/vehicle-profiles/{id}](https://integrate.route4me.com/reference/update-vehicle-profile) operation. Choose a name of 1–100 characters. The `application/json` body contains only the supplied properties: omitted fields stay omitted, and explicit null, false, zero and nested values are retained without modifying the caller's object. The API validates field values and the integer ID; a null changes object fails before transport, while an empty object is sent unchanged.

The returned `JObject` keeps the complete updated resource, including additional fields and date-like strings. Empty or JSON-null responses return null without an error; request or parsing failures return null and set `error`. The existing typed `UpdateVehicleProfile` method keeps its behavior. The new example prints only an outcome message and does not change the runner's defaults.

### List vehicle profiles without pagination

`GetVehicleProfiles` also accepts `WithPagination = false` (the parameter's default). The [vehicle-profile API](https://integrate.route4me.com/reference/list-vehicle-profiles) returns a bare array in this mode; the SDK exposes it through the existing `VehicleProfilesResponse.Data` property. It also continues to accept object envelopes. Pagination fields stay unset when the server returns only an array.

```csharp
var profiles = route4MeV5.GetVehicleProfiles(
    new Route4MeSDK.QueryTypes.V5.VehicleProfileParameters { WithPagination = false }, out var error);
if (error == null && profiles != null)
    Console.WriteLine($"Vehicle profiles returned: {profiles.Data?.Length ?? 0}");
```

The paginated request and existing typed models remain unchanged. JSON null still returns null without an error; request failures and invalid JSON return null with an error.

### List facilities

`Route4MeManagerV5.GetFacilities` accepts search text, a page number, and a page size. The returned object includes `data`, `total`, `meta`, and `links` when supplied by the server. [API reference](https://integrate.route4me.com/reference/list-facilities).

```csharp
var facilities = route4MeV5.GetFacilities(new Route4MeSDK.QueryTypes.V5.FacilityListOptions
{
    SearchQuery = "Warehouse",
    Page = 1,
    PerPage = 25
}, out var error);
if (facilities?["data"] is Newtonsoft.Json.Linq.JArray rows)
    foreach (var facility in rows)
        Console.WriteLine(facility["facility_alias"]);
```

### Submit a bulk vehicle activation

Pass the IDs of vehicles you intend to activate. The [bulk activation endpoint](https://integrate.route4me.com/reference/activate-vehicles) returns HTTP 202 when it accepts the request for asynchronous processing.

```csharp
var accepted = route4MeV5.ActivateVehicles(new[] { testVehicleId }, out var error);
if (error == null && accepted?.Code == 202)
    Console.WriteLine("Vehicle activation request accepted.");
```

### Deactivate, restore, or delete V5 vehicles in bulk

Pass a nonempty array of 32-character hexadecimal vehicle IDs to the method for the operation you intend to submit. Each method sends an indexed `vehicle_ids` query and returns the complete HTTP 202 JSON acknowledgment. Processing continues asynchronously after acknowledgment. [Published vehicle schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/vehicles.json)

Deactivate selected vehicles.

```csharp
var acknowledgment = route4MeV5.BulkDeactivateVehicles(new[] { testVehicleId }, out var error);
```

Restore selected deleted vehicles.

```csharp
var acknowledgment = route4MeV5.BulkRestoreVehicles(new[] { testVehicleId }, out var error);
```

Delete selected vehicles.

```csharp
var acknowledgment = route4MeV5.BulkDeleteVehicles(new[] { testVehicleId }, out var error);
```

### Submit a V5 bulk vehicle update

`Route4MeManagerV5.BulkUpdateVehicles` submits one `POST /modules/api/v5.0/vehicles/bulk/update` request containing a `vehicles` array. Each update requires a 32-character hexadecimal `vehicle_id`. Supply the fields you intend to update on those test vehicles. [Published bulk update request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Vehicles/bulk_update_vehicles.sh)

```csharp
using Newtonsoft.Json.Linq;

var changes = new JArray(new JObject
{
    ["vehicle_id"] = testVehicleId,
    ["vehicle_alias"] = "Test vehicle"
});
var acknowledgment = route4MeV5.BulkUpdateVehicles(changes, out var updateError);
if (updateError == null && acknowledgment != null)
    Console.WriteLine("Vehicle update request accepted.");
```

HTTP 202 acknowledges submission. The SDK returns the response headers and complete raw text, preserving any job identifier supplied by the server. Call the vehicle job status or result method separately when you need progress.

### Read a V5 vehicle job

Use the job ID supplied by the API to read its status or result. Both calls return the complete JSON response and expose the actual HTTP status, including Accepted (202). [Status request](https://github.com/route4me/route4me-curl/blob/master/API_5/Linux/Vehicles/get_vehicle_job_status.sh) · [Result request](https://github.com/route4me/route4me-curl/blob/master/API_5/Linux/Vehicles/get_vehicle_job_result.sh)

```csharp
var status = route4MeV5.GetVehicleJobStatus(jobId, out var httpStatus, out var statusError);
var result = route4MeV5.GetVehicleJobResult(jobId, out var resultHttpStatus, out var resultError);
```

### List V5 vehicles by state

`Route4MeManagerV5.GetVehiclesByState` sends one bodyless `GET /modules/api/v5.0/vehicles` with the API key and a `show` query value of `active`, `all`, `pending` or `deleted`. The method returns the complete object, including the `results` array and any accompanying fields. [Published V5 vehicle schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/vehicles.json)

```csharp
var vehicles = route4MeV5.GetVehiclesByState("pending", out var stateError);
if (stateError == null && vehicles?["results"] is Newtonsoft.Json.Linq.JArray results)
    Console.WriteLine($"Pending vehicles returned: {results.Count}");
```

An empty `results` array remains part of the response. JSON null and an empty response body return null. Invalid states, request failures and invalid JSON set `stateError`.

### Temporarily assign a vehicle to a member

`Route4MeManagerV5.AssignVehicleToMember` sends the [current assignment request](https://integrate.route4me.com/reference/create-temporary-vehicle.md) to `POST /modules/api/v5.0/vehicles/assign`. This changes the vehicle's member assignment. Use a test account with an existing test vehicle and member, and choose the intended expiration time in Unix seconds:

```csharp
var assignment = new VehicleAssignmentRequest
{
    VehicleId = vehicleId,
    AssignedMemberId = memberId,
    ExpiresAt = expiresAtUnixSeconds,
    ForceAssignment = false
};
var response = route4MeV5.AssignVehicleToMember(assignment, out var error);
if (error == null)
{
    var rows = response as Newtonsoft.Json.Linq.JArray;
    if (response is Newtonsoft.Json.Linq.JObject envelope)
        rows = envelope["data"] as Newtonsoft.Json.Linq.JArray;
    if (rows != null) Console.WriteLine($"Assignment rows returned: {rows.Count}");
}
```

`VehicleAssignmentRequest` is in `Route4MeSDK.QueryTypes.V5`. The vehicle ID must contain 32 hexadecimal characters, and both numeric fields are required and nonnegative. Optional `VehicleLicensePlate`, `AcceptingNewTasks` and `ForceAssignment` are omitted when null; explicit false values and an empty plate are preserved. The API validates the assignment's account-specific values and optional plate constraints.

The complete `JToken` retains the current `{data:[...]}` response and the bare array in the [older published vehicle schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/vehicles.json), including multiple rows, nulls and extra fields. Date-like strings remain strings. JSON null is a null-valued token; an empty body returns a null reference. Errors return null and set `error`. The existing `CreateTemporaryVehicle` method and its string-valued request model remain available with their existing behavior.

### Search vehicles by location

`SearchVehiclesByLocation(VehicleSearchParameters, out ResultResponse)` sends the [documented POST /modules/api/v5.0/vehicles/search](https://integrate.route4me.com/reference/search-vehicle) request with `vehicle_ids`, `lat` and `lng` in its JSON body. The [official cURL example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Vehicles/search_vehicles.sh) uses the same endpoint and fields. The method returns complete `JObject[]` rows containing `vehicle`, `vehicleLocation`, `distance` and additional fields; date-like strings remain strings.

To run the count-only example, configure `actualApiKey` in the existing example project's `appsettings.json`, select this method in `Route4MeSDKTest/Program.cs`, and replace the empty ID with an existing vehicle ID and the coordinates with your intended search location:

```csharp
string executeOption = nameof(Route4MeExamples.SearchVehiclesByLocation);
object[] executeParams = { new[] { "" }, 0d, 0d };
```

Run `dotnet run --project Route4MeSDKTest.csproj` from `route4me-csharp-sdk/Route4MeSDKTest`. The example rejects missing, invalid or all-zero placeholder IDs and invalid geographic coordinates before sending a request. Zero coordinates are valid and are sent explicitly. It prints only an outcome or count, and does not change the runner's default selection.

The SDK method requires a non-null ID array, hexadecimal IDs and finite latitude/longitude values; an empty ID array is sent for API validation. It preserves ID order and duplicates and leaves the caller's parameters unchanged. Empty arrays, null rows and JSON-null responses retain their meanings; request or parsing failures return null and set `error`. The existing obsolete `SearchVehicles` method retains its flat `Vehicle[]` contract.

### Retrieve a facility by ID

`Route4MeManagerV5.GetFacility` uses the [documented facility lookup](https://integrate.route4me.com/reference/get-facility) at `GET /modules/api/v5.0/facilities/{facility_id}`.

```csharp
var facility = route4MeV5.GetFacility("0123456789ABCDEF0123456789ABCDEF", out var error);
if (facility != null)
    Console.WriteLine($"{facility["facility_alias"]}: {facility["address"]}");
```

Replace the sample ID with an existing facility's 32-character hexadecimal ID. The returned `JObject` retains the complete facility resource, including the coordinate string, integer status, facility-type relations, custom data and additional fields. Date-like strings remain strings. Invalid IDs, request failures and malformed or non-object JSON return `null` and set `error`; JSON `null` or an empty response returns `null` without an error.

### Update a V5 facility

`UpdateFacility` sends the supplied JSON to `PUT /modules/api/v5.0/facilities/{facility_id}` and returns the complete updated facility as a `JObject`. Pass the existing facility ID and all required fields. An explicit JSON null in `custom_data` removes that key. [Update facility reference](https://integrate.route4me.com/reference/update-facility).

```csharp
using Newtonsoft.Json.Linq;

var facilityId = "0123456789ABCDEF0123456789ABCDEF"; // Replace with a test facility ID.
var payload = new JObject
{
    ["facility_alias"] = "East warehouse",
    ["address"] = "123 Main Street",
    ["coordinates"] = new JObject { ["lat"] = 40.71, ["lng"] = -74.01 },
    // Replace 123 with a facility type ID from the test account.
    ["facility_types"] = new JArray(new JObject { ["facility_type_id"] = 123, ["is_default"] = false }),
    ["custom_data"] = new JObject { ["obsolete_code"] = JValue.CreateNull() }
};
var updatedFacility = route4MeV5.UpdateFacility(facilityId, payload, out var error);
```

### Delete a V5 facility

`DeleteFacility` sends `DELETE /modules/api/v5.0/facilities/{facility_id}` with an empty body. It returns the server's facility array as `JObject[]`, including an empty array when the server returns one. [Delete facility reference](https://integrate.route4me.com/reference/delete-facility).

```csharp
var facilityId = "0123456789ABCDEF0123456789ABCDEF"; // Replace with the test facility to delete.
var facilities = route4MeV5.DeleteFacility(facilityId, out var error);
```

### Register a legacy telematics member explicitly

The runnable `legacy-telematics-register-member` command calls the existing `Route4MeManager.RegisterTelematicsMember` method. Both the [published Linux request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Telematics/register_member.sh) and [Windows request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Telematics/register_member.bat) use bodyless `GET https://api.route4me.com/api.v4/telematics/register.php` with `api_key` and `member_id`. Despite the GET verb, this is a registration operation: run it only for the test-account member you intend to register.

Supply `ROUTE4ME_API_KEY` through your environment without putting its value in command history. From the repository root, pass your intended member ID explicitly:

```powershell
dotnet run --project route4me-csharp-sdk/Route4MeSDKTest -- legacy-telematics-register-member --help
dotnet run --project route4me-csharp-sdk/Route4MeSDKTest -- legacy-telematics-register-member $memberId
```

The command accepts one positive integer within the existing SDK's `uint` range. Missing, malformed or extra arguments and an absent API key stop before any request. Exit codes are `0` for a response containing a nonempty token, `1` for request failure or an unusable response, and `2` for invalid configuration. Output contains only a fixed status message; it never prints the token, response object or raw SDK errors. The public SDK method, response model and default example selection remain unchanged.

### Create, update or delete a legacy telematics connection

`CreateLegacyTelematicsConnectionJson`, `UpdateLegacyTelematicsConnectionJson` and `DeleteLegacyTelematicsConnection` use `https://api.route4me.com/api.v4/telematics/connections.php`. Creation and update submit JSON with an integer vendor ID and explicitly supplied strings. The optional `validate_remote_credentials` field is a JSON string. Update and bodyless delete use the exact connection token. [Published create](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Telematics/register_connection.sh), [update](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Telematics/update_connection.sh) and [delete](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Telematics/delete_connection.sh) requests.

The example uses `ROUTE4ME_TELEMATICS_API_TOKEN` from your environment. For create or update, set `ROUTE4ME_TELEMATICS_CONNECTION_NAME`, `ROUTE4ME_TELEMATICS_VENDOR_USERNAME` and `ROUTE4ME_TELEMATICS_VENDOR_PASSWORD` and pass the positive test vendor ID and explicit validation setting. For update or delete, set `ROUTE4ME_TELEMATICS_CONNECTION_TOKEN` to the intended test connection. The delete command requires `--confirm`. Run only the command for the change you intend to make.

```powershell
dotnet run --project route4me-csharp-sdk/Route4MeSDKTest -- legacy-telematics-connection-mutation --help
dotnet run --project route4me-csharp-sdk/Route4MeSDKTest -- legacy-telematics-connection-mutation create $testVendorId true
dotnet run --project route4me-csharp-sdk/Route4MeSDKTest -- legacy-telematics-connection-mutation update $testVendorId true
dotnet run --project route4me-csharp-sdk/Route4MeSDKTest -- legacy-telematics-connection-mutation delete --confirm
```

The SDK returns the complete response object when supplied, including any confidential fields. An empty successful response has an empty error string and no object. The example prints fixed messages and exits with `0` on acknowledgment, `1` on failure or `2` for invalid arguments or missing configuration.

### List production V5 telematics connections

`Route4MeManagerV5.ListTelematicsConnections` uses the [documented production list endpoint](https://integrate.route4me.com/reference/list-telematics-connections), `GET /modules/api/v5.0/telematics/connections`, with optional `connection_token`, `page` and `per_page` query values and no body.

```csharp
var connections = route4MeV5.ListTelematicsConnections(
    new Route4MeSDK.QueryTypes.V5.TelematicsConnectionListParameters { Page = 1, PerPage = 25 }, out var error);
if (error == null && connections != null)
    Console.WriteLine($"Telematics connections returned: {connections.Length}.");
```

Pass `null` for the parameters, or leave individual settings null, to use service defaults. `Page` must be at least 1; `PerPage` must be from 1 through 100. `ConnectionToken` accepts the original, unescaped token; null omits the filter and an empty string remains explicit. The returned array retains complete `JObject` rows, including nullable values, nested metadata, synchronization details and date-like strings. Connection rows can contain confidential account and vendor fields; keep them out of console output and logs. Empty arrays remain empty, while JSON null or an empty response returns null without an error. Validation, request and parsing failures return null and set `error`. Token-filtered failures use fixed descriptions without request URLs, response bodies or credentials. The existing `GetTelematicsConnections` and `GetTelematicsConnectionByToken` methods retain their historical gateway and V4 behavior.

To run the production token-filter example, configure `ROUTE4ME_API_KEY` and `ROUTE4ME_TELEMATICS_CONNECTION_TOKEN` in the environment for your intended account. From the repository root:

```powershell
dotnet run --project route4me-csharp-sdk/Route4MeSDKTest -- v5-telematics-connection --help
dotnet run --project route4me-csharp-sdk/Route4MeSDKTest -- v5-telematics-connection
```

Token-filtered SDK requests require a nonblank manager API key; an absent key fails before sending the connection token. The command accepts no credential arguments and prints only the returned row count or a fixed failure message. It reads the server-selected page and does not follow pagination automatically.

### Register a virtual telematics vendor account

`Route4MeManager.RegisterVirtualTelematicsVendorAccount` registers the supplied positive member ID with the gateway. The published request uses a bodyless `GET https://production-api-telematics.route4me.com/api` with `Accept: text/html` and the manager's API key, `member_id` and `is_virtual=true` in the query. Call it only for the test-account member you intend to register. [Published request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Telematics/Windows/register_vendor_account.bat)

```csharp
var receipt = route4Me.RegisterVirtualTelematicsVendorAccount(testMemberId, out var error);
```

The complete JSON receipt can include a confidential `api_token`. Keep it out of console output and logs. An empty successful response returns null with an empty error string. Failures return a fixed error description. [Response schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/Telematics/Telematics_register_vendor_account.json)

### Read vehicle tracking from the legacy telematics gateway

`Route4MeManager.GetTelematicsGatewayVehicleTrack` follows the [official tracking request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Telematics/Windows/get_vehicle_tracking.bat): bodyless `GET https://production-api-telematics.route4me.com/api/info/vehicle/{vehicleId}/track`. Supply the gateway token from secure application configuration and an existing gateway vehicle ID. The only query parameter is `api_token`.

```csharp
var track = route4Me.GetTelematicsGatewayVehicleTrack(apiToken, vehicleId, out var error);
if (string.IsNullOrEmpty(error) && track != null)
    Console.WriteLine($"Gateway tracking rows returned: {track.Length}");
```

The complete `JObject[]` preserves the published timestamp, latitude, longitude and speed fields, nullable values and additional metadata. Date-like strings remain strings. Empty arrays remain empty; empty or JSON-null responses return null with an empty error string. Blank tokens, blank or dot-segment IDs, request failures and parsing failures return null with a credential-free error description. This method follows the legacy request without date filters. The existing V5 `GetVehicleTrackByDate` keeps its numeric ID, optional calendar dates, API-key authentication and object response.

### Read one vehicle from the legacy telematics gateway

`Route4MeManager.GetTelematicsGatewayVehicleInfo` uses the [official bodyless GET request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Telematics/Windows/get_telematics_vehicle.bat) at `https://production-api-telematics.route4me.com/api/info/vehicle/{vehicleId}`. Supply the gateway `apiToken` from secure application configuration and an existing gateway vehicle ID. Authentication uses only `api_token`; the manager's Route4Me API key is not sent.

```csharp
var vehicleInfo = route4Me.GetTelematicsGatewayVehicleInfo(apiToken, vehicleId, out var error);
if (string.IsNullOrEmpty(error) && vehicleInfo != null)
    Console.WriteLine("Vehicle information received.");
```

The returned `JObject` retains the gateway's mixed field types, nullable vehicle details, coordinates, timestamps, nested `custom_data` and `vin_data`, and additional fields. Date-like strings stay strings. IDs and tokens are escaped separately; blank values and dot-segment IDs fail before transport. Request and parsing failures return null with a credential-free error message. Empty or JSON-null responses return null with an empty error string. Existing V5 vehicle reads and SwaggerHub constants retain their current behavior.

### Read vehicle locations from the legacy telematics gateway

`Route4MeManager.GetTelematicsGatewayVehicleLocations` calls the [official gateway request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Telematics/Windows/Telematics%20Calls/get_telematics_vehicles_locations.bat): `GET https://production-api-telematics.route4me.com/api/connections/{connectionToken}/vehicles/locations`. Supply the separate gateway `apiToken` and `connectionToken` from your secure application configuration. This request uses only `api_token` authentication; it does not send the manager's Route4Me API key.

```csharp
var locations = route4Me.GetTelematicsGatewayVehicleLocations(apiToken, connectionToken, out var error);
if (string.IsNullOrEmpty(error) && locations != null)
    Console.WriteLine($"Gateway location rows returned: {locations.Length}");
else
    Console.WriteLine("Gateway locations were not returned.");
```

The complete `JObject[]` retains the [published response](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Telematics/Windows/Telematics%20Calls/get_telematics_vehicles_locations_RESPONSE.json), including the mixed field names `vehicle_id`, `EventDateTime`, `Speed`, `Latitude`, `Longitude`, and nested `custom_data`. Empty arrays stay empty; empty or JSON-null responses return null with an empty error string. Failures return null and a description that omits credentials, request URLs and response bodies. The example prints only the returned row count.

This is the legacy gateway connection read. The production V5 `ListTelematicsConnections` and `GetVehicleLocations` operations keep their existing hosts, authentication and response models. Normal HTTPS certificate validation remains enabled.

### Read grouped event statistics

`Route4MeManager.GetGroupedStatistics` sends one [published statistics GET](https://github.com/route4me/route4me-curl/tree/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Statistics) to `oa.route4me.com`. Choose an event and pass Unix timestamps in seconds as the `from_ts` and `trim_ts` values.

```csharp
var result = route4Me.GetGroupedStatistics(
    Route4MeSDK.QueryTypes.GroupedStatistic.RoutesCreated,
    fromTimestamp, trimTimestamp, out var error);
if (string.IsNullOrEmpty(error) && result?["data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Grouped count rows returned: {rows.Count}");
```

Available events are GPS tracks received, analysis sessions created, depots detected, routes created, route destinations created, stops detected, and telematics connections created. The complete response preserves each returned `time` and `counter` value and any additional fields. Errors populate `error`. An empty or JSON-null response returns null.

### List connection accounts from the legacy telematics gateway

`Route4MeManager.ListTelematicsGatewayConnections` sends the [official bodyless GET request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Telematics/Windows/show_telematic_connections_accounts.bat) to `https://production-api-telematics.route4me.com/api/connections`. Supply the gateway token from secure application configuration. The request uses only `api_token`, with no filters or pagination parameters.

```csharp
var connections = route4Me.ListTelematicsGatewayConnections(apiToken, out var error);
if (string.IsNullOrEmpty(error) && connections != null)
    Console.WriteLine($"Gateway connection rows returned: {connections.Length}");
```

The complete `JObject[]` preserves the published connection fields, their mixed value types, nullable attributes, account details and additional metadata. Date-like strings stay strings. Empty arrays remain empty; empty or JSON-null responses return null with an empty error string. Failures return null and a credential-free error description. The example prints only the row count. Historical V4 and SwaggerHub methods, the production V5 list, and connection-specific location reads retain their existing behavior.

### Read errors from the legacy telematics gateway

`Route4MeManager.GetTelematicsGatewayErrors` reads `GET /api/errors` from the legacy telematics gateway. Supply the gateway token from your application configuration. `page` and `limit` are optional query values. [Published gateway error request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Telematics/Windows/telematic_connections_errors.bat).

```csharp
var errors = route4Me.GetTelematicsGatewayErrors(apiToken, page: 1, limit: 25, errorString: out var error);
if (string.IsNullOrEmpty(error) && errors?["data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Gateway error rows returned: {rows.Count}");
```

The returned `JObject` retains pagination and the diagnostic rows. The example prints only the row count. Failures return a credential-free error description.

### Autocomplete an address

`AutocompleteAddress` retrieves suggestions using the [published address autocomplete request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Other/autocomplete_address.bat). Optional filters control whether address book and order matches are included. Omitted filters retain the API defaults.

```csharp
var suggestions = route4Me.AutocompleteAddress(
    "10700 Heatherwood Dr Spotsylvania", out string error,
    includeAddressBook: true, includeOrders: false);
if (suggestions != null)
{
    foreach (var suggestion in suggestions)
        Console.WriteLine(suggestion["name"]);
}
```

The result is an array of `Newtonsoft.Json.Linq.JObject` values, retaining coordinates, bounding boxes, nullable fields, and additional response fields. An empty JSON array remains an empty array. HTTP, transport, and JSON parsing failures return `null` and set `error`.

### View drivers through the legacy endpoint

`Route4MeManager.ViewDrivers` follows the [official driver-list request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Members/member_get_drivers.sh): bodyless `GET /api/drivers/view_drivers.php` on `api.route4me.com`, using only the manager's API key in the query.

```csharp
var response = route4Me.ViewDrivers(out var error);
if (string.IsNullOrEmpty(error) && response is Newtonsoft.Json.Linq.JArray drivers)
    Console.WriteLine($"Driver rows returned: {drivers.Count}");
```

The published shared output contains driver rows with `driver_id`, `driver_alias` and `driver_email`. This method returns the complete `JToken` without requiring that shape, preserving additional fields, mixed values and date-like strings. An empty body returns null; JSON null remains a JSON null token. Request or JSON parsing failures return null and set a fixed error description. No filters or pagination are added, and the existing legacy user and V5 team methods retain their contracts.

### Record a completed app license purchase

`Route4MeManager.RecordAppLicensePurchase` records an existing purchase receipt through `POST https://api.route4me.com/api/member/user_license.php`. Supply the eight values from the completed purchase. The receipt is sent as an opaque string in the JSON body. [Published cURL request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Members/app_purchase_user_license.sh) and [Go SDK contract](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/users/app_license.go)

```csharp
var purchase = new Route4MeSDK.QueryTypes.AppLicensePurchase(
    memberId, sessionGuid, deviceId, deviceType, subscriptionName, purchaseToken, completedReceipt, format);
var reply = route4Me.RecordAppLicensePurchase(purchase, out var error);
```

The complete response body is returned as bytes. A non-200 response also sets a fixed status error. Interpret the receipt response before treating the license as confirmed. Keep the purchase fields and response out of console output and logs.

### Edit one member through the legacy member endpoint

`Route4MeManager.EditLegacyMember` sends `PUT https://www.route4me.com/api/member/view_users.php` with the manager's API key in the query. Supply the intended test member through `member_id` as a positive JSON integer or nonblank string, and include only the fields you want to change. Values are sent as supplied, including empty strings, zero, false and null for those fields. [Published Linux request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Members/edit_legacy_member.sh) and [Windows request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Members/edit_legacy_member.bat)

```csharp
var changes = new Newtonsoft.Json.Linq.JObject
{
    ["member_id"] = testMemberId,
    ["member_phone"] = testPhone
};
var receipt = route4Me.EditLegacyMember(changes, out var error);
```

An HTTP 200 response returns the original body bytes, including an empty array for an empty body. Check the receipt according to your application's contract and handle it as confidential. Other statuses and request errors return null and set a fixed error description. [Published Go receipt handling](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/users/legacy_member.go)

### Request deletion of one legacy member

`Route4MeManager.DeleteLegacyMember` sends a JSON `DELETE https://www.route4me.com/api/member/view_users.php`. It uses the manager's API key in the query and the specified positive `member_id` as the only body field. Supply the test member you intend to remove. [Published cURL request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Members/delete_legacy_member.sh) and [C++ input example](https://github.com/route4me/route4me-cpp-sdk/blob/42c64e70860e7f5795752f9b84015372e6a0f219/test/member_delete_data.json)

```csharp
var receipt = route4Me.DeleteLegacyMember(testMemberId, out var error);
```

An HTTP 2xx reply returns the original response bytes, including an empty array when no body arrives. Interpret the receipt before treating the member as deleted. Other statuses and request errors return null with a fixed error description.

### List users through the legacy member endpoint

`Route4MeManager.GetMemberUsers` requests `GET /api/member/view_users.php` with the manager's API key and the server's default listing options. It returns the full JSON object, including the `results` array. [Published member user listing](https://route4me.github.io/route4me-api-docs/#members-sub-users)

```csharp
var response = route4Me.GetMemberUsers(out var memberUsersError);
if (string.IsNullOrEmpty(memberUsersError) && response?["results"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Member users returned: {rows.Count}");
```

`Route4MeManager.ListMemberUsers` requests a single page from `GET /api/member/view_users.php` using the manager's API key and the supplied `limit` and `offset`. It returns the complete user rows. [Legacy member list reference](https://github.com/route4me/route4me-java-sdk/blob/40e714958b7eddff351ec92de58939f24fb47974/src/main/java/com/route4me/sdk/services/users/UsersManager.java#L45).

```csharp
var users = route4Me.ListMemberUsers(50, 0, out var error);
if (string.IsNullOrEmpty(error) && users != null)
    Console.WriteLine($"Users in this page: {users.Length}");
```

An empty array is returned as an empty page. Both methods return null for JSON null or an empty body. A failed request or malformed response returns null with an error.

### Register a member for a webinar

Use the member's contact details and the scheduled date supplied for a webinar you intend to register for. The request sends URL-encoded form fields, including `webinar_date`. It returns the original JSON or plain-text response, which the caller can check for the registration outcome. [Published SDK example](https://github.com/route4me/route4me-python-sdk/blob/200aa4a649907a4799d42239f7c25a1d2e0c784a/examples/members/webinar_registration.py)

```csharp
var registration = new Route4MeSDK.QueryTypes.WebinarRegistrationParameters
{
    EmailAddress = registrantEmail,
    FirstName = registrantFirstName,
    LastName = registrantLastName,
    PhoneNumber = registrantPhone,
    CompanyName = registrantCompany,
    MemberId = memberId,
    WebinarDate = scheduledWebinarDate
};
var responseText = route4Me.RegisterForWebinar(registration, out var error);
```

### List a page of V5 team users

Use [the paginated team user endpoint](https://integrate.route4me.com/reference/list-users-paginated) to request one page with optional search, driver and optimization problem filters. The response retains the member rows in `items`, the reported `total` and the server's `error` array.

```csharp
var options = new Route4MeSDK.QueryTypes.V5.TeamMemberPageParameters
{
    Page = 1,
    PerPage = 25,
    DriversOnly = true
};
var page = route4MeV5.ListTeamMembersPaginated(options, out var error);
if (error == null && page != null)
{
    var users = page["items"] as Newtonsoft.Json.Linq.JArray;
    var total = page["total"];
    Console.WriteLine($"Users in this page: {users?.Count ?? 0}");
    Console.WriteLine($"Total reported by the API: {total}");
}
```

### Upload a V5 team file

`Route4MeManagerV5.UploadTeamFile` sends the file bytes and tag in a multipart request. Use a test account, a test workbook and the tag for that upload in this [published Excel upload example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/UploadFIles/upload_excel_file.bat).

```csharp
var upload = route4MeV5.UploadTeamFile(
    File.ReadAllBytes(testWorkbookPath), Path.GetFileName(testWorkbookPath), uploadTag, out var error);
if (error == null && upload != null)
    Console.WriteLine("The API returned the team file upload record.");
```

The response retains processing status, tags and any additional fields supplied by the server.

### Update a V5 team user with JSON

`Route4MeManagerV5.PatchTeamMember` sends the [published JSON PATCH](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/TeamManagement/update_team_user.sh) to `/modules/api/v5.0/team/users/{user_id}`. Use an existing member in an account reserved for testing:

```csharp
var changes = new Newtonsoft.Json.Linq.JObject
{
    ["member_first_name"] = "Test member"
};
var result = route4MeV5.PatchTeamMember(testMemberId, changes, out var error);
if (error == null && result != null)
    Console.WriteLine("The API returned a team user update response.");
```

The ID is a `long`, and the API validates its allowed range. Supply only the fields to change; the method preserves omitted fields, explicit false, zero, null and nested JSON without modifying the caller's object. The [current reference](https://integrate.route4me.com/reference/update-user) describes a bare member object, while an [older published schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/team-management.json) describes an array. The returned `JToken` retains the actual JSON shape and additional fields, with date-like strings unchanged. Empty responses return null; JSON null remains a JSON-null token. Invalid input, request failures and malformed JSON return null and set `error`. Avoid printing the member payload or returned account details.

### Read a complete V5 team member

`Route4MeManagerV5.GetTeamMemberByIdRaw` sends the [documented bodyless GET](https://integrate.route4me.com/reference/get-user) to `/modules/api/v5.0/team/users/{id}` with the manager's API key. Use an existing member ID from your account:

```csharp
var member = route4MeV5.GetTeamMemberByIdRaw(memberId, out var error);
if (error == null && member != null)
    Console.WriteLine("A member response was returned.");
```

The `long` ID is sent as an invariant integer; the API validates its range. The complete `JObject` preserves nullable values, nested fields, date-like strings and additional properties. In particular, the current reference declares `display_max_routes_future_days` as a nullable boolean, while the [published response example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/TeamManagement/get_userbyid_RESPONSE.json) supplies a number. This method retains either representation without conversion. The existing `GetTeamMemberById` method and its integer property remain unchanged. Empty or JSON-null responses return null without an error; request failures and invalid JSON return null and set `error`. Avoid printing the member payload or account details.

### Filter V5 team users

`Route4MeManagerV5.ListTeamMembers` sends `GET /modules/api/v5.0/team/users` with optional `query`, `drivers_only`, `optimization_problem_id` and `facility_ids` filters. [Team-user list reference](https://integrate.route4me.com/reference/list-users).

```csharp
var users = route4MeV5.ListTeamMembers(new Route4MeSDK.QueryTypes.V5.TeamMemberListParameters
{
    Query = "Dispatch",
    DriversOnly = false,
    FacilityIds = new[] { "0123456789ABCDEF0123456789ABCDEF" } // Replace with an existing facility ID.
}, out var error);
if (error == null && users != null)
    Console.WriteLine($"Matching users: {users.Length}");
```

Explicit `false`, `true` and empty strings are sent. Pass null parameters to leave all filters unset. Each supplied 32-character hexadecimal facility ID is sent as a separate `facility_ids` value. An empty facility ID array omits the filter. The returned `JObject[]` retains complete member rows, including permissions, custom data, nullable values and date-like strings. Validation, request and parsing failures return null and set `error`. An empty response array remains empty. JSON null or an empty response returns null without an error.

### List one page of notes for a route

`Route4MeManagerV5.GetNotesByRoute` sends the [published bodyless GET](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Notes/get_notes_by_route.sh) to `/modules/api/v5.0/notes/route/{route_id}`, with the manager's API key and any supplied `page` and `per_page` query values:

```csharp
var notes = route4MeV5.GetNotesByRoute(routeId, 1, 100, out var error);
if (error == null && notes?["data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Notes returned in this page: {rows.Count}");
```

Pass the route ID without URL escaping. Each pagination argument may be null to leave it unset; supplied values must be at least one. The method makes one request and does not fetch further pages. The complete `JObject` retains the [published collection envelope](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Notes/RouteNoteCollection.cs): `data`, `total`, `current_page`, `last_page` and `per_page`, including additional fields and nested note values. Date-like strings remain strings. Empty or JSON-null responses return null without an error; invalid input, request failures and malformed JSON return null and set `error`.
\n### Delete a V5 route note

`Route4MeManagerV5.DeleteNote` sends the [published bodyless DELETE](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Notes/delete_note.sh). Use a note created in a test account when trying this example.

```csharp
var result = route4MeV5.DeleteNote(testNoteId, out var error);
if (error == null && result != null)
    Console.WriteLine("The API returned a note deletion result.");
```

The response keeps the status, returned note ID and any additional fields.

### Update a V5 note and create notes in bulk

Use notes and routes belonging to a test account for these write operations. `UpdateNote` sends the [published JSON POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Notes/update_note.sh) to `/modules/api/v5.0/notes/{note_id}`. Pass an unescaped numeric or opaque note ID and only the fields you want to send:

```csharp
var updated = route4MeV5.UpdateNote(testNoteId, new Newtonsoft.Json.Linq.JObject
{
    ["strNoteContents"] = "Updated test account note",
    ["device_type"] = "web"
}, out var updateError);
if (updateError == null && updated != null)
    Console.WriteLine("The API returned the updated note.");
```

`BulkCreateNotes` sends the [published bulk JSON POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Notes/bulk_create_notes.sh) to `/modules/api/v5.0/notes/bulk-create`. The [official example](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKTest/Examples/API5/Notes/BulkCreateNotes.cs) includes both destination notes and route-level notes:

```csharp
var batch = new Newtonsoft.Json.Linq.JObject
{
    ["notes"] = new Newtonsoft.Json.Linq.JArray(
        new Newtonsoft.Json.Linq.JObject
        {
            ["route_id"] = testRouteId,
            ["address_id"] = testDestinationId,
            ["strNoteContents"] = "Test account destination note"
        },
        new Newtonsoft.Json.Linq.JObject
        {
            ["route_id"] = testRouteId,
            ["strNoteContents"] = "Test account route-level note"
        }),
    ["device_type"] = "web"
};
var result = route4MeV5.BulkCreateNotes(batch, out var bulkError);
if (bulkError == null && result?["status"]?.Type == Newtonsoft.Json.Linq.JTokenType.Boolean)
    Console.WriteLine($"Bulk note status: {(bool)result["status"]}");
```

The bulk request requires a nonempty `notes` array of objects, each with nonblank `route_id` and `strNoteContents` strings. A destination selector is optional; documented selectors include `address_id` and `destination_uuid`. The SDK preserves the supplied fields, array order, explicit nulls and omitted values without changing the caller's object. It returns the full update note or bulk result; bulk `status` and `async` remain separate response fields, with no polling. Empty or JSON-null responses return null; input, HTTP and JSON errors set the corresponding error result. These methods accept JSON fields and do not read or upload local files.

### Read a V5 route note

`Route4MeManagerV5.GetNote` uses the [published V5 note request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Notes/get_note.sh) to read one note by its numeric ID. The response keeps the full note, including any additional fields.

```csharp
var note = route4MeV5.GetNote(noteId, out var error);
if (error == null && note != null)
    Console.WriteLine("The route note was returned.");
```

### Create a V5 note on a route

Use `Route4MeManagerV5.CreateNote` with a route and destination from your test account. It sends the [published JSON POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Notes/create_note.sh) to `/modules/api/v5.0/notes`:

```csharp
var fields = new Newtonsoft.Json.Linq.JObject
{
    ["route_id"] = testRouteId,
    ["address_id"] = testDestinationId,
    ["strNoteContents"] = "Test account delivery note"
};
var createdNote = route4MeV5.CreateNote(fields, out var error);
if (error == null && createdNote?["note_id"] != null)
    Console.WriteLine("The API returned the created route note.");
```

The [published add-to-route example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/Notes/add_notes_to_route_data.json) shows additional JSON fields that callers can supply. The SDK sends the supplied object directly and returns the complete note, including the note ID, destination and additional fields. An empty or JSON-null response returns null. A null request, HTTP failure or invalid response sets `error`.

### Read driver review settings by tracking number

`Route4MeManagerV5.GetDriverReviewSettingsByTrackingNumber` uses the [published GET request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/DriverRating/DriverReviewSettings/get_driver_review_settings.sh). It sends the tracking number with the manager's API key and returns the complete response, including the `data` object.

```csharp
var settings = route4MeV5.GetDriverReviewSettingsByTrackingNumber(trackingNumber, out var error);
if (error == null && settings?["data"] != null)
    Console.WriteLine("Driver review settings were returned.");
```

### List driver reviews with complete pagination

`Route4MeManagerV5.ListDriverReviews` sends the [published GET](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/DriverRating/get_drivers_review_list.sh) to `/modules/api/v5.0/driver-reviews` and returns the full `JObject`, including `data`, `simple_pagination`, `total` and additional fields:

```csharp
var reviews = route4MeV5.ListDriverReviews(new Route4MeSDK.QueryTypes.V5.DriverReviewListOptions
{
    Page = 1, PerPage = 10, Start = "2026-12-01", End = "2026-12-03"
}, out var error);
if (error == null && reviews?["data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Review rows returned: {rows.Count}");
```

The four optional controls are `page`, `per_page`, `start` and `end`. Null options or properties omit them; supplied numeric values and empty date strings are sent unchanged for API validation. The method reads one response without following pagination links. Numeric, string and null pagination values are retained as supplied, and date-like strings remain strings. JSON null or an empty response returns null without an error; HTTP or parsing failures return null and populate `error`. The existing `GetDriverReviewList` method, its typed models and its query behavior remain unchanged.

### Read driver review settings for the authenticated member

`Route4MeManagerV5.GetDriverReviewSettingsByMember` sends the [published GET request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/DriverRating/DriverReviewSettings/get_driver_review_settings_bymember.sh). The API key identifies the account member; the method takes no member ID and sends no request body.

```csharp
var settings = route4MeV5.GetDriverReviewSettingsByMember(out var error);
if (error == null && settings != null)
{
    Console.WriteLine((string)settings["question"]);
    Console.WriteLine((string)settings["logo_path"]);
}
```

The returned `JObject` preserves the complete [bare settings response](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/DriverRating/DriverReviewSettings/get_driver_review_settings_bymember_RESPONSE.json), including additional fields and date-like strings. Request failures or invalid JSON return `null` and set `error`; JSON `null` or an empty response returns `null` without an error.

### Update a driver review with JSON PATCH

`Route4MeManagerV5.PatchDriverReview` sends the [published PATCH request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/DriverRating/update_driver_review.sh) to `/modules/api/v5.0/driver-reviews/{rating_id}` with an `application/json` object. It changes an existing review; use an existing review from a test account:

```csharp
var changes = new Newtonsoft.Json.Linq.JObject { ["review"] = "Updated test review" };
var result = route4MeV5.PatchDriverReview(testReviewId, changes, out var error);
if (error == null && result != null)
    Console.WriteLine("A driver review response was returned.");
```

The [official schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/driver-reviews.json) defines the review ID as a string and describes `tracking_number`, `review` and `rating` without requiring individual fields. Supply the unescaped ID and a non-null JSON object; the API validates the fields. Supplied values, omitted fields and explicit nulls are preserved, and the caller's JSON is unchanged. The full response retains the bare review and additional fields; date-like strings remain strings. Empty or JSON-null responses return null without an error; failures return null and populate `error`. Existing `UpdateDriverReview` PUT/PATCH and `CreateDriverReview` behavior remains unchanged.

### Upload driver review settings as JSON

`Route4MeManagerV5.UploadDriverReviewSettings` sends the [published JSON POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/DriverRating/DriverReviewSettings/upload_driver_review_settings.sh) to `/modules/api/v5.0/driver-reviews/settings/upload`, with the manager's API key in the query. This updates account settings; use a test account when trying the example:

```csharp
var settings = new Newtonsoft.Json.Linq.JObject
{
    ["question"] = "How was your test delivery?",
    ["logo_background_color"] = "#FFFFFF"
};
var result = route4MeV5.UploadDriverReviewSettings(settings, out var error);
if (error == null && result != null)
    Console.WriteLine("Driver review settings response received.");
```

The [published payload](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/DriverRating/DriverReviewSettings/upload_driver_review_settings_data.json) demonstrates those two string fields. Supply a non-null object; the service validates its fields. The caller's JSON is unchanged, including supplied false, zero, null and nested values. The method sends JSON without adding fields or multipart file parts. The complete response retains `status`, `code`, `exit_code`, `messages` and additional fields without deriving success from them. Date-like strings remain strings. Empty or JSON-null responses return null without an error; HTTP or parsing failures return null and set `error`. The existing POST deadline remains five minutes.

### Replace a route schedule

`Route4MeManagerV5.ReplaceRouteSchedule` uses the [official replacement request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RecurringRoutes/replace_route_schedule.sh): `PUT /modules/api/v5.0/recurring-routes/route-schedules/replace/{routeId}`. This changes the route's schedule. Use a test account and its existing route, schedule, member and vehicle IDs when trying this example; choose appropriate dates and time zone for that account.

```csharp
var scheduleJson = new JObject
{
    ["enabled"] = true,
    ["mode"] = "daily",
    ["daily"] = new JObject { ["every"] = 2 },
    ["from"] = "2030-01-01",
    ["timestamp"] = 1893456000L
}.ToString(Newtonsoft.Json.Formatting.None);
var replacement = new JObject
{
    ["schedule_uid"] = scheduleUid,
    ["member_id"] = memberId,
    ["vehicle_id"] = vehicleId,
    ["name"] = "Test route schedule",
    ["schedule_blacklist"] = new JArray(),
    ["schedule"] = scheduleJson,
    ["timezone"] = "America/New_York",
    ["advance_interval"] = 86400,
    ["advance_schedule_interval_days"] = 1
};
var result = route4Me.ReplaceRouteSchedule(routeId, replacement, out var error);
if (error == null && result != null)
    Console.WriteLine("Route schedule replacement response received.");
```

The example sends `schedule` as a JSON string, matching the published cURL and PHP request. The method preserves the supplied fields, including explicit null, false and zero, without changing the caller's object; the service validates the replacement contents. The full `JObject` response retains the `data` array, nested schedule and additional fields, with date-like strings kept as strings. Blank or dot-segment route IDs and a null payload fail before transport. Empty or JSON-null responses return null without an error; request and parsing failures return null and set `error`.

### Read copies of a scheduled route

`Route4MeManagerV5.GetRouteScheduleCopies` retrieves routes already copied from a scheduled route using `POST /modules/api/v5.0/recurring-routes/scheduled-routes/get-copies`. The [current official cURL body](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RecurringRoutes/get_scheduled_routes_copies_data.json) and [published request model](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/QueryTypes/V5/Schedules/GetRouteScheduleCopiesRequest.cs) use `route_id`, `schedule_id` and `route_date`:

```csharp
var copies = route4MeV5.GetRouteScheduleCopies(routeId, scheduleId, "2030-01-01", out var error);
if (error == null && copies != null)
    Console.WriteLine("Scheduled route copies response received.");
```

Supply existing IDs from your account and a route date as `YYYY-MM-DD`. Values are sent unchanged in the JSON body; null fields are omitted, while empty strings remain for server validation. The manager's API key is sent in the query. This read does not create copies or alter a schedule.

The returned `JObject` retains the [published response](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Schedules/RouteScheduleCopiesResponse.cs): `parent_route_id` and `scheduled_routes` rows containing `schedule_uid`, `child_route_id` and `route_date`, plus any additional fields. Empty arrays, nulls and date strings keep their meanings. Empty or JSON-null responses return null; request and parsing failures set `error`.

### Read scheduled route copies by schedule UID

`Route4MeManagerV5.GetScheduledRouteCopiesByUid` sends `POST /modules/api/v5.0/recurring-routes/scheduled-routes/get-copies` with the manager's API key in the query and the three provided strings as JSON `route_id`, `schedule_uid` and `route_date`. For HTTP 200, 201, 202 or 204 it returns the original body bytes, including an empty array for an empty body. [PHP request](https://github.com/route4me/route4me-php-sdk/blob/cae844c1b64852447acc6c50fe08b0c09ab909b6/src/Route4Me/V5/RecurringRoutes/Schedules.php#L450) and [Go response handling](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/routing/scheduled_route_copies_uid.go#L1)

```csharp
var body = route4MeV5.GetScheduledRouteCopiesByUid(routeId, scheduleUid, "2030-01-01", out var error);
```

### List one page of notes for a route destination

`Route4MeManagerV5.GetNotesByDestination` sends the [published bodyless GET](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Notes/get_notes_by_destination.sh) to `/modules/api/v5.0/notes/destination/{route_destination_id}`:

```csharp
var page = route4MeV5.GetNotesByDestination(destinationId, 1, 100, out var error);
if (error == null && page?["data"] is Newtonsoft.Json.Linq.JArray notes)
    Console.WriteLine($"Notes returned: {notes.Count}");
```

Supply the unescaped destination ID as a string. The [published SDK method](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/Managers/NotesManagerV5.cs#L488) supports numeric and hexadecimal IDs; this method preserves the supplied string and encodes it as one path segment. Null, blank and dot-segment IDs are rejected. Optional `page` and `perPage` values must be at least one; pass null to leave either unset. The method requests one page and does not follow pagination automatically.

The complete `JObject` retains `data`, `total`, `current_page`, `last_page`, `per_page` and additional fields. Date-like strings remain strings, and nulls retain their meaning. Empty or JSON-null responses return null without an error; request or parsing failures return null and populate `error`. Existing route-level listing and single-note lookup remain available separately.
\n### Create and update proof-of-delivery workflows

These operations change workflow configuration. Use a test account and test workflow when trying these examples. `CreatePodWorkflow` sends the [published JSON POST](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/PodWorkflows/create_pod_workflow.sh) to `/modules/api/v5.0/workflows`:

```csharp
var workflow = new Newtonsoft.Json.Linq.JObject
{
    ["workflow_id"] = testWorkflowId,
    ["is_enabled"] = false,
    ["is_default"] = false,
    ["title"] = "Test delivery workflow",
    ["done_actions"] = new Newtonsoft.Json.Linq.JArray(),
    ["failed_actions"] = new Newtonsoft.Json.Linq.JArray()
};
var created = route4MeV5.CreatePodWorkflow(workflow, out var createError);
if (createError == null && created?["data"] is Newtonsoft.Json.Linq.JObject)
    Console.WriteLine("Workflow creation response received.");
```

For an existing test workflow, `UpdatePodWorkflow` sends the [published JSON PUT](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/PodWorkflows/update_pod_workflow.sh) to `/modules/api/v5.0/workflows/{workflow_guid}`. Pass the intended workflow object and its returned `workflow_guid`, which is distinct from the payload's `workflow_id`:

```csharp
var updated = route4MeV5.UpdatePodWorkflow(testWorkflowGuid, workflow, out var updateError);
if (updateError == null && updated?["data"] is Newtonsoft.Json.Linq.JObject)
    Console.WriteLine("Workflow update response received.");
```

Both methods preserve the supplied JSON fields, nested actions, explicit false values, nulls and omissions without modifying the caller's object. The API validates workflow fields; the SDK requires a non-null object. Update requires a nonempty, non-dot workflow GUID and encodes it as one path segment. Both return the complete [published `data` envelope](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/PodWorkflows/PodWorkflowResponse.cs), including additional fields. Date-like strings remain strings. Empty or JSON-null responses return null without inventing a success result; request or parsing failures populate the error output.

### List a page of proof-of-delivery workflows

`Route4MeManagerV5.GetPodWorkflows` makes one bodyless GET to `/modules/api/v5.0/workflows`, matching the [official list example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/PodWorkflows/list_pod_workflows.sh):

```csharp
var options = new Route4MeSDK.QueryTypes.V5.PodWorkflowListOptions
{
    PerPage = 10,
    SearchQuery = "Example delivery",
    OrderBy = new[] { new[] { "title", "asc" } }
};
var page = route4MeV5.GetPodWorkflows(options, out var error);
if (error == null && page?["data"] is Newtonsoft.Json.Linq.JArray workflows)
    Console.WriteLine($"Workflows returned: {workflows.Count}");
```

The optional query fields are `per_page`, `cursor`, `search_query` and indexed `order_by` field/direction pairs, as published by the [PHP list method](https://github.com/route4me/route4me-php-sdk/blob/cae844c1b64852447acc6c50fe08b0c09ab909b6/src/Route4Me/V5/PodWorkflows/PodWorkflows.php#L65) and [Node request](https://github.com/route4me/route4me-nodejs-sdk/blob/16eea06670dda25fd48e630a18daf045b59c3d93/src/resources/proof-of-delivery-workflow.js#L82). Pass null options to omit them and use server defaults. Explicit empty cursor/search values and supplied integer page sizes remain intact; sorting pairs preserve their order.

The full `JObject` retains `data`, `next_page_cursor`, `total_items_count`, nested actions and additional fields. Date-like strings remain strings. To request another page, explicitly pass the returned cursor as `Cursor`; this method never fetches it automatically. Empty or JSON-null responses return null without an error; request or JSON failures populate `error`. This read does not change workflows.

### Delete a proof-of-delivery workflow

Use a workflow created in a test account for this example. `Route4MeManagerV5.DeletePodWorkflow` sends the [published bodyless DELETE](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/PodWorkflows/delete_pod_workflow.sh) to `/modules/api/v5.0/workflows/{workflow_guid}`. Supply the workflow's returned `workflow_guid`:

```csharp
var result = route4MeV5.DeletePodWorkflow(testWorkflowGuid, out var error);
if (error == null && result?["status"] != null)
    Console.WriteLine($"Deletion status from the API: {result["status"]}");
```

The returned object preserves all fields, including `status` when provided. Empty or JSON-null responses return null. Invalid input, HTTP failure and invalid JSON populate `error`.

### Read a proof-of-delivery workflow

`Route4MeManagerV5.GetPodWorkflow` sends the [published bodyless GET](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/PodWorkflows/get_pod_workflow.sh) to `/modules/api/v5.0/workflows/{workflow_guid}`. Supply the returned `workflow_guid`, which is distinct from the workflow's `workflow_id` field. The nonempty GUID is encoded as one path segment; dot segments are rejected.

```csharp
var workflow = route4MeV5.GetPodWorkflow(workflowGuid, out var error);
if (error == null && workflow?["data"] is Newtonsoft.Json.Linq.JObject data)
    Console.WriteLine($"Workflow fields returned: {data.Count}");
```

The full `JObject` retains the [`data` envelope](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/PodWorkflows/PodWorkflowResponse.cs), nested action arrays, nulls and additional fields. Date-like strings remain strings. JSON null or an empty response returns null without an error; request or JSON errors return null and populate `error`. This read does not change the workflow.

### Read a recurring schedule by UID

`Route4MeManagerV5.GetSchedule` sends the bodyless `GET /modules/api/v5.0/recurring-routes/schedules/{schedule_uid}` request shown by the [official cURL example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RecurringRoutes/get_schedule.sh). It uses the manager's API key and returns the complete JSON object, including the `data` array used by the [official schedule response model](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Schedules/ScheduleList.cs).

```csharp
var schedule = route4MeV5.GetSchedule(scheduleUid, out var error);
if (error == null && schedule != null)
    Console.WriteLine("Schedule response received.");
```

Set `scheduleUid` to an existing recurring schedule UID from your account. Nested schedule data, date strings, nulls and additional fields remain in their original JSON structure; the method does not unwrap or reinterpret the envelope. Empty or JSON-null responses return null. Invalid IDs, request failures and malformed JSON set `error`. This read does not create or update a schedule and does not change the legacy schedule-calendar method or sample runner defaults.

### List V5 address book groups

`Route4MeManagerV5.GetAddressBookGroups` reads the [V5 group listing](https://integrate.route4me.com/reference/list-groups), retaining its `results` envelope. Group metadata is typed, and `Filter` is a `Newtonsoft.Json.Linq.JObject` containing the complete nested rules, including additional fields and nullable values.

```csharp
var groups = route4MeV5.GetAddressBookGroups(out var error);
if (groups?.Results != null)
{
    foreach (var group in groups.Results)
        Console.WriteLine($"{group.GroupName}: {group.Filter}");
}
```

### Filter contacts by address book group rules

`Route4MeManagerV5.GetAddressBookContactsByGroupRules` uses the [group-rule filter endpoint](https://integrate.route4me.com/reference/filter-and-list). It sends `Display` in the query and the rules, selected fields and other settings in JSON.

```csharp
var rules = Newtonsoft.Json.Linq.JObject.Parse(@"{
    'condition':'AND',
    'rules':[{'id':'address_1','field':'address_1','type':'string',
              'input':'text','operator':'contains','value':'Main Street'}],
    'valid':true
}");
var contacts = route4MeV5.GetAddressBookContactsByGroupRules(
    new Route4MeSDK.QueryTypes.V5.AddressBookGroupFilterRequest
    {
        Rules = rules,
        Display = "unrouted",
        Fields = new[] { "address_id", "address_alias" },
        Limit = 100
    }, out var error);
if (contacts?.Results != null)
    foreach (var contact in contacts.Results)
        Console.WriteLine(contact["address_alias"]);
```

`Rules` is required. Unset optional settings retain server defaults (`display=all`, `limit=10000`, `offset=0`). Nested null, false, zero and additional JSON values are preserved without changing the caller's objects. The result reuses `AddressBookContactsSearchResponse` for contact JSON rows, `Total` and `Fields`. Validation, HTTP, transport and JSON parsing failures return `null` and set `error`.

### Search address book contacts by body

`Route4MeManagerV5.GetAddressBookContactsByBody` sends JSON to the [all-address search endpoint](https://integrate.route4me.com/reference/search-addresses). It supports field selection, sorting and complete filter objects.

```csharp
var result = route4MeV5.GetAddressBookContactsByBody(new Route4MeSDK.QueryTypes.V5.AddressBookSearchRequest
{
    Query = "Main Street",
    Fields = new[] { "address_id", "address_alias" },
    Filter = new Newtonsoft.Json.Linq.JObject { ["is_assigned"] = false },
    OrderBy = new[] { new[] { "address_alias", "asc" } },
    Limit = 100,
    Offset = 0
}, out var error);
if (result?.Results != null)
    foreach (var contact in result.Results)
        Console.WriteLine(contact["address_alias"]);
```

Unset properties are omitted; a null request sends `{}` and retains server defaults, including the limit of 10000. Empty values and nested null/false/zero filter values are retained without changing the caller's object. Results contain contact JSON rows, `Total` and `Fields`; this endpoint does not return page metadata. HTTP, transport and JSON parsing failures return `null` and set `error`.

### Update address book contacts by IDs

`Route4MeManagerV5.UpdateAddressBookContactsByIds` uses the [batch-update endpoint](https://integrate.route4me.com/reference/update-addresses). It sends `address_ids` and the changed fields together in one flat JSON object.

```csharp
var changes = new Newtonsoft.Json.Linq.JObject
{
    ["address_alias"] = "West depot",
    ["eligible_pickup"] = false,
    ["service_time"] = 0,
    ["customer_id"] = Newtonsoft.Json.Linq.JValue.CreateNull()
};
var updated = route4MeV5.UpdateAddressBookContactsByIds(
    new long[] { 87640564, 87640565 }, changes, out var error);
if (updated?.Results != null)
    foreach (var contact in updated.Results)
        Console.WriteLine(contact["address_id"]);
```

Replace the IDs with contacts you intend to update. The ID argument determines the targets, including when `changes` contains an `address_ids` property. Caller objects are not changed; explicit false, zero, empty and JSON null values are retained. Omitted change fields remain omitted, and a null `changes` object sends only the IDs for server validation. The response contains contact JSON rows in `Results`, without search or page metadata. Validation, HTTP, transport and JSON parsing failures return `null` and set `error`.

### List address book location types

`Route4MeManagerV5.GetLocationTypes` retrieves the server-selected page of unfiltered location types from the [documented collection endpoint](https://integrate.route4me.com/reference/list-location-types).

```csharp
var page = route4MeV5.GetLocationTypes(out var error);
if (page?.Data != null)
{
    foreach (var locationType in page.Data)
        if (locationType != null) Console.WriteLine(locationType.Name);
    Console.WriteLine($"Page {page.Meta?.CurrentPage}; total {page.Meta?.Total}");
}
```

The method sends `GET /modules/api/v5.0/address-book/locations/types` with no body or pagination/filter arguments. `LocationTypeCollection` retains the `data`, `meta` and `links` response fields; page links are returned without being followed. The server chooses the default page and page size. Use the overload below to choose a page or supply filters.

### Filter or page through V5 address book location types

The `GetLocationTypes` overload accepts the [published JSON body options](https://integrate.route4me.com/reference/list-location-types) for `GET /modules/api/v5.0/address-book/locations/types`:

```csharp
var options = new Newtonsoft.Json.Linq.JObject
{
    ["filters"] = new Newtonsoft.Json.Linq.JObject
    {
        ["only_custom_types"] = true,
        ["is_child_type"] = false
    },
    ["page"] = 1,
    ["per_page"] = 25
};
var result = route4MeV5.GetLocationTypes(options, out var error);
if (error == null && result?["data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Location types returned: {rows.Count}");
```

Optional filters include `is_parent_type`, `is_child_type`, `only_custom_types` and `search_query`. The SDK sends the supplied options as written, including explicit false or null values. Null options send an empty JSON object. The complete response contains `data`, `meta` and `links` when returned. It makes one request for the requested page. This overload requires an HTTP handler that accepts GET request content. The default HttpClientHandler on .NET Framework rejects GET bodies. The bodyless GetLocationTypes method is available on that runtime.

### List V5 address book locations

`Route4MeManagerV5.ListAddressBookLocations` sends filters, field selection, ordering, grouping and pagination as JSON. Use the `Items` array to read the fields returned for each location. `TotalItemsCount` covers all matching items. [API reference](https://integrate.route4me.com/reference/list-locations).

```csharp
var locations = route4MeV5.ListAddressBookLocations(new Route4MeSDK.QueryTypes.V5.AddressBookLocationListRequest
{
    Page = 1,
    PerPage = 25,
    SelectedFields = new[] { "address_id", "address_1" }
}, out var error);
if (locations?.Items != null)
    foreach (var location in locations.Items)
        Console.WriteLine(location["address_1"]);
```

### Send a GPS position with the legacy POST request

Supply a position for the route and device you intend to update. The SDK sends the fields in the query and returns the complete response text, including any API status and transaction ID. The Node.js request supplies the JSON response format using `frm=JSON`. [Published cURL request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Tracking/set_gps_position.sh) · [Node.js SDK contract](https://github.com/route4me/route4me-nodejs-sdk/blob/c36b7e77a67168ad5d75a146567631833bcef875/src/resources/tracking.js)

```csharp
var position = new Route4MeSDK.QueryTypes.RouteTrackingParameters
{
    MemberId = testMemberId,
    RouteId = testRouteId,
    Course = 90,
    Speed = 0,
    Latitude = 40.5,
    Longitude = -73.5,
    DeviceType = "iphone",
    DeviceGuid = testDeviceGuid
};
var responseText = route4Me.CreateRouteTracking(position, out var error);
```

### Download device location history

Use `GetDeviceLocationHistoryRaw` to retrieve the response text in any [documented history format](https://github.com/route4me/route4me-json-schemas/blob/e050bf4101aa27336a69f1fcf2c259b69ece9d36/TrackingHistory_request.dtd): `json`, `xml`, `csv`, or `txt`.

```csharp
var parameters = new Route4MeSDK.QueryTypes.GPSParameters
{
    RouteId = routeId,
    Format = "csv",
    TimePeriod = "custom",
    StartDate = startUnixSeconds,
    EndDate = endUnixSeconds
};
string history = route4Me.GetDeviceLocationHistoryRaw(parameters, out string error);
```

The result preserves the response text, including whitespace and line endings. An empty response is an empty string; an HTTP or transport failure returns `null` and sets `error`. Omitting `Format` leaves the API's default in effect. For a typed JSON response, continue using `GetDeviceLocationHistory` with `Format = "json"`.

`GetRouteTrackingHistory` follows the published Node.js SDK request to `/get_device_location.php`. Supply a route ID and a named period such as `30days`. Date arguments apply to `custom`, which requires both values as integer seconds since `1970-01-01T00:00:00Z`. The method returns the complete response text. [Published route history request](https://github.com/route4me/route4me-nodejs-sdk/blob/16eea06670dda25fd48e630a18daf045b59c3d93/src/resources/tracking.js#L87)

```csharp
string history = route4Me.GetRouteTrackingHistory(routeId, "30days", out var error);
```

### Read legacy order updates

`Route4MeManager.GetOrdersUpdates` sends a bodyless `GET /api.v4/orders/changes.php` with the manager's API key and `last_known_ts`, as shown in the [official cURL request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Orders/get_orders_updates.sh).

```csharp
long lastKnownTimestamp = 1767225600; // Replace with the last known Unix timestamp in seconds.
var updates = route4Me.GetOrdersUpdates(lastKnownTimestamp, out var error);
if (string.IsNullOrEmpty(error) && updates?["data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Order updates returned: {rows.Count}");
```

The full response is retained, including the [published `data` rows](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/OrdersUpdatesResponse.cs) with `order_id`, `updated_timestamp` and `EXT_FIELD_custom_data`. String timestamps stay strings, and additional or nested custom data is preserved. The 64-bit input is formatted independently of culture and sent without local range restrictions; the API validates it. Request and parsing failures return null with an error. An empty response or JSON null returns null with an empty error string.

### List vehicles from the legacy telematics gateway

`Route4MeManager.ListTelematicsGatewayVehicles` reads the vehicle inventory with `GET https://production-api-telematics.route4me.com/api/info/vehicles`, following the [official request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Telematics/Windows/get_telematics_vehicles.bat). Supply the gateway token from your secure application configuration. The request sends only `api_token`, with no body or additional query options.

```csharp
var vehicles = route4Me.ListTelematicsGatewayVehicles(apiToken, out var error);
if (string.IsNullOrEmpty(error) && vehicles != null)
    Console.WriteLine($"Gateway vehicle rows returned: {vehicles.Length}");
else
    Console.WriteLine("Gateway vehicle inventory was not returned.");
```

The complete `JObject[]` retains the [published vehicle rows](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Telematics/Windows/get_telematics_vehicles_RESPONSE.json), including identifiers, aliases, coordinates, nullable attributes, timestamps and additional fields. Numeric and string values retain their JSON types. Empty arrays stay empty; empty or JSON-null responses return null with an empty error string. Failures return null and a description that excludes credentials, request URLs and response bodies. The example prints only the returned row count.

This inventory read is separate from connection-specific vehicle locations, single-vehicle lookup and the production V5 vehicle APIs. Existing gateway methods, timeout settings and normal HTTPS validation remain unchanged.

### Run the legacy activity feed examples

The `Route4MeSDKTest` console project includes `GetActivityFeed` and `GetAnalytics` examples under `Examples/Activities`. Both SDK methods retrieve activity entries from `GET /api.v4/activity_feed.php`; `GetAnalytics` uses the same response type. The existing `GetActivities` example uses `/api/get_activities.php`.

Configure the runner's existing `actualApiKey` setting in `Route4MeSDKTest/appsettings.json`. In `Route4MeSDKTest/Program.cs`, replace `executeOption` and `executeParams` with either pair below:

```csharp
string executeOption = nameof(Route4MeExamples.GetActivityFeed);
object[] executeParams = null;
```

```csharp
string executeOption = nameof(Route4MeExamples.GetAnalytics);
object[] executeParams = {
    DateTimeOffset.UtcNow.AddDays(-7).ToUnixTimeSeconds(),
    DateTimeOffset.UtcNow.ToUnixTimeSeconds()
};
```

From the `Route4MeSDKTest` directory, run `dotnet run --project Route4MeSDKTest.csproj` so the runner can read its settings file. Each example requests up to ten entries, then prints their IDs or the SDK error. The analytics example filters by Unix epoch seconds. Change `Limit` and `Offset` in the selected example to request another page.

### Retrieve an address book location type

`Route4MeManagerV5.GetLocationTypeById` retrieves the [documented location type resource](https://integrate.route4me.com/reference/get-location-type) with `GET /modules/api/v5.0/address-book/locations/types/{location_type_id}`.

```csharp
var locationType = route4MeV5.GetLocationTypeById("0123456789ABCDEF0123456789ABCDEF", out var error);
if (locationType != null)
    Console.WriteLine($"{locationType.Name}: {locationType.Description}");
```

Replace the sample ID with the 32-character hexadecimal ID of an existing location type. The method returns the existing `LocationTypeResponse` model, including parent/child flags and root member ID. Invalid IDs are rejected before sending a request; request and parsing failures return `null` and set `error`.

### Update an address book location type

`Route4MeManagerV5.UpdateLocationType` sends the [documented update request](https://integrate.route4me.com/reference/update-location-type), `PUT /modules/api/v5.0/address-book/locations/types/{location_type_id}`.

```csharp
var locationType = route4MeV5.UpdateLocationType("0123456789ABCDEF0123456789ABCDEF",
    new Route4MeSDK.QueryTypes.V5.LocationTypeCreateRequest
    {
        Name = "Warehouse",
        Description = "Dispatch location",
        IsParentType = true,
        IsChildType = false
    }, out var error);
if (locationType != null)
    Console.WriteLine(locationType.Name);
```

Replace the sample ID with the 32-character hexadecimal ID of the location type you intend to update. Creation and update accept the same request fields, so both use `LocationTypeCreateRequest`: supply the required name (up to 128 characters) and both flags. Both `true` and `false` are sent. A null description omits the field; an empty description is sent as an empty string (maximum length 255). The existing `LocationTypeResponse` is returned, and validation, request or parsing failures set `error`.

### Delete an address book location type

`Route4MeManagerV5.DeleteLocationType` uses the [documented deletion endpoint](https://integrate.route4me.com/reference/delete-location-type): `DELETE /modules/api/v5.0/address-book/locations/types/{location_type_id}` with an empty request body.

```csharp
var result = route4MeV5.DeleteLocationType("0123456789ABCDEF0123456789ABCDEF", out var error);
if (result != null)
    Console.WriteLine($"Deletion status: {result.status}");
```

Replace the sample ID with a location type you intend to delete. The method requires a 32-character hexadecimal ID and preserves the API's true or false `status`. Invalid IDs and request/parsing failures return `null` and set `error`.

### Update orders selected by filters

`BatchUpdateOrdersByFilters` sends JSON with `PUT /modules/api/v5.0/orders-platform/batch-update/filter`, matching the [official cURL request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Orders/batch_update_orders_by_filter.sh). The published [request model](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/Orders/BatchUpdateFilterOrderRequest.cs) supports `data`, `search` and `filters`.

Use an order intended for modification in a test account:

```csharp
var request = new Newtonsoft.Json.Linq.JObject
{
    ["data"] = new Newtonsoft.Json.Linq.JObject { ["address_alias"] = "Test order update" },
    ["filters"] = new Newtonsoft.Json.Linq.JObject
    {
        ["order_ids"] = new Newtonsoft.Json.Linq.JArray(testOrderId)
    }
};
var response = route4MeV5.BatchUpdateOrdersByFilters(request, out var error);
if (error == null && response != null)
    Console.WriteLine("Order update response received; inspect its status before continuing.");
```

The method sends exactly the supplied JSON without modifying it, preserving omitted fields, explicit nulls, false, zero, arrays and nested filter values. The API validates the selection and update; omitted or empty filters do not carry a client-side promise about which orders are selected. Responses retain all fields: the [.NET response model](https://github.com/route4me/route4me-net-core/blob/084c583ffa66cc7d9266db81384e578a73caaf8a/route4me-csharp-sdk/Route4MeSDKLibrary/DataTypes/V5/AsyncStatusResponse.cs) exposes `status` and `async`, while the [PHP method](https://github.com/route4me/route4me-php-sdk/blob/cae844c1b64852447acc6c50fe08b0c09ab909b6/src/Route4Me/V5/Orders/Orders.php#L309) reads `success`. These fields remain distinct; receiving a response does not imply completion. Date strings stay strings. An empty response or JSON null returns null without an error; input, request and parsing failures return null and set `error`. Existing order methods retain their behavior.

### List order groups by scheduled date and status

`GetOrderGroups` sends the V5 order-aggregation lookup. Provide two dates in `YYYY-MM-DD` format and the status IDs to include. The returned JSON object retains `data.items` and any pagination metadata the API includes. [Published lookup example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Orders/get_order_groups.sh)

```csharp
var request = new Newtonsoft.Json.Linq.JObject
{
    ["filters"] = new Newtonsoft.Json.Linq.JObject
    {
        ["scheduled_for_range"] = new Newtonsoft.Json.Linq.JArray(startDate, endDate),
        ["statuses"] = new Newtonsoft.Json.Linq.JArray(orderStatusId)
    }
};
var groups = route4MeV5.GetOrderGroups(request, out var error);
```

### Assign an optimization profile to an order group

Pass the IDs of an existing test order group and optimization profile. The SDK sends those two IDs as JSON and returns the complete response text. Parse the text as JSON when the API supplies JSON. [Published cURL request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Orders/assign_optimization_profile.sh) · [Python SDK contract](https://github.com/route4me/route4me-python-sdk/blob/200aa4a649907a4799d42239f7c25a1d2e0c784a/route4me/orders_group.py)

```csharp
var responseText = route4MeV5.AssignOptimizationProfileToOrderGroup(
    testOrderGroupId, testOptimizationProfileId, out var error);
if (error == null && responseText != null)
    Console.WriteLine($"The API returned {responseText.Length} characters.");
```

### Read archived V5 orders

`GetArchivedOrders` reads a page from the archive using `POST /modules/api/v5.0/orders/archive`. It does not change an order's archived state. The [current API reference](https://integrate.route4me.com/reference/list-archive-orders) and [official request example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Orders/get_archived_orders.sh) document this listing operation.

```csharp
var page = route4MeV5.GetArchivedOrders(new Route4MeSDK.QueryTypes.V5.ArchivedOrdersOptions
{
    PerPage = 10,
    DayAdded = new[] { "2026-01-01", "2026-01-02" }
}, out var error);
if (error == null && page != null)
    Console.WriteLine($"Archived orders returned: {page.Items?.Length ?? 0}");
```

Set `Cursor` to a previous response's `NextPageCursor` to request another page. Null options send `{}`; unset controls are omitted, while explicit empty strings, empty date arrays and numeric zero are preserved for API validation. `DayAdded` becomes `filters.day_added`. Each `Items` row retains all JSON fields, including nested custom data, integer timestamps and additional properties. Date strings stay strings. JSON null or an empty response returns null without an error; request or parsing failures return null and set `error`.

### Read V5 order history

`Route4MeManagerV5.GetOrderHistory` sends the [documented V5 GET request](https://integrate.route4me.com/reference/get-order-history) with optional `order_id`, `order_uuid` and `tracking_number` query parameters:

```csharp
var history = route4MeV5.GetOrderHistory(new Route4MeSDK.QueryTypes.V5.OrderHistoryOptions
{
    TrackingNumber = orderTrackingNumber
}, out var error);
if (error == null && history?["order_barcode"]?.Type == Newtonsoft.Json.Linq.JTokenType.String)
    Console.WriteLine((string)history["order_barcode"]);
```

`OrderId` is a nullable 64-bit integer, `OrderUuid` is a 32-character hexadecimal string, and `TrackingNumber` is a string. Null values are omitted; the API validates supplied identifiers and their combination. The returned `JObject` retains the full `order_barcode` and `results` response, nested differences and order snapshots, additional fields, and date-like strings. HTTP, transport and parsing failures return `null` and set `error`; JSON `null` or an empty response returns `null` without an error.

### Read V5 order custom fields

`Route4MeManagerV5.GetOrderCustomUserFields` returns the field definitions in the V5 `data` envelope. Each row includes the API's names, labels, type, and type information. [Published schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/order-custom-user-fields.json).

```csharp
var fields = route4MeV5.GetOrderCustomUserFields(out var error);
if (fields?.Data != null)
    foreach (var field in fields.Data)
        Console.WriteLine(field["order_custom_field_label"]);
```

### Update an orders-platform custom user field

`UpdateOrdersPlatformCustomUserField` sends a JSON object with `PUT /modules/api/v5.0/orders-platform/order-custom-user-fields/{uuid}`. The available changes include the label, type and type metadata. Use the UUID returned when listing or creating the orders-platform field. [Published SDK operation](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/orders/platform_custom_fields.go#L49-L78)

```csharp
var changes = new Newtonsoft.Json.Linq.JObject { ["order_custom_field_label"] = "Delivery choice" };
var response = route4MeV5.UpdateOrdersPlatformCustomUserField(fieldUuid, changes, out var error);
var field = response?["data"] ?? response?["Data"];
if (error == null && field?["order_custom_field_label"] is Newtonsoft.Json.Linq.JValue label)
    Console.WriteLine(label);
```

The SDK sends the supplied fields and returns the complete response object. JSON null or an empty response returns null. Request or parsing failures populate `error`.

### Retrieve the V5 activity feed

`Route4MeManagerV5.GetActivityFeed` uses the [published V5 activity-feed contract](https://github.com/route4me/route4me-json-schemas/blob/e050bf4101aa27336a69f1fcf2c259b69ece9d36/API5/activity-feed.json) at `https://wh.route4me.com/modules/api/v5.0/activity/feed`.

```csharp
var manager = new Route4MeSDK.Route4MeManagerV5(apiKey);
var page = manager.GetActivityFeed(new Route4MeSDK.QueryTypes.V5.ActivityFeedParameters
{
    Query = "delivered",
    Team = false,
    Limit = 30,
    Offset = 0
}, out var error);
if (page?.Results != null)
{
    Console.WriteLine($"Total matching activities: {page.Total}");
    foreach (var activity in page.Results)
        Console.WriteLine(activity["activity_message"]);
}
```

All filters are optional. `Team = null` omits the filter; explicit `false` and `true` are sent unchanged. Numeric filters use decimals to accommodate the contract's `number` types and are formatted independently of the caller's culture. Results retain each activity as a `Newtonsoft.Json.Linq.JObject`, including numeric IDs, nullable destination/note IDs, nested member information and additional fields. HTTP, transport and JSON parsing failures return `null` and set `error`.

### Update a route's schedule assignment

`Route4MeManagerV5.UpdateRouteSchedule` uses the [published PUT request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RouteSchedules/update_route_schedule.sh) at `/modules/api/v5.0/recurring-routes/route-schedules/{routeId}`. Choose an existing route assignment and schedule UID in your test account that you intend to change:

```csharp
var changes = new Newtonsoft.Json.Linq.JObject
{
    ["schedule_uid"] = scheduleUidInTestAccount
};
var result = route4MeV5.UpdateRouteSchedule(routeIdInTestAccount, changes, out var error);
if (error == null && result != null)
    Console.WriteLine("Route schedule update response received.");
```

The [update contract](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/recurring-routes.json) has optional `schedule_uid` (string), `member_id` (integer) and `vehicle_id` (string) fields. Supply only the fields you intend to send; the server validates their values and determines the effect of omission or explicit null. The method clones the supplied `JObject`, preserving zero and null values. It returns the complete JSON object, including the `data` array and additional fields, without unwrapping a row or inferring success. Empty or JSON-null responses return null; invalid IDs, a null payload, request failures and parsing errors set `error`. This changes the route's assignment through the update endpoint, not the separate schedule replacement or schedule-definition endpoints.

### List a page of V5 customers

`Route4MeManagerV5.ListCustomers` sends the documented page controls as JSON to [POST /modules/api/v5.0/customers/list](https://integrate.route4me.com/reference/list-customers).

```csharp
var customers = route4MeV5.ListCustomers(
    new Route4MeSDK.QueryTypes.V5.CustomerListParameters { Page = 1, PerPage = 25 },
    out var error);
if (error == null && customers?.Items != null)
    foreach (var customer in customers.Items)
        if (customer != null)
            Console.WriteLine($"{customer["customer_id"]}: {customer["name"]}");
```

`Page` starts at 1 and `PerPage` accepts 1 through 500. Unset controls are omitted; a null request sends `{}` and leaves defaults to the service. This method retrieves one page and exposes only those two request controls.

`Items` retains complete customer JSON rows, including contacts, addresses, contracts, additional fields and date-like strings. Numeric customer statuses retain their original values. Empty arrays, missing or null `items`, and null rows retain their meanings. Invalid page controls or request/parsing failures return `null` and set `error`; an empty response or JSON `null` returns `null` without an error.

### Export a member's tracking history as JSON

`Route4MeManagerV5.ExportMemberTrackingHistory` follows the [published member export request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/TrackingHistory/get_member_tracking_history.bat): bodyless `GET /modules/api/v5.0/tracking-history/export` with the manager's API key, `format=json` and an integer `member_id`.

```csharp
var history = route4MeV5.ExportMemberTrackingHistory(memberId, out var error);
if (error == null && history?["data"] is Newtonsoft.Json.Linq.JArray rows)
    Console.WriteLine($"Tracking rows returned: {rows.Count}");
```

The complete `JObject` preserves the published `data` array, string coordinates, 64-bit IDs and timestamps, and additional fields. Date-like strings remain strings. The member ID is formatted independently of culture and left to the service to validate. Optional export filters remain at service defaults. Empty or JSON-null responses return null without an error; request and parsing failures return null and set `error`. The example prints only the row count.

### Read V5 device tracking history for a vehicle

`Route4MeManagerV5.GetDeviceTrackingHistory` sends a bodyless GET to `/modules/api/v5.0/gps` with the manager's API key, `format=json` and the exact vehicle ID. It returns the response bytes without assuming a history schema. An HTTP error also sets a fixed status error. [Published request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/TrackingHistory/get_device_tracking_history.bat) and [Go SDK contract](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/tracking/history_export.go)

```csharp
var historyBytes = route4MeV5.GetDeviceTrackingHistory(testVehicleId, out var historyError);
if (historyError == null && historyBytes != null)
    Console.WriteLine($"Device history bytes returned: {historyBytes.Length}");
```

### Run the V5 vehicle order example

`ExecuteVehicleOrder` starts the associated route. Run this example with a test account, a test vehicle and the location to send for that vehicle.

In `Route4MeSDKTest/Program.cs`, set the example selection and parameters.

```csharp
string executeOption = nameof(Route4MeExamples.ExecuteVehicleOrder);
object[] executeParams = { "YOUR_TEST_VEHICLE_ID", 37.25, -122.5 };
```

The example sends the vehicle ID, latitude and longitude to the [published V5 vehicle execution endpoint](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Vehicles/execute_vehicle_order.sh).

### Update a legacy vehicle with explicit JSON fields

`Route4MeManager.UpdateLegacyVehicleJson` sends the supplied fields to `PUT https://wh.route4me.com/modules/api/vehicles/{id}` with the manager's API key in the query. The caller's JSON property names, types and explicit false, zero and null values are preserved. The service validates which fields and representations it accepts. [Published update request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Vehicles/update_vehicle.sh) and [sample response](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Vehicles/update_vehicle_RESPONSE.json)

```csharp
var change = new Newtonsoft.Json.Linq.JObject { ["vehicle_alias"] = testVehicleAlias };
var receipt = route4Me.UpdateLegacyVehicleJson(testVehicleId, change, out var error);
```

The result is the complete JSON object. An empty or JSON-null response returns null. Request and parsing failures set a fixed error message.

### Read a V5 vehicle track by date

`GetVehicleTrackByDate` sends `GET /modules/api/v5.0/vehicles/{id}/track` using a numeric ID. Supply either calendar date to send the corresponding `start` or `end` query value as `yyyy-MM-dd`. It retains the full track response, including coordinate strings, fractional speed and altitude, and additional fields. [Vehicle track reference](https://integrate.route4me.com/reference/get-vehicle-track).

To run the count-only example in the existing console runner, select it in `Program.cs`:

```csharp
string executeOption = nameof(Route4MeExamples.GetVehicleTrackByDateRange);
object[] executeParams = { 0L, new DateTime(2026, 11, 28), new DateTime(2026, 11, 30) };
```

Replace `0L` with a numeric ID from your test account and use dates with track data. The example prints the number of returned points.

### Run the vehicle license-plate lookup example

`Route4MeManagerV5.GetVehicleByLicensePlate` uses the [published V5 lookup](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/Vehicles/get_vehicle_by_license_plate.bat), `GET /modules/api/v5.0/vehicles/license` with `vehicle_license_plate`. The [official vehicle schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/vehicles.json) returns a bare vehicle; the SDK also accepts the existing `data.vehicle` envelope. Both shapes populate the unchanged `VehicleResponse.Data.Vehicle` model using the SDK's DataContract serializer. The existing model exposes its reduced vehicle fields; additional server fields, including `profile`, are not added to that public model.

Configure the runner's existing `actualApiKey` setting in `Route4MeSDKTest/appsettings.json`. Replace the placeholder below with a plate from your test account, then set these variables in `Route4MeSDKTest/Program.cs`:

```csharp
string executeOption = nameof(Route4MeExamples.GetVehicleByLicensePlate);
object[] executeParams = new object[] { "REPLACE_WITH_LICENSE_PLATE" };
```

Run `dotnet run --project Route4MeSDKTest.csproj` from `route4me-csharp-sdk/Route4MeSDKTest`, where the runner reads `appsettings.json`. The guarded example only reports whether a vehicle was returned. It does not print the plate, vehicle details or errors containing request values. Existing lookup validation, query controls and wrapped-response behavior remain unchanged.

### Synchronize a pending telematics vehicle

`SyncPendingTelematicsData` sends vehicle details as JSON with `POST /modules/api/v5.0/vehicles/sync/pending`. Supply the alias and the numeric gateway connection and vehicle IDs for the pending vehicle. [Published cURL request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Vehicles/sync_pending_telematics.sh)

```csharp
var vehicle = new Newtonsoft.Json.Linq.JObject
{
    ["vehicle_alias"] = pendingVehicleAlias,
    ["r4m_telematics_gateway_connection_id"] = gatewayConnectionId,
    ["r4m_telematics_gateway_vehicle_id"] = gatewayVehicleId
};
var result = route4MeV5.SyncPendingTelematicsData(vehicle, out var syncError);
if (syncError == null && result?["vehicle_id"] is Newtonsoft.Json.Linq.JValue vehicleId)
    Console.WriteLine(vehicleId);
```

The optional external vehicle ID uses `external_telematics_vehicle_id` in the schema and `external_telematics_vehicle_ids` in the cURL sample. The SDK sends the supplied spelling. It returns the complete vehicle response and reports input, request and JSON parsing failures in `syncError`. [Vehicle API schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/vehicles.json)

### Run the latest vehicle locations example

The example in `Route4MeSDKTest/Examples/API5/Vehicles/GetVehicleLocations.cs` calls `Route4MeManagerV5.GetVehicleLocations` and prints each vehicle's ID, coordinates and activity timestamp in Unix seconds. It handles an empty response and reports request errors.

Set `actualApiKey` in the example project's local `appsettings.json`, then select the method in `Route4MeSDKTest/Program.cs`:

```csharp
string executeOption = nameof(Route4MeExamples.GetVehicleLocations);
object[] executeParams = { new[] { "FIRST_VEHICLE_ID", "SECOND_VEHICLE_ID" } };
```

Replace the placeholders with existing 32-character hexadecimal vehicle IDs from your account; one ID is also supported. The [current vehicle-location request](https://integrate.route4me.com/reference/get-latest-vehicle-locations) uses repeated `vehicle_ids` query keys. The example adds each ID to `ParametersCollection` so that each value is sent separately.

Run `dotnet run --project Route4MeSDKTest.csproj` from the `route4me-csharp-sdk/Route4MeSDKTest` directory, where the runner reads `appsettings.json`. This retrieves existing locations without creating or updating vehicles.

### Retrieve an optimization profile by ID

`Route4MeManagerV5.GetOptimizationProfileById` uses the [documented optimization-profile lookup](https://integrate.route4me.com/reference/get-optimization-profile) at `GET /modules/api/v5.0/optimization-profiles/{optimization_profile_id}`.

```csharp
var profile = route4MeV5.GetOptimizationProfileById("00000000-0000-0000-0000-000000000001", out var error);
if (profile != null)
    Console.WriteLine(profile.ToString());
```

Replace the sample ID with an existing profile ID, passed without URL escaping. The returned `JObject` retains the complete response: the documented bare resource or an existing `data` envelope, including nested settings and additional fields. Date-like strings remain strings. The method does not unwrap the response. Missing IDs, dot-segment IDs, request failures and invalid JSON return `null` and set `error`; a JSON `null` or empty response returns `null` without an error.

### Create an optimization profile

`Route4MeManagerV5.CreateOptimizationProfile` sends the [documented JSON POST](https://integrate.route4me.com/reference/create-optimization-profile.md) to `/modules/api/v5.0/optimization-profiles` with the manager's API key in the query. This creates configuration in the account; use a test account when trying the example.

```csharp
var profile = new Newtonsoft.Json.Linq.JObject
{
    ["profile_name"] = "Test delivery profile",
    ["is_default"] = false,
    ["ignore_time_windows"] = false,
    ["max_distance"] = 0,
    ["vehicle_id"] = Newtonsoft.Json.Linq.JValue.CreateNull()
};
var result = route4MeV5.CreateOptimizationProfile(profile, out var error);
if (error == null && result != null)
    Console.WriteLine("Optimization profile creation response received.");
```

A nonempty string `profile_name` is required. Supplied names and other settings are sent unchanged, including explicit false, zero, null and nested values; the service validates detailed settings. The caller's object is not modified. The complete `JObject` retains the current documented bare resource or an older `data` envelope without unwrapping it. Date-like strings remain strings. Empty or JSON-null responses return null without an error; validation, request and parsing failures return null and set `error`. The existing POST transport retains its five-minute timeout, and existing profile operations keep their behavior.

### Update an optimization profile

`Route4MeManagerV5.UpdateOptimizationProfile` sends the [documented profile write payload](https://integrate.route4me.com/reference/update-optimization-profile) to `PUT /modules/api/v5.0/optimization-profiles/{optimization_profile_id}`. Supply the existing profile ID and the required string `profile_name`:

```csharp
var profile = new Newtonsoft.Json.Linq.JObject
{
    ["profile_name"] = "Delivery profile",
    ["is_default"] = false,
    ["max_distance"] = 0,
    ["vehicle_id"] = Newtonsoft.Json.Linq.JValue.CreateNull()
};
var updated = route4MeV5.UpdateOptimizationProfile(optimizationProfileId, profile, out var error);
if (error == null && updated != null)
    Console.WriteLine(updated["profile_name"]);
```

The ID is encoded as one path segment. Missing IDs, dot segments and absent or non-string `profile_name` values return an error before sending a request; detailed field validation remains with the API. The caller's JSON is unchanged, including explicit false, zero, null and nested values. The result retains the complete profile object and date-like strings. Request or parsing failures return `null` and set `error`; an empty response or JSON `null` returns `null` without an error.

### Delete an optimization profile by ID

`Route4MeManagerV5.DeleteOptimizationProfile` sends the [documented DELETE request](https://integrate.route4me.com/reference/delete-optimization-profile) with no payload. Call it only with the ID of a profile you intend to delete; pass the ID without URL escaping.

```csharp
var result = route4MeV5.DeleteOptimizationProfile(profileIdToDelete, out var error);
if (error == null && result != null)
    Console.WriteLine($"Deleted: {result.status}");
```

The method returns the existing `StatusResponse` type, including a `false` status returned by the API. Invalid or dot-segment IDs, request failures and parsing failures return `null` and set `error`. This example does not change the sample runner's defaults.

### Save optimization profile entities

`Route4MeManagerV5.SaveOptimizationProfileEntities` accepts an array of `JObject` entity records and sends [POST /modules/api/v5.0/optimization-profiles/save-entities](https://integrate.route4me.com/reference/update-optimization-profiles). Prepare the intended records in `entitiesToSave` using the documented `guid`, profile `id` and `parts` fields. Each part can include `guid`, `config` and `data` objects:

```csharp
var saved = route4MeV5.SaveOptimizationProfileEntities(entitiesToSave, out var error);
if (error == null && saved?.Items != null)
    Console.WriteLine($"Returned entities: {saved.Items.Length}");
```

The method wraps the records in an `items` array and leaves the caller's objects and their ownership unchanged. Order, duplicates, nested JSON, explicit null/false/zero values and additional fields are preserved. A null array returns an error before sending a request; empty arrays and individual records are passed to the API for validation.

The result uses `OptimizationProfileEntitiesResponse.Items`, retaining the complete returned entity rows and their parts. Date-like strings remain strings. Empty arrays, missing or null `items`, and null rows retain their meanings. Request or parsing failures return `null` and set `error`; an empty response or JSON `null` returns `null` without an error.

### Delete optimization profile entities

`Route4MeManagerV5.DeleteOptimizationProfileEntities` sends [POST /modules/api/v5.0/optimization-profiles/delete-entities](https://integrate.route4me.com/reference/delete-optimization-profiles). Supply the UUID strings of the profiles intended for deletion:

```csharp
var deleted = route4MeV5.DeleteOptimizationProfileEntities(optimizationProfileIds, out var error);
if (error == null && deleted?.Items != null)
    Console.WriteLine($"Returned entities: {deleted.Items.Length}");
```

The request is `{"items":[{"id":"profile UUID"}]}`. The input array is unchanged; order, duplicates and individual values are preserved for API validation. A null array returns an error before sending a request, while an empty array sends an explicit empty `items` list.

The response contains entity records, not a deletion count or status flag. `OptimizationProfileEntitiesResponse.Items` retains each complete JSON row, including `guid`, `id` and nested `parts` with `config` and `data` objects. Date-like strings and additional fields are retained. Empty arrays, missing or null `items`, and null rows retain their meanings. Request or parsing failures return `null` and set `error`; an empty response or JSON `null` returns `null` without an error. The existing single-profile DELETE method is unchanged.

### Read barcode scans for a route destination

The `Route4MeSDKTest` console project includes `GetAddressBarcodes`, which reads one page of scans for an existing route destination using the [published barcode GET request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Windows/AddressBarcodes/get_address_barcodes.bat). Set `actualApiKey` in the example project's local `appsettings.json`, then select the method in `Program.cs`:

```csharp
string executeOption = nameof(Route4MeExamples.GetAddressBarcodes);
object[] executeParams = { "ROUTE_ID", 42, null };
```

Replace `ROUTE_ID` and `42` with an existing route ID and destination ID from that route. Run `dotnet run --project Route4MeSDKTest.csproj` from the `route4me-csharp-sdk/Route4MeSDKTest` directory. The example requests up to ten scans and prints the returned status, barcode, scan type, scan time and next-page cursor. To request the next page, replace the final `null` with the returned cursor. Empty results and request errors are handled without creating or updating scans.

The GET checks use synthetic responses for the SDK's existing typed response envelope; they do not verify live responses or response coordinate field spelling.

### Save a barcode scan to a test destination

`Route4MeSDKTest/Examples/API5/AddressBarcodes/SaveAddressBarcodes.cs` calls `Route4MeManagerV5.SaveAddressBarcodes` with the fields in the [official barcode-save request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/AddressBarcodes/save_address_barcodes_data.json). Set `actualApiKey` in the example project's local `appsettings.json`, then select the method in `Program.cs`:

```csharp
string executeOption = nameof(Route4MeExamples.SaveAddressBarcodes);
object[] executeParams = { "TEST_ROUTE_ID", 42, "example-package-001", 40.7128, -74.006 };
```

Replace the route ID, destination ID, barcode and coordinates with test data from your account. Running this example saves one `QR-code` scan to that destination. The example requires finite, nonzero coordinates within latitude/longitude bounds because the SDK's existing serialization omits zero-valued coordinate fields. The SDK sends latitude as `lat` and longitude as `lng`.

The example records the current UTC instant in both Unix-second timestamp fields and formats `scanned_at` as `yyyy-MM-dd HH:mm:ss`. It reports a true or false save status, an absent response, or request errors. Run `dotnet run --project Route4MeSDKTest.csproj` from the `route4me-csharp-sdk/Route4MeSDKTest` directory. The runner's default selection remains unchanged until you select this example.

### Create a V5 vehicle capacity profile

`CreateVehicleCapacityProfile` sends the supplied JSON fields to `POST /modules/api/v5.0/vehicle-capacity-profiles` using the client's API key. Use a test-account client when trying the example. [Official cURL example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/VehicleCapacityProfiles.md)

```csharp
var profile = new Newtonsoft.Json.Linq.JObject
{
    ["name"] = "Example capacity",
    ["max_volume"] = 25m,
    ["max_volume_unit"] = "m3",
    ["max_weight"] = 1000m,
    ["max_weight_unit"] = "kg",
    ["max_items_number"] = 100,
    ["max_revenue"] = 250m
};
var createdProfile = route4MeV5.CreateVehicleCapacityProfile(profile, out var createError);
if (createError == null && createdProfile != null)
    Console.WriteLine($"Capacity profile ID: {createdProfile["vehicle_capacity_profile_id"]}");
```

The method returns the full JSON object, including the ID returned by the API. The API validates supplied fields. Empty or JSON-null responses return null. Request or JSON parsing failures set `createError`.

### Update a V5 vehicle capacity profile

`UpdateVehicleCapacityProfile` sends `PATCH /modules/api/v5.0/vehicle-capacity-profiles/{id}` with an `application/json` object, as shown in the [official update request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Vehicles/update_vehicle_capacity_profile.sh). Use an existing test-account client and replace `42` with the capacity profile intended for update:

```csharp
var changes = new Newtonsoft.Json.Linq.JObject { ["name"] = "Test capacity profile" };
var updatedCapacityProfile = route4MeV5.UpdateVehicleCapacityProfile(42L, changes, out var error);
if (error == null && updatedCapacityProfile != null)
    Console.WriteLine("Capacity profile response received.");
```

The [published PATCH schema](https://integrate.route4me.com/reference/create-vehicle-capacity-profile) permits `name`, `max_weight`, `max_weight_unit`, `max_volume`, `max_volume_unit`, `max_revenue`, and `max_items_number`. The API validates supplied values and the integer ID. Only supplied properties are sent: omitted fields stay omitted and explicit null, zero and other JSON values are preserved without modifying the caller's object. A null changes object fails before transport; an empty object is sent for API validation.

The method returns the complete `JObject`, retaining a bare resource or returned envelope, nulls, date strings and decimal precision. Empty or JSON-null responses return null without an error. Request or parsing failures set `error`.

### Delete a V5 vehicle capacity profile

`DeleteVehicleCapacityProfile` sends the [documented DELETE /modules/api/v5.0/vehicle-capacity-profiles/{id}](https://integrate.route4me.com/reference/delete-vehicle-capacity-profile) request without a JSON body. Use an existing test-account client and replace `42` with the capacity profile intended for deletion:

```csharp
var deletedCapacityProfile = route4MeV5.DeleteVehicleCapacityProfile(42L, out var error);
if (error == null && deletedCapacityProfile != null)
    Console.WriteLine("Capacity profile response received.");
```

The method returns the complete `JObject` supplied by the API, including capacity limits, units, timestamps and additional fields. It preserves both the currently documented bare resource and a returned `data` envelope without unwrapping either, and does not manufacture a boolean status. Date-like strings and decimal precision are retained. Request or JSON parsing failures return null and set `error`; an empty body or JSON null returns null without inferring that deletion succeeded. The API validates the integer ID. Existing vehicle-profile operations and sample runner defaults are unchanged.

### Export address book contacts by area IDs

`Route4MeManagerV5.ExportAddressBookContactsByAreaIds` follows the [published area-ID export request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/AddressBook/export_addresses_by_area_ids.sh): `POST /modules/api/v5.0/address-book/addresses/export-by-area-ids`, with the manager's API key in the query and the top-level JSON fields `territory_ids` and `filename`. Use intended territory IDs in a test account:

```csharp
var response = route4MeV5.ExportAddressBookContactsByAreaIds(territoryIdsInTestAccount,
    "test-address-export.csv", out var error);
if (error == null && response != null)
    Console.WriteLine($"Export HTTP status: {(int)response.StatusCode}");
```

Supply a non-null `string[]` and filename. Their values, order and duplicates are retained without changing the input array; the service validates empty values and territory IDs. The result preserves the actual successful HTTP status, optional original `Location` and unparsed `RawBody`. It does not assume that this endpoint always returns 202, infer completion from the body, or request the returned location. HTTP failures, including 403, return null and set `error`. The existing POST transport keeps its five-minute deadline.

### Send a V5 address book export with optional fields

`ExportAddressBookContacts` uses the [published export request](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/address-book.json) at `POST /modules/api/v5.0/address-book/addresses/export`. Use contacts from your test account when trying the example:

```csharp
var acknowledgment = route4MeV5.ExportAddressBookContacts(
    contactIdsInTestAccount, "example.csv", out var error);
if (error == null && acknowledgment?.StatusCode == System.Net.HttpStatusCode.Accepted)
    Console.WriteLine("The export was queued.");
```

A null ID array omits `ids`; an empty array sends `"ids":[]`. A null filename omits `filename`. The [published filename example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/AddressBook/export_addresses_by_ids_data.json) sends it in the JSON body. The API determines the effect of omitted or empty fields. The returned acknowledgment keeps the HTTP status, original `Location` header and raw response body. It makes no additional request for a queued response.

### Queue an address book export by contact IDs

`Route4MeManagerV5.ExportAddressBookContactsByIds` sends `POST /modules/api/v5.0/address-book/addresses/export` with JSON `{ "ids": [...] }`, using the [published Node operation](https://github.com/route4me/route4me-nodejs-sdk/blob/c36b7e77a67168ad5d75a146567631833bcef875/src/resources/address-book-v5.js#L827) and [official export schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/address-book.json). Select the existing contact IDs you intend to export from your test account:

```csharp
var acknowledgment = route4MeV5.ExportAddressBookContactsByIds(contactIdsInTestAccount, out var error);
if (error == null && acknowledgment?.StatusCode == System.Net.HttpStatusCode.Accepted)
    Console.WriteLine($"Export queued for {contactIdsInTestAccount.Length} supplied IDs.");
```

Supply a nonempty `long[]`. ID order, duplicates and numeric values are sent unchanged for server validation. This method sends only `ids`, leaving filename and format selection to the service. HTTP 202 means the job was queued. `AddressBookExportResponse` retains the actual `StatusCode`, original `Location` (or null) and unparsed `RawBody`, including empty bodies. For a queued HTTP 202 response, the method does not request its Location, poll for completion or download a file. The shared client's existing HTTP redirect behavior is unchanged. Missing IDs or request failures return null and set `error`.

To supply an export filename explicitly, use the overload below with contacts from your test account. It follows the JSON body used by the [official cURL example](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/AddressBook/export_addresses_by_ids_data.json) and [PHP exporter](https://github.com/route4me/route4me-php-sdk/blob/cae844c1b64852447acc6c50fe08b0c09ab909b6/src/Route4Me/V5/AddressBook/AddressBook.php):

```csharp
var acknowledgment = route4MeV5.ExportAddressBookContactsByIds(
    contactIdsInTestAccount, "example-addresses.csv", out var error);
if (error == null && acknowledgment?.StatusCode == System.Net.HttpStatusCode.Accepted)
    Console.WriteLine("The export was queued.");
```

The filename is sent unchanged beside `ids` in the JSON body; it is not a local file path used by the SDK. No extension or filename query parameter is added. The original overload continues to send only `ids`. Both overloads retain the actual HTTP status, original `Location` and raw body, and do not request the `Location` returned in a queued HTTP 202 acknowledgment.

### Queue address book updates within selected areas

`UpdateAddressBookContactsByAreas` sends [PUT /modules/api/v5.0/address-book/addresses/update-by-areas](https://integrate.route4me.com/reference/update-addresses-selected-areas) with a JSON `filter` and `data` object. Use this example only with a test account whose contacts inside the selected area are intended for the supplied update:

```csharp
using System.Net;
using Newtonsoft.Json.Linq;

var filter = new JObject
{
    ["selected_areas"] = new JArray(new JObject
    {
        ["type"] = "circle",
        ["value"] = new JObject
        {
            ["center"] = new JObject { ["lat"] = 40.7191558m, ["lng"] = -74.0011966m },
            ["distance"] = 1000
        }
    })
};
var changes = new JObject { ["first_name"] = "Updated example" };
var acknowledgment = route4MeV5.UpdateAddressBookContactsByAreas(filter, changes, out var error);
if (error == null && acknowledgment?.StatusCode == HttpStatusCode.Accepted)
    Console.WriteLine($"Queued update fields: {changes.Count}");
```

The printed count is the number of supplied update fields. HTTP 202 means the job was queued. `AddressBookAreaUpdateResponse` retains the actual `StatusCode`, exact `Location` header (or null when absent) and decoded `RawBody` without JSON parsing or whitespace normalization. The method does not poll or request that location, and does not infer job completion or an affected-contact count.

A nonempty `selected_areas` array and a non-null changes object are required. An empty changes object is sent for API validation. Optional `query` and `bounding_box` filters, nested arrays, date strings, explicit nulls, false and zero values are preserved; omitted fields remain omitted. Both caller objects retain their values and ownership. The API validates the supplied field values and geometry. Request failures return null and set `error`; a successful empty body or missing location remains an acknowledgment. Existing selected-area deletion behavior and sample runner defaults are unchanged.

### Queue address book deletion within selected areas

`DeleteAddressBookContactsByAreas` sends [DELETE /modules/api/v5.0/address-book/addresses/delete-by-areas](https://integrate.route4me.com/reference/delete-addresses-selected-areas). Use this example only with a test account whose contacts inside the selected area are intended for deletion:

```csharp
using System.Net;
using Newtonsoft.Json.Linq;

var filter = new JObject
{
    ["selected_areas"] = new JArray(new JObject
    {
        ["type"] = "circle",
        ["value"] = new JObject
        {
            ["center"] = new JObject { ["lat"] = 40.7191558m, ["lng"] = -74.0011966m },
            ["distance"] = 1000
        }
    })
};
var acknowledgment = route4MeV5.DeleteAddressBookContactsByAreas(filter, out var error);
if (error == null && acknowledgment?.StatusCode == HttpStatusCode.Accepted)
    Console.WriteLine("Deletion was queued.");
```

The filter requires a nonempty `selected_areas` array. Circle, polygon and rectangle area values, and optional `query` and `bounding_box` filters, are sent unchanged inside the request's `filter` property; the caller's object is not modified. The API validates area geometry and other filter values.

HTTP 202 acknowledges queuing, not completed deletion. `AddressBookAreaDeletionResponse` retains the actual `StatusCode`, the returned `Location` header (or null when absent), and the decoded `RawBody` without JSON parsing or whitespace normalization. This method sends one deletion request and does not poll or request the returned location. It does not infer a job ID, completion status or deletion count from the body. Request failures return null and set `error`; a missing location or empty body in a successful response does not trigger another deletion request. Existing SDK transport and sample runner defaults are unchanged.

### Check whether a scheduled route was copied

`Route4MeManagerV5.GetScheduledRouteCopyStatus` sends the [published bodyless GET](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/RecurringRoutes/is_scheduled_route_copy.sh) to `/modules/api/v5.0/recurring-routes/scheduled-routes/is-copy/{routeId}`, with the manager's API key and `Accept: application/json`:

```csharp
var result = route4MeV5.GetScheduledRouteCopyStatus(routeId, out var error);
if (error == null && result != null)
    Console.WriteLine("Scheduled route copy response received.");
```

Supply the unescaped route ID. The complete `JToken` retains the response without deriving a status: the [official schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/API5/recurring-routes.json) describes a boolean, while the [published PHP operation](https://github.com/route4me/route4me-php-sdk/blob/cae844c1b64852447acc6c50fe08b0c09ab909b6/src/Route4Me/V5/RecurringRoutes/Schedules.php#L428) reads an object's `status` field. Both forms, additional object fields and false values remain intact. Date-like strings remain strings. JSON null is a null-valued token; an empty response is a null reference. Invalid IDs, request failures and malformed JSON set `error`. The method uses only the cURL endpoint above and does not create copies or change a schedule.

### List depot jobs and a depot's routes

Both methods use the manager's API key in the query. `ListDepotJobs` returns the complete array from `GET /depots/api/v0.1/jobs/`. `GetDepotRoutes` takes an unescaped depot ID and returns the entire object from `GET /depots/api/v0.1/routes/{depotId}`, including the `routes` array and any additional fields. [Published depot jobs request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Depot%20API/get_optimization_simulation_all.bat), [published depot routes request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Depot%20API/get_routes_by_depot_id.bat)

```csharp
var jobs = route4Me.ListDepotJobs(out var jobsError);
var depot = route4Me.GetDepotRoutes(testDepotId, out var routesError);
if (string.IsNullOrEmpty(routesError) && depot?["routes"] is Newtonsoft.Json.Linq.JArray routes)
    Console.WriteLine($"Depot routes returned: {routes.Count}");
```

An empty collection stays empty. JSON null or an empty response body returns null. An error string is empty on success.

### Create a depot territory

`CreateDepotTerritory` sends one multipart POST to `/depot.php/territory/api/v1.0/territory/` on `route4me.com`, using the manager's API key in the query. Pass the `vendors` text supplied by your integration. The published command sends `vendors` alone, and its field list also names `stores` as required. Pass `stores` when your integration supplies it. The SDK preserves both field values as provided and omits `stores` when it is null. [Published territory creation request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Depot%20API/territory_create.bat)

```csharp
var receipt = route4Me.CreateDepotTerritory(vendors, out var error, stores: stores);
if (receipt != null)
    Console.WriteLine($"Depot territory request returned HTTP {(int)receipt.StatusCode}.");
```

On an HTTP success, `DepotMutationResponse` contains the actual status, response headers and original body bytes. The service validates the field values. A failed request returns null with an error message.

### Insert breaks into a test route

`Route4MeManagerV5.InsertRouteBreaks` sends the required route IDs, break definitions and replacement choice to `POST /modules/api/v5.0/route-breaks`. This changes existing routes; use an API key and route belonging to a test account. The following example inserts a 900-second break after seven locations and retains existing breaks:

```csharp
var manager = new Route4MeManagerV5(testAccountApiKey);
var request = new Route4MeSDK.QueryTypes.V5.RouteBreaksRequest
{
    RouteIds = new[] { "existing-test-route-id" },
    Breaks = new[]
    {
        new Route4MeSDK.QueryTypes.V5.RouteBreakDefinition
        {
            Type = "certain_number_of_locations",
            Duration = 900,
            Parameters = new long[] { 7 }
        }
    },
    ReplaceExistingBreaks = false
};
var result = manager.InsertRouteBreaks(request, out var error);
Console.WriteLine(error == null && result != null && result.status
    ? "Route breaks inserted." : "Route breaks were not confirmed.");
```

For each of the four modes, use the corresponding `Type` and `Parameters` below in the same request. `Duration` is in seconds. For multiple routes, supply the corresponding thresholds in route order.

| Example | `Type` | `Parameters` |
| --- | --- | --- |
| After seven locations | `certain_number_of_locations` | `new long[] { 7 }` |
| After 30 minutes of travel | `certain_number_of_travel_time` | `new long[] { 1800 }` |
| After one hour of service | `certain_number_of_service_time` | `new long[] { 3600 }` |
| After one hour of total elapsed time | `certain_number_of_total_elapsed_time` | `new long[] { 3600 }` |

The method preserves the supplied arrays and integer values and leaves value validation to the API. `ReplaceExistingBreaks` is required: both `false` and `true` are sent explicitly. The returned `status` preserves the API's boolean result.

### Read a depot job by ID

`Route4MeManager.GetDepotJob` requests `GET https://apps.route4me.com/depots/api/v0.1/jobs/{jobId}` with the manager's API key in the query. Supply the unescaped job ID as text to preserve leading zeros. The response is an array, including when the request specifies a single ID. [Published depot job lookup](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Depot%20API/get_job_by_id.bat)

```csharp
var jobs = route4Me.GetDepotJob(testDepotJobId, out var jobError);
if (string.IsNullOrEmpty(jobError) && jobs != null)
    Console.WriteLine($"Depot job records returned: {jobs.Count}");
```

The returned array preserves every record and field. An empty array stays empty, and JSON null or an empty response body returns null. Input, request and parsing failures set `jobError`.

### View or download depot job output

`ViewDepotJob` returns the complete JSON array from `GET /depots/api/v0.1/job/view/{jobId}`, including locations and depots. `DownloadDepotJob` returns the HTTP status, headers and raw bytes from `GET /depots/api/v0.1/job/download/{jobId}`. Both calls use the apps host, take an unescaped job ID, and send no query parameters. [Published view request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Depot%20API/get_optimization_simulation.bat), [published download request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Depot%20API/job_download.bat)

```csharp
var details = route4Me.ViewDepotJob(testDepotJobId, out var viewError);
var download = route4Me.DownloadDepotJob(testDepotJobId, out var downloadError);
if (string.IsNullOrEmpty(downloadError) && download != null)
    Console.WriteLine($"Depot job bytes received: {download.RawBody.Length}");
```

The download returns the data in memory. A response without content has an empty byte array. The view returns null for JSON null or an empty body. An error string is empty on success.

### Run the route datatable configuration examples

The console runner includes two parameterless configuration reads. Set the existing `actualApiKey` setting in `Route4MeSDKTest/appsettings.json`, then select one method in `Route4MeSDKTest/Program.cs`:

```csharp
string executeOption = nameof(Route4MeExamples.GetRouteDataTableConfig);
object[] executeParams = null;
```

Use `nameof(Route4MeExamples.GetRouteDataTableFallbackConfig)` for the fallback configuration. The methods use the published bodyless GET requests to [`/modules/api/v5.0/routes/datatable/config`](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Routes/get_route_datatable_config.sh) and [`/modules/api/v5.0/routes/fallback/datatable/config`](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/API_5/Linux/Routes/get_route_datatable_fallback_config.sh), respectively. They print returned field counts and available configuration flags, and handle missing configuration or request errors.

Run `dotnet run --project Route4MeSDKTest.csproj` from `route4me-csharp-sdk/Route4MeSDKTest`, where the runner reads its settings. Each selection reads one configuration without changing routes. The hosted check compiles the runner and exercises both SDK requests using synthetic HTTP responses; it does not run the configured account examples.

### Run the V5 route list and datatable examples

Set the console process's `ROUTE4ME_API_KEY` environment variable. From `route4me-csharp-sdk/Route4MeSDKTest`, run one of these read-only examples.

```sh
dotnet run --project Route4MeSDKTest.csproj -- v5-route-reads page
dotnet run --project Route4MeSDKTest.csproj -- v5-route-reads fallback
dotnet run --project Route4MeSDKTest.csproj -- v5-route-reads fallback-page
dotnet run --project Route4MeSDKTest.csproj -- v5-route-reads datatable
dotnet run --project Route4MeSDKTest.csproj -- v5-route-reads fallback-datatable
```

The page modes request page 1 with 10 routes. The fallback list shows offset and limit instead. The two datatable examples use the ElasticSearch and fallback endpoints, respectively. Each example sends a single request and prints the number of routes returned.

### Send explicit flags in a legacy route update

`Route4MeManager.UpdateRouteWithFlags` sends the typed route update to `PUT /api.v4/route.php`. Supply `true` or `false` to send that Boolean for the selected flag. Supply `null` to keep the corresponding `RouteParametersQuery` property's usual serialization.

```csharp
var manager = new Route4MeManager(testAccountApiKey);
var request = new Route4MeSDK.QueryTypes.RouteParametersQuery { RouteId = testRouteId };
var route = manager.UpdateRouteWithFlags(
    request,
    approvedForExecution: false,
    unlinkFromMasterOptimization: null,
    errorString: out var error);
```

This sends `"approved_for_execution": false` for the test route. An explicit `unlinkFromMasterOptimization: true` requests unlinking from the master optimization.

### Verify a test device license

`Route4MeManager.VerifyDeviceLicense(deviceId, deviceType, out error)` submits the [published device request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Members/device_license_record_data.json) to `POST https://api.route4me.com/api/device/verify_device_license.php`. The manager's API key is encoded in the query; the JSON body contains the supplied `device_id` and `device_type` strings plus `format: "json"`. The device ID, device type and API key must be nonblank and are otherwise sent unchanged.

This request may record a device entitlement. Invoke it only for a test account and device you intend to submit:

```csharp
var bytes = route4Me.VerifyDeviceLicense(deviceId, deviceType, out var error);
if (bytes == null)
    Console.Error.WriteLine(error);
else
    Console.WriteLine("Received the device license response ({0} bytes).", bytes.Length);
```

As in the [published Go method](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/users/device_license.go) and its [raw-response transport](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/route4me.go), HTTP 200 returns unparsed bytes; an empty body returns an empty array. JSON, text and other bytes remain unchanged. Receiving bytes does not establish whether a license was granted. Other HTTP statuses, cancellation and transport failures return null with a fixed error that excludes request and response contents. The client retains normal TLS validation, disables cookies and redirects, and does not retry the request. The existing five-minute POST deadline includes response buffering; the client's overall timeout remains 30 minutes. Keep returned bytes in authorized memory rather than logging their contents.

The runnable example is `VerifyDeviceLicense` in `Route4MeSDKTest/Examples/Members/VerifyDeviceLicense.cs`. Select `executeOption = "VerifyDeviceLicense"` in the existing runner and set `executeParams` to `new object[] { deviceId, deviceType }` using your test device values. Run from `route4me-csharp-sdk/Route4MeSDKTest` so the existing settings loader resolves its configuration. Runner defaults are unchanged; hosted checks compile the example and exercise only synthetic HTTP handlers.

### Examples and Tests

1. See project Route4MeSDKTest (class Route4MeSDKTest.Examples) for some examples of using Route4MeSDKLibrary

The [hosted offline regression workflow](../.github/workflows/hosted-offline-cohorts.yml) runs the focused offline test selections together whenever SDK or CI files change. Its [manifest](../.github/offline-cohorts.json) records the project, filter and exact case count for each standard selection. The cross-platform, package, CLI and time zone checks run through their focused workflows and verify their own counts.

When a standard test selection or case count changes, a branch maintainer can run **Hosted offline regression cohorts** with **propose** enabled, review the published count artifacts and update the manifest in the same pull request. Push and pull request runs always check the committed counts.

#### Read member capabilities and account settings

The `Route4MeSDKTest` console project includes `GetMemberCapabilities`, `GetAccountProfile`, and `GetAccountPreferredUnit`. Configure the existing `actualApiKey` setting and choose one method in `Route4MeSDKTest/Program.cs`. Keep `executeParams` set to `null` and run the console project from its directory.

```csharp
string executeOption = nameof(Route4MeExamples.GetAccountPreferredUnit);
object[] executeParams = null;
```

The preferred-unit example calls the SDK's `GetAccountPreferedUnit` method, which looks up the account profile and then reads the owner’s distance unit. The profile example prints the owner ID and keeps the returned API key out of the output.

#### Read Operational Assessment member devices

The legacy `Route4MeManager` exposes the five bodyless GETs in the [official device requests](https://github.com/route4me/route4me-curl/tree/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Devices). Each uses `https://oa.route4me.com` and the configured API key:

| Method | Path after `/api/v1/user/members` | Result |
| --- | --- | --- |
| `GetOaMemberDevice` | `/devices/{deviceId}` | Complete object with data and metadata |
| `GetOaMemberDeviceStop` | `/devices/{deviceId}/stops/{stopTimestamp}` | Complete object with stop data |
| `GetOaMemberDeviceTrack` | `/devices/{deviceId}/track` | Complete track array |
| `GetOaMemberDevices` | `/{memberId}/devices` | Complete object with data and metadata |
| `GetOaAllMemberDevices` | `/devices` | Complete object with data and metadata |

Supply unescaped device IDs and stop timestamp strings. Member IDs are integers (`System.Numerics.BigInteger`); no numeric width or range is imposed by the published schema. For a test account, with the manager and identifiers supplied by your application:

```csharp
var device = manager.GetOaMemberDevice(deviceId, out var deviceError);
var stop = manager.GetOaMemberDeviceStop(deviceId, stopTimestamp, out var stopError);
var track = manager.GetOaMemberDeviceTrack(deviceId, out var trackError);
var options = new Route4MeSDK.QueryTypes.OaDeviceListOptions { Limit = 10, Offset = 0 };
var memberDevices = manager.GetOaMemberDevices(memberId, out var memberError, options);
var allDevices = manager.GetOaAllMemberDevices(out var allError, options);
if (string.IsNullOrEmpty(deviceError) && string.IsNullOrEmpty(stopError) &&
    string.IsNullOrEmpty(trackError) && string.IsNullOrEmpty(memberError) &&
    string.IsNullOrEmpty(allError))
    Console.WriteLine("The device requests completed.");
```

The [device schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/oa/User_member_device.json) documents optional `offset` and the six timestamp bounds exposed by `OaDeviceReadOptions`. The [member list](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/oa/User_member_devices.json) additionally accepts `Search` and `Limit`; the [all-member list](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/oa/User_members_devices.json) also accepts the optional `memberId` argument. Null options are omitted, empty search text and supplied integers are retained, and the server selects unspecified defaults. There is no automatic paging or invented track time filter. Stop timestamps remain strings as declared by the [stop request schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/oa/User_member_device_stop.json).

Responses retain additional JSON fields and literal date strings. Empty or JSON-null successful responses return null. Failures return null with a fixed error description, and the example prints only a completion message.

#### Create Operational Assessment accounts explicitly

The following `Route4MeManager` methods send caller-supplied JSON to `https://oa.route4me.com`, with the manager's API key in the query:

| Method | POST path | Published request |
| --- | --- | --- |
| `CreateOaAdmin(account, out error)` | `/api/v1/user/admins` | [Administrator](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Windows/Route4Me%20OA/User/User_admin_create.bat) |
| `CreateOaParticipant(account, out error)` | `/api/v1/user/participants` | [Participant](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Participants/User_participant_create.sh) |
| `CreateOaParticipantTelematicsConnection(participantUserId, connection, out error)` | `/api/v1/user/participants/{participantUserId}/telematics-connection` | [Connection](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Participants/User_participant_telematics_connection_create.sh) |
| `CreateOaVendor(account, out error)` | `/api/v1/user/vendors` | [Vendor account](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Vendors/User_telematics_vendor_create.sh) |

Supply a non-null `JObject` prepared by your application for the intended test-account operation. Fields are sent at the JSON root without a `payload` envelope, additional defaults or changes to the caller's object. Empty objects, omitted fields, explicit nulls, false values and zero values remain available for server validation. The [participant payload](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/oa/User_participant_create_data.json) includes account fields and an integer `origin_r4m_member_id`; the [connection payload](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/oa/User_participant_telematics_connection_create_data.json) includes connection settings. Pass an unescaped participant ID for the connection path; it does not overwrite any identifier supplied in the body.

Invoke only the intended operation, using your own prepared payload without logging its contents:

```csharp
var receipt = manager.CreateOaParticipant(participantRequest, out var error);
if (!string.IsNullOrEmpty(error))
    Console.WriteLine("The creation request failed.");
else if (receipt != null)
    Console.WriteLine("A creation response was received.");
```

The complete response object, including `data`, optional `metadata` and additional fields, is returned without inferring success from individual fields. Responses can contain confidential account or connection information; keep them in authorized memory and do not log or print them. The existing OA transport retains normal TLS validation, disables cookies and redirects, uses a five-minute POST deadline and returns fixed errors. Empty or JSON-null successful bodies remain null. The separate `/participants/register` method and existing active-state operations are unchanged.

#### Update Operational Assessment accounts

These methods use the configured OA API key and send one JSON `PUT` request to `https://oa.route4me.com`:

| Method | Path |
| --- | --- |
| `UpdateOaAffiliate` | `/api/v1/user/affiliates/{affiliateId}` |
| `UpdateOaParticipant` | `/api/v1/user/participants/{participantId}` |
| `UpdateOaParticipantTelematicsConnectionName` | `/api/v1/user/participants/{participantId}/telematics-connection/{connectionId}` |
| `UpdateOaVendor` | `/api/v1/user/vendors/{vendorUserId}` |

The published [affiliate](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Affiliates/User_affiliate_update.sh), [participant](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Participants/User_participant_update.sh), [connection-name](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Participants/User_participant_tc_update_name.sh) and [vendor](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Vendors/User_telematics_vendor_update.sh) examples define these requests. Use a test OA account and account IDs whose settings you intend to change:

```csharp
using Newtonsoft.Json.Linq;

var manager = new Route4MeManager(testOaApiKey);
var affiliate = manager.UpdateOaAffiliate(testAffiliateId,
    new JObject { ["company_name"] = "Test affiliate", ["is_active"] = false }, out var affiliateError);
var participant = manager.UpdateOaParticipant(testParticipantId,
    new JObject { ["company_name"] = "Test participant" }, out var participantError);
var connection = manager.UpdateOaParticipantTelematicsConnectionName(testParticipantId,
    testConnectionId, "Test connection", out var connectionError);
var vendor = manager.UpdateOaVendor(testVendorUserId,
    new JObject { ["company_name"] = "Test vendor" }, out var vendorError);
```

Pass unescaped string IDs; each is encoded as one path segment. The vendor account ID in the path is distinct from the numeric `vendor_id` that may appear in the JSON body. Affiliate, participant and vendor changes preserve exactly the fields you supply, including explicit false, zero, null and nested values, without modifying the caller's object. The connection method sends only `name`; a null name is rejected and an empty string is preserved for server validation. Null JSON payloads and empty or dot-segment IDs are rejected before sending. The API validates field values and account permissions.

Each result retains the complete response object, including `data`, optional `metadata` and additional fields. Date strings remain strings. Empty or JSON-null successful responses return null with an empty error string. HTTP, transport and JSON parsing failures return null with a fixed error that does not include request or response contents. The methods do not print returned account data, follow redirects or retry the update.

#### Authenticate with Operational Assessment and manage API keys

`Route4MeManager.LoginOa(email, password, out error)` follows the [published login request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Login%20and%20Logout/User_login.sh): `POST https://oa.route4me.com/api/v1/user/login`, JSON `email` and `password`, and no query credentials. Supply strings obtained securely by your application; null arguments are rejected and supplied strings are sent unchanged for server validation. The [response schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/oa/User_login_response.json) contains `user` and `token`; the complete object is returned in memory.

`GetOaApiKeys(authToken, out error, offset, limit)` follows the [published key-list request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/API%20Keys/ApiKeys_get_list.sh): bodyless `GET https://oa.route4me.com/api/v1/api_keys`, with the supplied token only in the `x-auth-token` header. Optional `offset` and `limit` are integer query values; omitted values remain omitted and no paging defaults or bounds are invented. The full [data and metadata response](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/oa/ApiKeys_get_list_response.json) remains available to authorized application code.

Create a key for an explicitly selected user with `CreateOaApiKey(authToken, userId, out error)`. The method uses the administrator's token in the `x-auth-token` header and sends the owner as a JSON string in `user_id`. The complete response contains confidential key data under `data`. [Published token-authenticated request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/API%20Keys/Apikeys_apikey_create.sh) and [response schema](https://github.com/route4me/route4me-json-schemas/blob/af8c169776ecf14fd9d565ba0ea411dcdae358a3/oa/Apikeys_apikey_create_response.json)

For an authorized test account, use caller-supplied values without printing them or the returned objects:

```csharp
var session = manager.LoginOa(email, password, out var loginError);
if (string.IsNullOrEmpty(loginError) && session != null)
    Console.WriteLine("A login response was received.");

var keys = manager.GetOaApiKeys(authToken, out var keysError, offset: 0, limit: 10);
if (string.IsNullOrEmpty(keysError) && keys != null)
    Console.WriteLine("An authorized key-list response was received.");

var createdKey = manager.CreateOaApiKey(adminAuthToken, testUserId, out var createError);
if (string.IsNullOrEmpty(createError) && createdKey != null)
    Console.WriteLine("The key creation response was received.");
```

Each call uses the credentials supplied for that request and sends it once. Login and key creation have a five-minute deadline including response buffering. Treat the returned objects as confidential. An empty or JSON-null response returns null. Failures return null with a fixed credential-free error.

#### End an Operational Assessment cookie session

`LogoutOa(sessionCookies, out error)` sends a bodyless GET to `https://oa.route4me.com/api/v1/user/logout`. Pass the `CookieContainer` from the intended OA session. The SDK sends only the cookies that apply to the logout URL and returns the complete JSON response. Inspect its `status` or `error` field and manage the local cookie lifecycle in your application. [Published request](https://github.com/route4me/route4me-curl/blob/643121fcc1fec191296281da8d972f9c5e432346/Linux/Route4Me%20OA/Login%20and%20Logout/User_logout.sh) and [Go SDK session-cookie case](https://github.com/route4me/route4me-go-sdk/blob/b114a94a38174d3426fa53ede7db014894243a16/users/oa_sessions_test.go)

```csharp
var reply = manager.LogoutOa(testOaSessionCookies, out var logoutError);
if (string.IsNullOrEmpty(logoutError) && (string) reply?["status"] == "logout")
    Console.WriteLine("Operational Assessment confirmed logout.");
```

#### Manage Operational Assessment report settings

The three report settings methods use the OA API key and `/api/v1/report/settings`. Use a test OA account and a user whose report settings are intended for modification when running the create or delete examples.

```csharp
using Newtonsoft.Json.Linq;

var manager = new Route4MeManager(testOaApiKey);
var read = manager.GetOaReportSettings(testUserId, out var readError);

var settings = new JObject { ["stop_cost"] = 0, ["gallon_fuel_cost"] = 3.45m };
var created = manager.CreateOaReportSettings(testUserId, "Test settings", settings, out var createError);

var deleted = manager.DeleteOaReportSettings(testUserId, out var deleteError);
```

Pass an unescaped user ID to the read and delete methods. Creation sends `user_id`, `description`, and `settings` in JSON. Null arguments omit their fields and an empty settings object sends `{}`. A successful call returns the HTTP `StatusCode` and complete `RawBody`. A 204 response has an empty body. Each error string is empty on success.

