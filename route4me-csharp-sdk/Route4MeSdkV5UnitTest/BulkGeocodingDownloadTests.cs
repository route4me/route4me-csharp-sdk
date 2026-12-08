using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Route4MeSDK.FastProcessing;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class BulkGeocodingDownloadTests
    {
        [Fact]
        public async Task AwaitsAllPagesWithoutBlockingAndPreservesOrder()
        {
            var socket = new FixtureSocket();
            var processor = CreateProcessor(socket);
            var read = processor.DownloadGeocodedAddressesAsync("batch-one", 101);
            Assert.False(read.IsCompleted);
            Assert.True((bool)socket.Sent.Single().Item2["force_restart"]);

            socket.Progress(101, 100);
            Assert.Single(socket.Sent);
            socket.Progress(101, 101);
            socket.Progress(101, 101);
            Assert.Equal(2, socket.Sent.Count);
            Assert.Equal(0, (int)socket.Sent[1].Item2["from_index"]);
            socket.Addresses(Enumerable.Range(1, 100).ToArray());
            Assert.False(read.IsCompleted);
            Assert.Equal(100, (int)socket.Sent[2].Item2["from_index"]);
            socket.Addresses(101);

            Assert.Equal(Enumerable.Range(1, 101), (await read).Select(address => address.Priority));
            Assert.All(socket.Sent, item => Assert.Equal("batch-one", (string)item.Item2["temporary_addresses_storage_id"]));
            Assert.Equal(3, socket.Sent.Count);
            Assert.True(socket.Disposed);
        }

        [Fact]
        public async Task ConcurrentBatchesKeepIndependentCountsSocketsAndLists()
        {
            var first = new FixtureSocket();
            var second = new FixtureSocket();
            var processor = CreateProcessor(first, second);
            var a = processor.DownloadGeocodedAddressesAsync("a", 0);
            var b = processor.DownloadGeocodedAddressesAsync("b", 1);
            first.Progress(2, 2);
            second.Progress(1, 1);
            first.Addresses(1);
            second.Addresses(3);
            var secondRows = await b;
            Assert.Equal(3, Assert.Single(secondRows).Priority);
            Assert.False(a.IsCompleted);
            first.Addresses(2);
            Assert.Equal(new[] {1, 2}, (await a).Select(address => address.Priority));
            second.Addresses(4);
            Assert.Single(secondRows);
        }

        [Theory]
        [InlineData("error")]
        [InlineData("reconnect_failed")]
        [InlineData("disconnect")]
        public async Task SocketFailureFaultsAndDisposesOnlyItsOperation(string eventName)
        {
            var socket = new FixtureSocket();
            var read = CreateProcessor(socket).DownloadGeocodedAddressesAsync("a", 1);
            socket.Raise(eventName, "io server disconnect");
            await Assert.ThrowsAsync<IOException>(() => read);
            Assert.True(socket.Disposed);
        }

        [Fact]
        public async Task InvalidChunkCompletesTheTaskWithAnError()
        {
            var socket = new FixtureSocket();
            var read = CreateProcessor(socket).DownloadGeocodedAddressesAsync("a", 1);
            socket.Progress(1, 1);
            socket.Addresses(1, 2);
            await Assert.ThrowsAsync<InvalidDataException>(() => read);
            Assert.True(socket.Disposed);
        }

        [Fact]
        public async Task ServerCanReportAnEmptyBatch()
        {
            var socket = new FixtureSocket();
            var read = CreateProcessor(socket).DownloadGeocodedAddressesAsync("a", 0);
            socket.Progress(0, 0);
            Assert.Empty(await read);
            Assert.Single(socket.Sent);
        }

        [Fact]
        public async Task LegacyEntryWaitsForChunkEventBeforeReturning()
        {
            var socket = new FixtureSocket();
            var processor = CreateProcessor(socket);
            int observed = 0;
            processor.AddressesChunkGeocoded += (sender, args) => observed = Assert.Single(args.lsAddressesChunkGeocoded).Priority;
            var read = Task.Run(() => processor.downloadGeocodedAddresses("legacy", 1));
            Assert.Same(socket.Submitted.Task, await Task.WhenAny(socket.Submitted.Task, Task.Delay(TimeSpan.FromSeconds(5))));
            Assert.False(read.IsCompleted);
            processor.download(0);
            Assert.Equal(0, (int)socket.Sent.Last().Item2["from_index"]);
            socket.Progress(1, 1);
            socket.Addresses(7);
            Assert.Same(read, await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(5))));
            await read;
            Assert.Equal(7, observed);
            Assert.True(socket.Disposed);
        }

        private static FastBulkGeocoding CreateProcessor(params FixtureSocket[] sockets)
        {
            var available = new Queue<FixtureSocket>(sockets);
            return new FastBulkGeocoding("fixture", _ => throw new InvalidOperationException(), () => available.Dequeue());
        }

        private sealed class FixtureSocket : IGeocodingSocket
        {
            private readonly Dictionary<string, Action<object>> listeners = new Dictionary<string, Action<object>>();
            internal readonly List<Tuple<string, JObject>> Sent = new List<Tuple<string, JObject>>();
            internal readonly TaskCompletionSource<bool> Submitted =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal bool Disposed { get; private set; }

            public void On(string name, Action<object> listener) { listeners.Add(name, listener); }
            public void On(string name, Action listener) { listeners.Add(name, _ => listener()); }
            public void Connect() { }

            public void Emit(string name, object value)
            {
                var payload = (JObject)((List<object>)value).Single();
                Sent.Add(Tuple.Create(name, payload));
                if (name == "geocode") Submitted.TrySetResult(true);
            }

            internal void Raise(string name, object value) { listeners[name](value); }
            internal void Progress(int total, int done)
            {
                Raise("geocode_progress", new JObject { ["total"] = total, ["done"] = done });
            }

            internal void Addresses(params int[] priorities)
            {
                Raise("addresses_bulk", new JArray(priorities.Select(value => new JObject { ["priority"] = value })));
            }

            public void Dispose() { Disposed = true; }
        }
    }
}
