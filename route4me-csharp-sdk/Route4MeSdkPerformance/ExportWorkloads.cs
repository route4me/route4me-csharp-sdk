using System.Linq.Expressions;
using System.Net;
using System.Reflection;
using System.Text.Json;
using Route4MeSDK;

namespace Route4MeSdkPerformance;

internal static class ExportWorkloads
{
    private const string SeekableName = "export.route-seekable";
    private const string NonseekableName = "export.route-nonseekable";
    private const string RouteId = "00000000000000000000000000000001";
    private const string FixtureKey = "offline-fixture";
    private const string ExportUrl = "https://wh.route4me.com/modules/api/v5.0/route-export/" + RouteId + "/export";

    internal static IEnumerable<Workload> Create(int size, string? name = null)
    {
        if (name is not (null or SeekableName or NonseekableName))
            yield break;

        var payload = new byte[checked(size * 1024)];
        new Random(104729).NextBytes(payload);
        if (name is null or SeekableName)
            yield return CreateWorkload(SeekableName, size, payload, seekable: true);
        if (name is null or NonseekableName)
            yield return CreateWorkload(NonseekableName, size, payload, seekable: false);
    }

    private static Workload CreateWorkload(string name, int size, byte[] payload, bool seekable)
    {
        var transport = new ExportTransport(payload, seekable);
        var client = new HttpClient(transport);
        try
        {
            var manager = CreateManager(client);
            byte[]? lastExport = null;
            var executions = 0;

            int Execute()
            {
                executions++;
                lastExport = null;
                lastExport = manager.ExportRoute(RouteId, out var error);
                if (lastExport is null || error is not null)
                    throw new InvalidOperationException("The offline route export returned an unexpected response.");
                return lastExport.Length;
            }

            void Verify()
            {
                transport.Verify(executions);
                if (lastExport is null || !lastExport.AsSpan().SequenceEqual(payload))
                    throw new InvalidOperationException("The offline route export did not preserve the response bytes.");
            }

            return new Workload(name, "KiB", size, Execute, payload.Length, Verify, Cleanup: client.Dispose);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static Route4MeManagerV5 CreateManager(HttpClient client)
    {
        // Use the export-specific client seam exercised by the SDK's route export tests.
        var managerType = typeof(Route4MeManagerV5);
        var holder = managerType.Assembly.GetType("Route4MeSDKLibrary.HttpClientHolder", throwOnError: true)!;
        var factory = typeof(Func<,>).MakeGenericType(typeof(string), holder);
        var managerConstructor = managerType.GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null,
            new[] { typeof(string), factory, typeof(HttpClient), typeof(HttpClient), typeof(HttpClient) }, null)
            ?? throw new InvalidOperationException("The SDK's offline export constructor is unavailable.");
        var origin = Expression.Parameter(typeof(string), "origin");
        var failure = typeof(InvalidOperationException).GetConstructor(new[] { typeof(string) })!;
        var acquire = Expression.Lambda(factory, Expression.Throw(Expression.New(failure,
            Expression.Constant("The offline export must use the supplied client.")), holder), origin).Compile();
        return (Route4MeManagerV5)managerConstructor.Invoke(new object?[] { FixtureKey, acquire, null, client, null });
    }

    private sealed class ExportTransport : HttpMessageHandler
    {
        private readonly byte[] payload;
        private readonly bool seekable;
        private readonly Action recordDisposal;
        private int requests;
        private int disposals;
        private string? firstBody;

        internal ExportTransport(byte[] payload, bool seekable)
        {
            this.payload = payload;
            this.seekable = seekable;
            recordDisposal = () => disposals++;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = request.Content;
            if (request.RequestUri is not { IsAbsoluteUri: true } uri || uri.AbsoluteUri != ExportUrl ||
                request.Method != HttpMethod.Post || content is null || content.Headers.ContentType?.MediaType != "application/json" ||
                request.Headers.Authorization is not { Scheme: "Bearer", Parameter: FixtureKey })
                throw new InvalidOperationException("The SDK made an unexpected offline route export request.");

            requests++;
            firstBody ??= await content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var stream = new ExportStream(payload, seekable, recordDisposal);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) };
        }

        internal void Verify(int executions)
        {
            if (requests == 0 || requests != executions || disposals != requests || firstBody is null)
                throw new InvalidOperationException("The offline route export did not send and dispose one response per execution.");

            using var body = JsonDocument.Parse(firstBody);
            if (body.RootElement.EnumerateObject().Count() != 2 ||
                body.RootElement.GetProperty("format").GetString() != "csv" ||
                !body.RootElement.GetProperty("all_custom_fields").GetBoolean())
                throw new InvalidOperationException("The offline route export changed the default request body.");
        }
    }

    private sealed class ExportStream(byte[] payload, bool seekable, Action recordDisposal) : Stream
    {
        private readonly MemoryStream source = new(payload, writable: false);
        private bool disposed;

        public override bool CanRead => source.CanRead;
        public override bool CanSeek => seekable && source.CanSeek;
        public override bool CanWrite => false;
        public override long Length => seekable ? source.Length : throw new NotSupportedException();

        public override long Position
        {
            get => seekable ? source.Position : throw new NotSupportedException();
            set
            {
                if (!seekable)
                    throw new NotSupportedException();
                source.Position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => source.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => source.Read(buffer);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            source.ReadAsync(buffer, offset, count, cancellationToken);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            source.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) =>
            seekable ? source.Seek(offset, origin) : throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                source.Dispose();
                recordDisposal();
            }
            base.Dispose(disposing);
        }
    }
}
