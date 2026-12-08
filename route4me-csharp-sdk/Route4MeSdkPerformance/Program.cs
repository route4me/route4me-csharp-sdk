using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;
using Route4MeSDK;

namespace Route4MeSdkPerformance;

internal sealed record Workload(
    string Name, string Unit, int Size, Func<int> Execute, int Expected,
    Action? Verify = null, Action? Cleanup = null) : IDisposable
{
    public void Dispose() => Cleanup?.Invoke();
}

internal static class Program
{
    private static readonly int[] Sizes = { 1, 32, 256 };
    private const int WarmupBatches = 4;
    private const int SampleBatches = 15;
    private const string LegacyClientWorkload = "initialization.legacy-clients";
    private const string V5ClientWorkload = "initialization.v5-clients";

    internal static int Main(string[] args)
    {
        try
        {
            if (args is ["--verify"])
            {
                VerifyWorkloads();
                return 0;
            }

            if (args is ["--measure", var name, var size, var iterations, var revision] &&
                int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out var rowCount) &&
                Sizes.Contains(rowCount) &&
                int.TryParse(iterations, NumberStyles.None, CultureInfo.InvariantCulture, out var iterationCount) &&
                iterationCount is >= 1 and <= 10000 && IsRevision(revision))
            {
                WriteJson(MeasureWorkload(name, rowCount, iterationCount, revision, firstRequest: false));
                return 0;
            }

            if (args is ["--first-request", var requestName, var requestSize, var requestRevision] &&
                int.TryParse(requestSize, NumberStyles.None, CultureInfo.InvariantCulture, out var requestRows) &&
                Sizes.Contains(requestRows) && IsRevision(requestRevision))
            {
                WriteJson(MeasureWorkload(requestName, requestRows, 1, requestRevision, firstRequest: true));
                return 0;
            }

            if (args is ["--cold-start", var coldRevision] && IsRevision(coldRevision))
            {
                WriteJson(MeasureColdStart(coldRevision, "legacy"));
                return 0;
            }

            if (args is ["--cold-start", var client, var clientRevision] &&
                (client is "legacy" or "v5") && IsRevision(clientRevision))
            {
                WriteJson(MeasureColdStart(clientRevision, client));
                return 0;
            }

            Console.Error.WriteLine("Usage: --verify | --measure <workload> <1|32|256> <iterations> <commit-sha> | --first-request <request workload> <1|32|256> <commit-sha> | --cold-start [legacy|v5] <commit-sha>");
            return 2;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static bool IsRevision(string revision) =>
        Regex.IsMatch(revision, @"\A[0-9a-f]{40}\z", RegexOptions.CultureInvariant);

    private static IEnumerable<Workload> CreateWorkloads(int size, string? name = null) =>
        RequestWorkloads.Create(size, name)
            .Concat(RequestWorkloads.CreatePageSequences(size, name))
            .Concat(RequestWorkloads.CreateRouteComparisons(size, name))
            .Concat(DataWorkloads.Create(size, name))
            .Concat(SerializationWorkloads.Create(size, name))
            .Concat(CreateClientWorkloads(size, name))
            .Concat(ImportWorkloads.Create(size, name))
            .Concat(PoolWorkloads.Create(size, name))
            .Concat(ExportWorkloads.Create(size, name));

    private static void VerifyWorkloads()
    {
        RequirePublishedAsset();
        GC.KeepAlive(ConstructClient());
        GC.KeepAlive(ConstructV5Client());
        var count = 0;
        foreach (var size in Sizes)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var fixture in CreateWorkloads(size))
            {
                using var workload = fixture;
                if (workload.Size != size || !names.Add(workload.Name))
                    throw new InvalidOperationException("A workload has an invalid size or duplicate name.");

                ExecuteBatch(workload, 1);
                workload.Verify?.Invoke();
                ExecuteBatch(workload, 1);
                workload.Verify?.Invoke();
                count++;
            }

            if (names.Count == 0)
                throw new InvalidOperationException($"No workloads were declared for size {size}.");
        }

