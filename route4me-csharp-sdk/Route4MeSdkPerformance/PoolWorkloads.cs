using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Route4MeSDK;

namespace Route4MeSdkPerformance;

internal static class PoolWorkloads
{
    private const int WorkerCount = 4;
    private const string SharedSerial = "pool.shared.serial";
    private const string SharedParallel = "pool.shared.parallel";
    private const string DistinctSerial = "pool.distinct.serial";
    private const string DistinctParallel = "pool.distinct.parallel";

    private static readonly string[] DistinctOrigins =
    {
        "https://127.0.0.1:43181",
        "https://127.0.0.1:43182",
        "https://127.0.0.1:43183",
        "https://127.0.0.1:43184"
    };

    private static readonly string[] SharedOrigin = { DistinctOrigins[0] };
    private static readonly Lazy<PoolBinding> Binding = new(BindPool);
    private static readonly ParallelOptions ParallelOptions = new()
    {
        MaxDegreeOfParallelism = WorkerCount,
        TaskScheduler = TaskScheduler.Default
    };

    internal static IEnumerable<Workload> Create(int size, string? name = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        if (name == null || name == SharedSerial)
            yield return CreateWorkload(SharedSerial, size, SharedOrigin, parallel: false);
        if (name == null || name == SharedParallel)
            yield return CreateWorkload(SharedParallel, size, SharedOrigin, parallel: true);
        if (name == null || name == DistinctSerial)
            yield return CreateWorkload(DistinctSerial, size, DistinctOrigins, parallel: false);
        if (name == null || name == DistinctParallel)
            yield return CreateWorkload(DistinctParallel, size, DistinctOrigins, parallel: true);
    }

    private static Workload CreateWorkload(string name, int size, string[] origins, bool parallel)
    {
        var binding = Binding.Value;
        var fixture = new PoolFixture(binding, origins);
        try
        {
            var acquire = binding.Acquire;
            var perWorker = size / WorkerCount;
            var remainder = size % WorkerCount;
            var completed = new int[WorkerCount];

            void RunPartition(int partition)
            {
                var origin = origins[partition % origins.Length];
                var count = perWorker + (partition < remainder ? 1 : 0);
                var acquired = 0;
                for (; acquired < count; acquired++)
                    acquire(origin).Dispose();
                completed[partition] = acquired;
            }

            Action<int> runPartition = RunPartition;
            int Execute()
            {
                if (parallel)
                    Parallel.For(0, WorkerCount, ParallelOptions, runPartition);
                else
                    for (var partition = 0; partition < WorkerCount; partition++)
                        runPartition(partition);

                var total = 0;
                foreach (var count in completed)
                    total += count;
                return total;
            }

            return new Workload(name, "acquisitions", size, Execute, size, fixture.Verify, Cleanup: fixture.Dispose);
        }
        catch
        {
            fixture.Dispose();
            throw;
        }
    }

    private static PoolBinding BindPool()
    {
        var manager = typeof(Route4MeManager).Assembly.GetType(
            "Route4MeSDKLibrary.HttpClientHolderManager", throwOnError: true)!;
        var acquire = manager.GetMethod("AcquireHttpClientHolder", BindingFlags.Public | BindingFlags.Static,
            null, new[] { typeof(string) }, null)
            ?? throw new InvalidOperationException("The SDK's pool acquisition method is unavailable.");
        var client = acquire.ReturnType.GetProperty("HttpClient", BindingFlags.Public | BindingFlags.Instance)
            ?? throw new InvalidOperationException("The SDK's holder client property is unavailable.");

        var origin = Expression.Parameter(typeof(string), "origin");
        var acquireLease = Expression.Lambda<Func<string, IDisposable>>(
            Expression.Convert(Expression.Call(acquire, origin), typeof(IDisposable)), origin).Compile();

        var lease = Expression.Parameter(typeof(IDisposable), "lease");
        var readClient = Expression.Lambda<Func<IDisposable, HttpClient>>(
            Expression.Property(Expression.Convert(lease, acquire.ReturnType), client), lease).Compile();

        return new PoolBinding(acquireLease, readClient);
    }

    private sealed record PoolBinding(Func<string, IDisposable> Acquire, Func<IDisposable, HttpClient> ReadClient);

    private sealed class PoolFixture : IDisposable
    {
        private readonly PoolBinding binding;
        private readonly string[] origins;
        private readonly HttpClient[] clients;
        private IDisposable?[]? anchors;

        internal PoolFixture(PoolBinding binding, string[] origins)
        {
            this.binding = binding;
            this.origins = origins;
            clients = new HttpClient[origins.Length];
            var leases = new IDisposable?[origins.Length];
            anchors = leases;

            try
            {
                for (var index = 0; index < origins.Length; index++)
                {
                    var anchor = binding.Acquire(origins[index]);
                    leases[index] = anchor;
                    clients[index] = binding.ReadClient(anchor);
                }
                Verify();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Verify()
        {
            for (var index = 0; index < origins.Length; index++)
            {
                using var probe = binding.Acquire(origins[index]);
                var client = binding.ReadClient(probe);
                var address = client.BaseAddress;
                if (!ReferenceEquals(client, clients[index]) || address == null || !address.IsLoopback
                    || address.GetLeftPart(UriPartial.Authority) != origins[index])
                    throw new InvalidOperationException("The SDK pool did not reuse the client for its loopback origin.");

                for (var earlier = 0; earlier < index; earlier++)
                    if (ReferenceEquals(client, clients[earlier]))
                        throw new InvalidOperationException("The SDK pool shared a client across distinct origins.");
            }
        }

        public void Dispose()
        {
            // Release these leases. The SDK owns the cached clients and their expiry.
            var owned = Interlocked.Exchange(ref anchors, null);
            if (owned == null)
                return;
            foreach (var anchor in owned)
                anchor?.Dispose();
        }
    }
}
