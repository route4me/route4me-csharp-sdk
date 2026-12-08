using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes.V5;
using LegacyRouteParameters = Route4MeSDK.QueryTypes.RouteParametersQuery;

namespace Route4MeSdkPerformance;

internal static class RequestWorkloads
{
    private const string ApiKey = "offline-fixture";
    private const string RouteId = "00000000000000000000000000000001";
    private const string RouteAuthority = "https://api.route4me.com";
    private const string RoutePath = "/api.v4/route.php";
    private const string AddressBookAuthority = "https://wh.route4me.com";
    private const string AddressBookPath = "/modules/api/v5.0/address-book/addresses/index/pagination";
    private const string RouteReadName = "request.route-read";
    private const string WideRouteReadName = "request.route-read-wide-retained";
    private const string AddressBookReadName = "request.address-book-page";
    private const string AddressBookPageSequenceName = "pagination.address-book-pages";
    private const string RouteResequenceOneName = "request.route-resequence-one";
    private const string RouteResequenceAllName = "request.route-resequence-all";
    private const string RouteDuplicatePrecedenceName = "route.duplicate-id-precedence";
    private const string RetainedStopAlias = "Synthetic retained stop";

    internal static IEnumerable<Workload> Create(int size, string? name = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);

        if (name is null or RouteReadName or WideRouteReadName or AddressBookReadName)
        {
            var expected = size;
            foreach (var id in Enumerable.Range(1, size))
                expected = AppendId(expected, id);

            if (name is null or RouteReadName)
                yield return CreateRouteRead(size, expected);
            if (size > 0 && (name is null or WideRouteReadName))
                yield return CreateWideRouteRead(size, expected);
            if (name is null or AddressBookReadName)
                yield return CreateAddressBookRead(size, expected);
        }

