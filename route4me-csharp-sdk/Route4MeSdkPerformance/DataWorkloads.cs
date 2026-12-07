using System.Globalization;
using System.Text.Json;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes;

namespace Route4MeSdkPerformance;

internal static class DataWorkloads
{
    private const string OptimizationModelName = "optimization-request-model";
    private const string OptimizationJsonName = "optimization-request-json";
    private const string AddressBookQueryName = "address-book-query";
    private const string BulkContactsName = "bulk-contact-id-json";
    private const string RouteName = "Offline delivery route";
    private const string FixtureApiKey = "fixture-api-key";
    private const string AddressBookFields = "address_id,address";
    private const uint AddressBookLimit = 100;

    internal static IEnumerable<Workload> Create(int size, string? name = null)
    {
        if (name is null or OptimizationModelName or OptimizationJsonName)
        {
            var stops = CreateStops(size);
            if (name is null or OptimizationModelName)
            {
                yield return new Workload(OptimizationModelName, "addresses", size,
                    () =>
                    {
                        var model = CreateOptimizationRequest(stops);
                        var count = model.Addresses.Length;
                        GC.KeepAlive(model);
                        return count;
                    },
                    size,
                    () => VerifyOptimizationModel(CreateOptimizationRequest(stops), stops));
            }

            if (name is null or OptimizationJsonName)
            {
                var request = CreateOptimizationRequest(stops);
                var expectedLength = R4MeUtils.SerializeObjectToJson(request).Length;
                yield return new Workload(OptimizationJsonName, "addresses", size,
                    () => R4MeUtils.SerializeObjectToJson(request).Length,
                    expectedLength,
                    () => VerifyOptimizationJson(R4MeUtils.SerializeObjectToJson(request), stops));
            }
        }

        if (name is null or AddressBookQueryName)
        {
            var searches = CreateSearches(size);
            yield return new Workload(AddressBookQueryName, "queries", size,
                () => EncodeAddressBookQueries(searches),
                EncodeAddressBookQueries(searches),
                () => VerifyAddressBookQueries(searches));
        }

        if (name is null or BulkContactsName)
        {
            // Repeat selected IDs to make order and duplicate retention observable.
            var ids = Enumerable.Range(0, size).Select(index => 1000 + (index * 13) % 59).ToArray();
            var request = new Route4MeManagerV5.AddressBookContactsRequest { AddressIds = ids };
            var expectedLength = R4MeUtils.SerializeObjectToJson(request).Length;
            yield return new Workload(BulkContactsName, "contact IDs", size,
                () => R4MeUtils.SerializeObjectToJson(request).Length, expectedLength, () =>
                {
                    using var document = JsonDocument.Parse(R4MeUtils.SerializeObjectToJson(request));
                    var values = document.RootElement.GetProperty("address_ids").EnumerateArray();
                    if (!values.Select(value => value.GetInt32()).SequenceEqual(ids))
                        throw new InvalidOperationException("The bulk contact request changed ID order or duplicates.");
                });
        }

        foreach (var workload in ValidationWorkloads.Create(size, name))
            yield return workload;
    }

    private static StopInput[] CreateStops(int size)
    {
        var stops = new StopInput[size];
        for (var index = 0; index < stops.Length; index++)
        {
            var number = (index + 1).ToString(CultureInfo.InvariantCulture);
            var depot = index == 0;
            var latitude = 40.5 + (index % 512) / 1024.0;
            var longitude = -74.5 + (index % 256) / 1024.0;
            stops[index] = new StopInput(number + " Fixture Avenue, Test City", depot ? "Depot" : "Stop " + number,
                latitude, longitude, depot ? 0 : 120 + (index % 7) * 30, depot);
        }
        return stops;
    }

    private static OptimizationParameters CreateOptimizationRequest(StopInput[] stops)
    {
        var addresses = new Address[stops.Length];
        for (var index = 0; index < stops.Length; index++)
        {
            var stop = stops[index];
            addresses[index] = new Address
            {
                AddressString = stop.Address,
                Alias = stop.Alias,
                Latitude = stop.Latitude,
                Longitude = stop.Longitude,
                Time = stop.ServiceSeconds,
                IsDepot = stop.Depot
            };
        }

        return new OptimizationParameters
        {
            Addresses = addresses,
            Parameters = new RouteParameters
            {
                RouteName = RouteName,
                RT = true,
                Optimize = "Time",
                AlgorithmType = AlgorithmType.TSP
            }
        };
    }

