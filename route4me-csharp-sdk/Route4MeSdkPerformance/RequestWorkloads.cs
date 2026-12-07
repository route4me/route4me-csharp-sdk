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
    private const string AddressBookReadName = "request.address-book-page";

    internal static IEnumerable<Workload> Create(int size, string? name = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        if (name != null && name != RouteReadName && name != AddressBookReadName)
            yield break;

        var expected = size;
        foreach (var id in Enumerable.Range(1, size))
            expected = AppendId(expected, id);

        if (name == null || name == RouteReadName)
            yield return CreateRouteRead(size, expected);
        if (name == null || name == AddressBookReadName)
            yield return CreateAddressBookRead(size, expected);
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
        var (manager, client) = CreateManager<Route4MeManager>(transport);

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
        var (manager, client) = CreateManager<Route4MeManagerV5>(transport);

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

    private static int AppendId(int checksum, int id) => unchecked(checksum * 31 + id);

    private static (T Manager, HttpClient Client) CreateManager<T>(FixtureTransport transport) where T : class
    {
        var client = new HttpClient(transport);
        try
        {
            client.BaseAddress = new Uri(transport.Authority);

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
            var authority = Expression.Parameter(typeof(string), "authority");
            var bind = Expression.Condition(
                Expression.Equal(authority, Expression.Constant(transport.Authority)),
                Expression.New(holderConstructor, Expression.Constant(client), Expression.Constant("offline-baseline.invalid")),
                Expression.Throw(Expression.New(exceptionConstructor,
                    Expression.Constant("The SDK requested an unexpected offline authority.")), holder));
            var acquire = Expression.Lambda(factory, bind, authority).Compile();
            return ((T)managerConstructor.Invoke(new object[] { ApiKey, acquire }), client);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private sealed class FixtureTransport(string authority, string path, byte[] payload) : HttpMessageHandler
    {
        private int executions;
        private int requests;
        private string? firstQuery;
        private bool changedQuery;

        internal string Authority { get; } = authority;

        internal void RecordExecution() => executions++;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.RequestUri is not { IsAbsoluteUri: true } uri || request.Method != HttpMethod.Get
                || uri.GetLeftPart(UriPartial.Authority) != Authority || uri.AbsolutePath != path
                || uri.Fragment.Length != 0 || request.Content != null || request.Headers.Authorization != null)
                throw new InvalidOperationException("The SDK made an unexpected offline request.");

            requests++;
            var query = uri.Query;
            firstQuery ??= query;
            changedQuery |= firstQuery != query;
            var content = new StreamContent(new MemoryStream(payload, writable: false));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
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