        if (size > 0 && (name is null or RouteResequenceOneName))
            yield return CreateRouteResequence(RouteResequenceOneName, size, editAll: false);
        if (size > 0 && (name is null or RouteResequenceAllName))
            yield return CreateRouteResequence(RouteResequenceAllName, size, editAll: true);
    }

    internal static IEnumerable<Workload> CreatePageSequences(int size, string? name = null)
    {
        if (size > 0 && (name is null or AddressBookPageSequenceName))
            yield return CreateAddressBookPageSequence(size);
    }

    internal static IEnumerable<Workload> CreateRouteComparisons(int size, string? name = null)
    {
        if (size > 0 && (name is null or RouteDuplicatePrecedenceName))
            yield return CreateRouteDuplicatePrecedence(size);
    }

    private static Workload CreateRouteRead(int size, int expected)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            route_id = RouteId,
            parameters = new { route_name = "Synthetic route", route_date = 1728000000, route_time = 28800 },
            addresses = Enumerable.Range(1, size).Select(id => new
            {
                route_destination_id = id,
                sequence_no = id,
                address = "Synthetic route stop " + id.ToString(CultureInfo.InvariantCulture),
                lat = 40.25,
                lng = -74.5
            }).ToArray()
        });
        var parameters = new LegacyRouteParameters { RouteId = RouteId, ShiftByTimeZone = false };
        var expectedQuery = new Dictionary<string, string[]>
        {
            ["api_key"] = new[] { ApiKey },
            ["route_id"] = new[] { RouteId }
        };
        var transport = new FixtureTransport(RouteAuthority, RoutePath, payload);
        var (manager, client) = CreateManager<Route4MeManager>(transport, RouteAuthority);

        return new Workload(RouteReadName, "stops", size, () =>
        {
            transport.RecordExecution();
            var route = manager.GetRoute(parameters, out var error);
            if (!string.IsNullOrEmpty(error) || route is null || route.Addresses is null || route.RouteId != RouteId)
                throw new InvalidOperationException("The offline route read returned an unexpected response.");

            var stops = route.Addresses;
            var checksum = stops.Length;
            foreach (var stop in stops)
                checksum = AppendId(checksum, stop.RouteDestinationId ?? -1);
            return checksum;
        }, expected, () => transport.Verify(expectedQuery), Cleanup: client.Dispose);
    }

    private static Workload CreateWideRouteRead(int size, int expected)
    {
        const int aliasLength = 4096;
        const string callerAlias = "Caller-owned alias";
        var aliases = Enumerable.Range(1, size).Select(id =>
        {
            var prefix = "Synthetic alias " + id.ToString(CultureInfo.InvariantCulture) + " ";
            return prefix.PadRight(aliasLength, (char)('a' + id % 26));
        }).ToArray();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            route_id = RouteId,
            parameters = new { route_name = "Synthetic route", route_date = 1728000000, route_time = 28800 },
            addresses = aliases.Select((alias, index) => new
            {
                route_destination_id = index + 1,
                sequence_no = index + 1,
                address = "Synthetic route stop " + (index + 1).ToString(CultureInfo.InvariantCulture),
                alias,
                lat = 40.25,
                lng = -74.5
            }).ToArray()
        });
        var parameters = new LegacyRouteParameters { RouteId = RouteId, ShiftByTimeZone = false };
        var expectedQuery = new Dictionary<string, string[]>
        {
            ["api_key"] = new[] { ApiKey },
            ["route_id"] = new[] { RouteId }
        };
        var transport = new FixtureTransport(RouteAuthority, RoutePath, payload);
        var (manager, client) = CreateManager<Route4MeManager>(transport, RouteAuthority);
        DataObjectRoute? previous = null;

        DataObjectRoute Read()
        {
            transport.RecordExecution();
            var result = manager.GetRoute(parameters, out var error);
            if (!string.IsNullOrEmpty(error) || result is null || result.Addresses is null || result.RouteId != RouteId)
                throw new InvalidOperationException("The offline wide route read returned an unexpected response.");
            return result;
        }

        int Execute()
        {
            // The previous decoded route stays reachable while the next one is read.
            previous = Read();
            var stops = previous.Addresses;
            var checksum = stops.Length;
            foreach (var stop in stops)
                checksum = AppendId(checksum, stop.RouteDestinationId ?? -1);
            return checksum;
        }

        void Verify()
        {
            var earlier = previous ?? throw new InvalidOperationException("The offline wide route result is missing.");
            var earlierStops = earlier.Addresses;
            if (earlierStops.Length != size || earlierStops[0].Alias != aliases[0])
                throw new InvalidOperationException("The offline wide route changed the first stop or its alias.");

            var callerStop = earlierStops[0];
            callerStop.Alias = callerAlias;
            try
            {
                var later = Read();
                transport.Verify(expectedQuery);
                var laterStops = later.Addresses;
                if (ReferenceEquals(earlier, later) || ReferenceEquals(earlierStops, laterStops) ||
                    !ReferenceEquals(earlierStops, earlier.Addresses) || earlier.RouteId != RouteId ||
                    !ReferenceEquals(callerStop, earlierStops[0]) || laterStops.Length != size)
                    throw new InvalidOperationException("The offline wide route did not preserve caller ownership.");

                for (var index = 0; index < size; index++)
                {
                    var first = earlierStops[index];
                    var second = laterStops[index];
                    var firstAlias = index == 0 ? callerAlias : aliases[index];
                    var id = index + 1;
                    if (ReferenceEquals(first, second) || first.RouteDestinationId != id || second.RouteDestinationId != id ||
                        first.SequenceNo != id || second.SequenceNo != id || first.Alias != firstAlias || second.Alias != aliases[index])
                        throw new InvalidOperationException("The offline wide route changed an address, its alias or its order.");
                }
            }
            finally
            {
                callerStop.Alias = aliases[0];
            }
        }

        return new Workload(WideRouteReadName, "stops", size, Execute, expected, Verify, Cleanup: client.Dispose);
    }

    private static Workload CreateAddressBookRead(int size, int expected)
    {
        const string search = "Synthetic + depot";
        var fields = new[] { "address_id", "address_alias", "address_1", "schedule_blacklist", "address_custom_data" };
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            results = Enumerable.Range(1, size).Select(id => new
            {
                address_id = id,
                address_alias = "Synthetic contact " + id.ToString(CultureInfo.InvariantCulture),
                address_1 = "100 Example Street",
                schedule_blacklist = new object[] { "2030-01-01", new[] { "2030-01-02", "2030-01-03" } },
                address_custom_data = new { section = "north", enabled = false }
            }).ToArray(),
            total = size,
            current_page = 1,
            last_page = 1,
            per_page = size,
            fields
        });
        var parameters = new AddressBookPaginationParameters { Page = 1, PerPage = size, Fields = fields, Query = search };
        var expectedQuery = new Dictionary<string, string[]>
        {
            ["api_key"] = new[] { ApiKey },
            ["page"] = new[] { "1" },
            ["per_page"] = new[] { size.ToString(CultureInfo.InvariantCulture) },
            ["fields"] = fields,
            ["query"] = new[] { search }
        };
        var transport = new FixtureTransport(AddressBookAuthority, AddressBookPath, payload);
        var (manager, client) = CreateManager<Route4MeManagerV5>(transport, AddressBookAuthority);

        return new Workload(AddressBookReadName, "contacts", size, () =>
        {
            transport.RecordExecution();
            var page = manager.GetAddressBookContactsPaginated(parameters, out var error);
            if (error != null || page is null || page.Results is null || page.Total != size || page.CurrentPage != 1)
                throw new InvalidOperationException("The offline address book read returned an unexpected response.");

            var contacts = page.Results;
            var checksum = contacts.Length;
            foreach (var contact in contacts)
                checksum = AppendId(checksum, (int?)contact["address_id"] ?? -1);
            return checksum;
        }, expected, () => transport.Verify(expectedQuery), Cleanup: client.Dispose);
    }

    private static Workload CreateAddressBookPageSequence(int size)
    {
        const string search = "Synthetic + depot";
        const int firstId = 1001;
        var fields = new[] { "address_id", "address_alias" };
        var payloads = new byte[size][];
        var requests = new AddressBookPaginationParameters[size];
        for (var index = 0; index < size; index++)
        {
            var page = index + 1;
            payloads[index] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                results = new[]
                {
                    new
                    {
                        address_id = firstId + index,
                        address_alias = search + " " + page.ToString(CultureInfo.InvariantCulture)
                    }
                },
                total = size,
                current_page = page,
                last_page = size,
                per_page = 1,
                fields
            });
            requests[index] = new AddressBookPaginationParameters { Page = page, PerPage = 1, Fields = fields, Query = search };
        }

        var transport = new PageSequenceTransport(payloads);
        var (manager, client) = CreateManager<Route4MeManagerV5>(transport, AddressBookAuthority);

        int Execute()
        {
            transport.Reset();
            for (var index = 0; index < requests.Length; index++)
            {
                var page = manager.GetAddressBookContactsPaginated(requests[index], out var error);
                if (transport.RequestCount != index + 1)
                    throw new InvalidOperationException("The offline address book must send one GET per requested page.");
                if (error != null || page is null || page.Results is not { Length: 1 } contacts ||
                    page.Total != size || page.CurrentPage != index + 1 || page.LastPage != size || page.PerPage != 1 ||
                    contacts[0] is not { } contact || (int?)contact["address_id"] != firstId + index)
                    throw new InvalidOperationException("The offline address book returned an unexpected page or contact.");
            }
            return transport.RequestCount;
        }

        void Verify()
        {
            var queries = new string[requests.Length];
            transport.CapturedQueries = queries;
            try
            {
                Execute();
            }
            finally
            {
                transport.CapturedQueries = null;
            }

            for (var index = 0; index < queries.Length; index++)
            {
                var query = HttpUtility.ParseQueryString(queries[index], Encoding.UTF8);
                if (query.Count != 5 || query["api_key"] != ApiKey || query["per_page"] != "1" ||
                    query["query"] != search || query["page"] != (index + 1).ToString(CultureInfo.InvariantCulture) ||
                    query.GetValues("fields") is not { } sentFields || !sentFields.SequenceEqual(fields))
                    throw new InvalidOperationException("The offline address book sent an unexpected page query or page order.");
            }
        }

        return new Workload(AddressBookPageSequenceName, "pages", size, Execute, size, Verify, Cleanup: client.Dispose);
    }

    private static Workload CreateRouteResequence(string name, int size, bool editAll)
    {
        var before = new Address[size];
        var after = new Address[size];
        var expectedLength = editAll ? size : 1;
        var expectedUpdates = new (int Id, int Sequence)[expectedLength];
        var updateIndex = 0;
        for (var id = 1; id <= size; id++)
        {
            var label = "Synthetic route stop " + id.ToString(CultureInfo.InvariantCulture);
            var edited = editAll || id == size;
            var sequence = edited ? id + size : id;
            before[id - 1] = CreateRouteStop(id, id, label);
            after[size - id] = CreateRouteStop(id, sequence, label);
            if (edited)
                expectedUpdates[updateIndex++] = (id, sequence);
        }

        var initial = new DataObjectRoute { RouteId = RouteId, ApprovedForExecution = false };
        var changed = new DataObjectRoute { RouteId = RouteId, ApprovedForExecution = false };
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            route_id = RouteId,
            approved_for_execution = false,
            addresses = after.Select(stop => new
            {
                route_destination_id = stop.RouteDestinationId,
                sequence_no = stop.SequenceNo,
                address = stop.AddressString,
                is_depot = stop.IsDepot
            }).ToArray()
        });
        var expectedChecksum = RouteStopChecksum(after);
        var expectedQuery = new Dictionary<string, string[]> { ["route_id"] = new[] { RouteId } };
        var transport = new FixtureTransport(RouteAuthority, RoutePath, payload, HttpMethod.Put);
        var (manager, client) = CreateManager<Route4MeManager>(transport, RouteAuthority, apiKey: null);

        DataObjectRoute Resequence()
        {
            initial.Addresses = before;
            changed.Addresses = after;
            var previousRequests = transport.RequestCount;
            transport.RecordExecution();
            var result = manager.UpdateRoute(changed, initial, out var error);
            if (transport.RequestCount != previousRequests + 1)
                throw new InvalidOperationException("The offline route resequence must send one PUT per execution.");
            if (!string.IsNullOrEmpty(error) || result is null || result.Addresses is null || result.RouteId != RouteId)
                throw new InvalidOperationException("The offline route resequence returned an unexpected response.");
            return result;
        }

        return new Workload(name, "stops", size, () => RouteStopChecksum(Resequence().Addresses),
            expectedChecksum, () =>
            {
                transport.Verify(expectedQuery);
                transport.CaptureNextRequestBody();
                var result = Resequence();
                transport.Verify(expectedQuery);
                var body = transport.CapturedRequestBody
                    ?? throw new InvalidOperationException("The offline route resequence did not send a request body.");
                VerifyRouteResequence(body, expectedUpdates, result, after);
            }, Cleanup: client.Dispose);
    }

    private static Workload CreateRouteDuplicatePrecedence(int size)
    {
        var uniqueCount = (size + 1) / 2;
        var before = new Address[size];
        var after = new Address[size];
        for (var index = 0; index < uniqueCount; index++)
        {
            int? id = index == 0 ? null : index;
            var label = "Synthetic route stop " + (index + 1).ToString(CultureInfo.InvariantCulture);
            before[index] = CreateRouteStop(id, index + 1, label);
            after[index] = CreateRouteStop(id, index + 1, label);
            before[index].Alias = RetainedStopAlias;
            after[index].Alias = RetainedStopAlias;
        }
        for (var index = uniqueCount; index < size; index++)
        {
            var first = before[size - index - 1];
            before[index] = CreateRouteStop(first.RouteDestinationId, size + index + 1, first.AddressString);
            after[index] = CreateRouteStop(first.RouteDestinationId, size + index + 2, first.AddressString);
            before[index].Alias = "Ignored initial duplicate";
            after[index].Alias = "Ignored changed duplicate";
        }

        var initial = new DataObjectRoute { RouteId = RouteId };
        var changed = new DataObjectRoute { RouteId = RouteId };
        var attemptedAcquisitions = 0;
        var transport = new FixtureTransport(RouteAuthority, RoutePath, Array.Empty<byte>());
        var (manager, client) = CreateManager<Route4MeManager>(transport, RouteAuthority, apiKey: null, beforeAcquire: () =>
        {
            attemptedAcquisitions++;
            throw new InvalidOperationException("Route duplicate comparison must not acquire a transport.");
        });
        var expectedChecksum = RouteStopChecksum(before[..uniqueCount]);

        return new Workload(RouteDuplicatePrecedenceName, "input stops", size, () =>
        {
            initial.Addresses = before;
            changed.Addresses = after;
            var result = manager.UpdateRoute(changed, initial, out var error);
            if (attemptedAcquisitions != 0 || !ReferenceEquals(result, initial) || !string.IsNullOrEmpty(error))
                throw new InvalidOperationException("The offline route comparison did not return the initial route without requests.");
            return RouteStopChecksum(initial.Addresses);
        }, expectedChecksum, () =>
        {
            VerifyRetainedRouteStops(initial.Addresses, before, uniqueCount);
            VerifyRetainedRouteStops(changed.Addresses, after, uniqueCount);
        }, Cleanup: client.Dispose);
    }

    private static void VerifyRetainedRouteStops(Address[] actual, Address[] input, int uniqueCount)
    {
        if (actual.Length != uniqueCount)
            throw new InvalidOperationException("The offline route comparison retained an unexpected number of stops.");
        for (var index = 0; index < uniqueCount; index++)
        {
            var stop = actual[index];
            int? expectedId = index == 0 ? null : index;
            var expectedLabel = "Synthetic route stop " + (index + 1).ToString(CultureInfo.InvariantCulture);
            if (!ReferenceEquals(stop, input[index]) || stop.RouteDestinationId != expectedId
                || stop.SequenceNo != index + 1 || stop.Alias != RetainedStopAlias || stop.AddressString != expectedLabel)
                throw new InvalidOperationException("The offline route comparison changed a first stop or its order.");
        }
    }

    private static Address CreateRouteStop(int? id, int sequence, string label) => new()
    {
        RouteDestinationId = id, SequenceNo = sequence, AddressString = label, IsDepot = id == 1
    };

    private static int RouteStopChecksum(Address[] stops)
    {
        var checksum = stops.Length;
        foreach (var stop in stops)
        {
            checksum = AppendId(checksum, stop.RouteDestinationId ?? -1);
            checksum = AppendId(checksum, stop.SequenceNo ?? -1);
        }
        return checksum;
    }

    private static void VerifyRouteResequence(string body, (int Id, int Sequence)[] expectedUpdates,
        DataObjectRoute result, Address[] expectedStops)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var updates = root.GetProperty("addresses");
        if (root.EnumerateObject().Count() != 1 || updates.GetArrayLength() != expectedUpdates.Length)
            throw new InvalidOperationException("The offline route resequence sent unexpected update fields.");

        var index = 0;
        foreach (var update in updates.EnumerateArray())
        {
            var expected = expectedUpdates[index++];
            if (update.EnumerateObject().Count() != 2 || update.GetProperty("route_destination_id").GetInt32() != expected.Id
                || update.GetProperty("sequence_no").GetInt32() != expected.Sequence)
                throw new InvalidOperationException("The offline route resequence changed an update row or its order.");
        }

        if (result.ApprovedForExecution || result.Addresses.Length != expectedStops.Length)
            throw new InvalidOperationException("The offline route resequence changed the route approval or stop count.");
        for (index = 0; index < expectedStops.Length; index++)
        {
            var actual = result.Addresses[index];
            var expected = expectedStops[index];
            if (actual.RouteDestinationId != expected.RouteDestinationId || actual.SequenceNo != expected.SequenceNo
                || actual.AddressString != expected.AddressString || actual.IsDepot != expected.IsDepot)
                throw new InvalidOperationException("The offline route resequence changed a response stop or its order.");
        }
    }

    private static int AppendId(int checksum, int id) => unchecked(checksum * 31 + id);

    private static (T Manager, HttpClient Client) CreateManager<T>(HttpMessageHandler transport, string authority,
        string? apiKey = ApiKey, Action? beforeAcquire = null)
        where T : class
    {
        var client = new HttpClient(transport);
        try
        {
            client.BaseAddress = new Uri(authority);

            // Bind the same internal holder factory used by SDK tests without changing the SDK assembly.
            var manager = typeof(T);
            var holder = manager.Assembly.GetType("Route4MeSDKLibrary.HttpClientHolder", throwOnError: true)!;
            var factory = typeof(Func<,>).MakeGenericType(typeof(string), holder);
            var managerConstructor = manager.GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null,
                new[] { typeof(string), factory }, null)
                ?? throw new InvalidOperationException("The SDK's offline transport constructor is unavailable.");
            var holderConstructor = holder.GetConstructor(new[] { typeof(HttpClient), typeof(string) })
                ?? throw new InvalidOperationException("The SDK's offline transport holder is unavailable.");
            var exceptionConstructor = typeof(InvalidOperationException).GetConstructor(new[] { typeof(string) })!;
            var requestedAuthority = Expression.Parameter(typeof(string), "authority");
            Expression bind = Expression.Condition(
                Expression.Equal(requestedAuthority, Expression.Constant(authority)),
                Expression.New(holderConstructor, Expression.Constant(client), Expression.Constant("offline-baseline.invalid")),
                Expression.Throw(Expression.New(exceptionConstructor,
                    Expression.Constant("The SDK requested an unexpected offline authority.")), holder));
            if (beforeAcquire != null)
                bind = Expression.Block(Expression.Invoke(Expression.Constant(beforeAcquire)), bind);
            var acquire = Expression.Lambda(factory, bind, requestedAuthority).Compile();
            return ((T)managerConstructor.Invoke(new object?[] { apiKey, acquire }), client);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private sealed class PageSequenceTransport(byte[][] payloads) : HttpMessageHandler
    {
        internal int RequestCount { get; private set; }
        internal string[]? CapturedQueries { private get; set; }

        internal void Reset() => RequestCount = 0;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = RequestCount++;
            if (request.RequestUri is not { IsAbsoluteUri: true } uri || request.Method != HttpMethod.Get ||
                uri.GetLeftPart(UriPartial.Authority) != AddressBookAuthority || uri.AbsolutePath != AddressBookPath ||
                uri.Fragment.Length != 0 || request.Content != null || request.Headers.Authorization != null ||
                index >= payloads.Length)
                throw new InvalidOperationException("The SDK made an unexpected offline address book request.");

            if (CapturedQueries is { } queries)
                queries[index] = uri.Query;
            var content = new StreamContent(new MemoryStream(payloads[index], writable: false));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    private sealed class FixtureTransport(string authority, string path, byte[] payload, HttpMethod? method = null)
        : HttpMessageHandler
    {
        private readonly HttpMethod expectedMethod = method ?? HttpMethod.Get;
        private int executions;
        private int requests;
        private string? firstQuery;
        private bool changedQuery;
        private bool captureNextBody;

        internal string Authority { get; } = authority;
        internal int RequestCount => requests;
        internal string? CapturedRequestBody { get; private set; }

        internal void RecordExecution() => executions++;

        internal void CaptureNextRequestBody()
        {
            CapturedRequestBody = null;
            captureNextBody = true;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hasExpectedContent = expectedMethod == HttpMethod.Put
                ? request.Content?.Headers.ContentType?.MediaType == "application/json"
                : request.Content is null;
            if (request.RequestUri is not { IsAbsoluteUri: true } uri || request.Method != expectedMethod
                || uri.GetLeftPart(UriPartial.Authority) != Authority || uri.AbsolutePath != path
                || uri.Fragment.Length != 0 || !hasExpectedContent || request.Headers.Authorization != null)
                throw new InvalidOperationException("The SDK made an unexpected offline request.");

            requests++;
            var query = uri.Query;
            firstQuery ??= query;
            changedQuery |= firstQuery != query;
            return captureNextBody
                ? CaptureBodyAndRespond(request.Content!, cancellationToken)
                : Task.FromResult(CreateResponse());
        }

        private async Task<HttpResponseMessage> CaptureBodyAndRespond(HttpContent content, CancellationToken cancellationToken)
        {
            captureNextBody = false;
            CapturedRequestBody = await content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return CreateResponse();
        }

        private HttpResponseMessage CreateResponse()
        {
            var content = new StreamContent(new MemoryStream(payload, writable: false));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }

        internal void Verify(IReadOnlyDictionary<string, string[]> expectedQuery)
        {
            if (requests == 0 || requests != executions || changedQuery)
                throw new InvalidOperationException("The offline workload did not send one consistent request per execution.");

            var query = HttpUtility.ParseQueryString(firstQuery!, Encoding.UTF8);
            if (query.Count != expectedQuery.Count)
                throw new InvalidOperationException("The offline workload sent unexpected query parameters.");
            foreach (var pair in expectedQuery)
            {
                if (query.GetValues(pair.Key) is not { } actual || !actual.SequenceEqual(pair.Value))
                    throw new InvalidOperationException("The offline workload sent an unexpected query value.");
            }
        }
    }
}