    private static void VerifyOptimizationModel(OptimizationParameters request, StopInput[] stops)
    {
        if (request.Addresses.Length != stops.Length || request.Parameters.RouteName != RouteName ||
            request.Parameters.RT != true || request.Parameters.AlgorithmType != AlgorithmType.TSP)
            throw new InvalidOperationException("Unexpected optimization request model.");

        for (var index = 0; index < stops.Length; index++)
        {
            var actual = request.Addresses[index];
            var expected = stops[index];
            if (actual.AddressString != expected.Address || actual.Alias != expected.Alias ||
                actual.Latitude != expected.Latitude || actual.Longitude != expected.Longitude ||
                actual.Time != expected.ServiceSeconds || actual.IsDepot != expected.Depot)
                throw new InvalidOperationException("Unexpected stop in the optimization request model.");
        }
    }

    private static void VerifyOptimizationJson(string json, StopInput[] stops)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var addresses = root.GetProperty("addresses");
        var parameters = root.GetProperty("parameters");
        if (addresses.GetArrayLength() != stops.Length || parameters.GetProperty("route_name").GetString() != RouteName ||
            !parameters.GetProperty("rt").GetBoolean() || parameters.GetProperty("optimize").GetString() != "Time")
            throw new InvalidOperationException("Unexpected optimization request JSON.");

        var index = 0;
        foreach (var actual in addresses.EnumerateArray())
        {
            var expected = stops[index++];
            if (actual.GetProperty("address").GetString() != expected.Address ||
                actual.GetProperty("alias").GetString() != expected.Alias ||
                actual.GetProperty("lat").GetDouble() != expected.Latitude ||
                actual.GetProperty("lng").GetDouble() != expected.Longitude ||
                actual.GetProperty("time").GetInt64() != expected.ServiceSeconds ||
                actual.GetProperty("is_depot").GetBoolean() != expected.Depot)
                throw new InvalidOperationException("Unexpected stop in the optimization request JSON.");
        }
    }

    private static SearchInput[] CreateSearches(int size)
    {
        var searches = new SearchInput[size];
        for (var index = 0; index < searches.Length; index++)
        {
            var number = index.ToString(CultureInfo.InvariantCulture);
            searches[index] = new SearchInput("Depot " + number + " / café +&", (uint)index,
                index % 2 == 0 ? "all" : "unrouted");
        }
        return searches;
    }

    private static int EncodeAddressBookQueries(SearchInput[] searches)
    {
        var totalLength = 0;
        foreach (var search in searches)
            totalLength = checked(totalLength + CreateAddressBookQuery(search).Length);
        return totalLength;
    }

    private static string CreateAddressBookQuery(SearchInput search)
    {
        return new AddressBookParameters
        {
            Limit = AddressBookLimit,
            Offset = search.Offset,
            Query = search.Text,
            Fields = AddressBookFields,
            Display = search.Display
        }.Serialize(FixtureApiKey);
    }

    private static void VerifyAddressBookQueries(SearchInput[] searches)
    {
        foreach (var search in searches)
        {
            var query = HttpUtility.ParseQueryString(CreateAddressBookQuery(search));
            if (query.Count != 6 ||
                query["api_key"] != FixtureApiKey ||
                query["limit"] != AddressBookLimit.ToString(CultureInfo.InvariantCulture) ||
                query["offset"] != search.Offset.ToString(CultureInfo.InvariantCulture) ||
                query["query"] != search.Text ||
                query["fields"] != AddressBookFields ||
                query["display"] != search.Display)
                throw new InvalidOperationException("Unexpected address book query parameters.");
        }
    }

    private readonly record struct StopInput(string Address, string Alias, double Latitude, double Longitude,
        long ServiceSeconds, bool Depot);

    private readonly record struct SearchInput(string Text, uint Offset, string Display);
}