        Console.WriteLine($"Verified {count} synthetic workload and size combinations. Both SDK managers constructed successfully.");
    }

    private static object MeasureWorkload(string name, int size, int iterations, string revision, bool firstRequest)
    {
        RequirePublishedAsset();
        using var workload = (firstRequest ? RequestWorkloads.Create(size, name) : CreateWorkloads(size, name)).FirstOrDefault()
            ?? throw new ArgumentException("Unknown workload. See the performance harness README.");
        var warmups = firstRequest ? 0 : WarmupBatches;
        var samples = new Sample[firstRequest ? 1 : SampleBatches];

        using var process = Process.GetCurrentProcess();
        if (warmups != 0)
        {
            for (var warmup = 0; warmup < warmups; warmup++)
                ExecuteBatch(workload, iterations);
            workload.Verify?.Invoke();
        }

        for (var sample = 0; sample < samples.Length; sample++)
        {
            var cpuBefore = process.TotalProcessorTime;
            var before = ObserveGc();
            var started = Stopwatch.GetTimestamp();
            ExecuteBatch(workload, iterations);
            var elapsed = Stopwatch.GetElapsedTime(started);
            var after = ObserveGc();
            samples[sample] = Difference(before, after, elapsed, process.TotalProcessorTime - cpuBefore);
        }

        process.Refresh();
        var workingSetPeak = process.PeakWorkingSet64;
        workload.Verify?.Invoke();
        return new
        {
            Revision = revision,
            Workload = workload.Name,
            Mode = firstRequest ? "first-request" : "steady-state",
            workload.Unit,
            workload.Size,
            IterationsPerSample = iterations,
            WarmupBatches = warmups,
            Environment = DescribeEnvironment(),
            ProcessLifetimePeakWorkingSetBytes = workingSetPeak,
            Samples = samples,
        };
    }

    private static object MeasureColdStart(string revision, string clientKind)
    {
        using var process = Process.GetCurrentProcess();
        var assembliesBefore = AppDomain.CurrentDomain.GetAssemblies();
        var cpuBefore = process.TotalProcessorTime;
        var before = ObserveGc();
        var started = Stopwatch.GetTimestamp();
        var client = clientKind == "v5" ? ConstructV5Client() : ConstructClient();
        var elapsed = Stopwatch.GetElapsedTime(started);
        var after = ObserveGc();
        var sample = Difference(before, after, elapsed, process.TotalProcessorTime - cpuBefore);
        var assembliesAfter = AppDomain.CurrentDomain.GetAssemblies();
        GC.KeepAlive(client);
        RequirePublishedAsset();
        process.Refresh();
        return new
        {
            Revision = revision,
            Workload = "first-client-construction",
            Mode = "cold-start",
            Client = clientKind,
            Unit = "client",
            Size = 1,
            IterationsPerSample = 1,
            WarmupBatches = 0,
            Environment = DescribeEnvironment(),
            NewlyLoadedAssemblies = assembliesAfter.Except(assembliesBefore)
                .Select(assembly => assembly.GetName().Name).OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            ProcessLifetimePeakWorkingSetBytes = process.PeakWorkingSet64,
            Samples = new[] { sample },
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object ConstructClient() => new Route4MeManager("offline-fixture");

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object ConstructV5Client() => new Route4MeManagerV5("offline-fixture");

    private static IEnumerable<Workload> CreateClientWorkloads(int size, string? name)
    {
        if (name is null or LegacyClientWorkload)
            yield return new Workload(LegacyClientWorkload, "clients", size,
                () => ConstructClients(size, ConstructClient), size);
        if (name is null or V5ClientWorkload)
            yield return new Workload(V5ClientWorkload, "clients", size,
                () => ConstructClients(size, ConstructV5Client), size);
    }

    private static int ConstructClients(int size, Func<object> construct)
    {
        var completed = 0;
        for (; completed < size; completed++)
            GC.KeepAlive(construct());
        return completed;
    }

    private static void ExecuteBatch(Workload workload, int iterations)
    {
        long checksum = 0;
        for (var iteration = 0; iteration < iterations; iteration++)
            checksum += workload.Execute();

        if (checksum != (long)workload.Expected * iterations)
            throw new InvalidOperationException($"Unexpected result in {workload.Name} for size {workload.Size}.");
    }

    private static void RequirePublishedAsset()
    {
        if (SdkTargetFramework() != ".NETStandard,Version=v2.0")
            throw new InvalidOperationException("The harness must consume the SDK's netstandard2.0 asset.");
    }

    private static string? SdkTargetFramework() =>
        typeof(Route4MeManager).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;

    private static object DescribeEnvironment() => new
    {
        RuntimeInformation.FrameworkDescription,
        RuntimeInformation.OSDescription,
        Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        ProcessorCount = Environment.ProcessorCount,
        GCSettings.IsServerGC,
        GcLatencyMode = GCSettings.LatencyMode.ToString(),
        SdkTargetFramework = SdkTargetFramework(),
        Stopwatch.Frequency,
        TieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
        ReadyToRun = Environment.GetEnvironmentVariable("DOTNET_ReadyToRun"),
#if DEBUG
        BuildConfiguration = "Debug",
#else
        BuildConfiguration = "Release",
#endif
    };

    private static GcObservation ObserveGc() => new(
        GC.GetTotalAllocatedBytes(precise: true),
        GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));

    private static Sample Difference(GcObservation before, GcObservation after, TimeSpan elapsed, TimeSpan cpuTime) => new(
        elapsed.TotalMilliseconds, cpuTime.TotalMilliseconds,
        after.AllocatedBytes - before.AllocatedBytes, after.Gen0Collections - before.Gen0Collections,
        after.Gen1Collections - before.Gen1Collections, after.Gen2Collections - before.Gen2Collections);

    private static void WriteJson(object report) => Console.WriteLine(JsonSerializer.Serialize(report));

    private readonly record struct GcObservation(
        long AllocatedBytes, int Gen0Collections, int Gen1Collections, int Gen2Collections);

    private readonly record struct Sample(
        double ElapsedMilliseconds, double CpuMilliseconds, long AllocatedBytes,
        int Gen0Collections, int Gen1Collections, int Gen2Collections);
}
