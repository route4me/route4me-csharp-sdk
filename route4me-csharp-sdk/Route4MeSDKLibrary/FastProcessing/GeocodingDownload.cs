using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK.DataTypes;
using Socket = Quobject.SocketIoClientDotNet.Client.Socket;

namespace Route4MeSDK.FastProcessing
{
    internal interface IGeocodingSocket : IDisposable
    {
        void On(string name, Action<object> listener);
        void On(string name, Action listener);
        void Connect();
        void Emit(string name, object value);
    }

    internal sealed class GeocodingSocket : IGeocodingSocket
    {
        private readonly Socket socket;

        internal GeocodingSocket(Socket socket) { this.socket = socket; }
        public void On(string name, Action<object> listener) { socket.On(name, data => listener(data)); }
        public void On(string name, Action listener) { socket.On(name, listener); }
        public void Connect() { socket.Connect(); }
        public void Emit(string name, object value) { socket.Emit(name, value); }
        public void Dispose() { socket.Off(); socket.Close(); }
    }

    internal sealed class GeocodingDownload
    {
        private readonly IGeocodingSocket socket;
        private readonly string storageId;
        private readonly object sync = new object();
        private readonly List<AddressGeocoded> addresses = new List<AddressGeocoded>();
        private readonly TaskCompletionSource<List<AddressGeocoded>> completion =
            new TaskCompletionSource<List<AddressGeocoded>>(TaskCreationOptions.RunContinuationsAsynchronously);
        private int expectedCount;
        private long nextPage;
        private bool started;

        internal GeocodingDownload(IGeocodingSocket socket, string storageId, int expectedCount)
        {
            this.socket = socket;
            this.storageId = storageId;
            this.expectedCount = expectedCount;
        }

        internal Task<List<AddressGeocoded>> Start()
        {
            socket.On(Socket.EVENT_ERROR, data => Fail(new IOException("Geocoding socket reported an error.")));
            socket.On(Socket.EVENT_RECONNECT_FAILED, () => Fail(new IOException("Geocoding socket could not reconnect.")));
            socket.On(Socket.EVENT_DISCONNECT, reason =>
            {
                if (Equals(reason, "io server disconnect"))
                    Fail(new IOException("Geocoding socket was closed by the server."));
            });
            socket.On("geocode_progress", data => Handle(() => ReceiveProgress(data)));
            socket.On("addresses_bulk", data => Handle(() => ReceiveAddresses(data)));
            socket.Emit("geocode", new List<object> { new JObject
            {
                ["temporary_addresses_storage_id"] = storageId,
                ["force_restart"] = true
            } });
            socket.Connect();
            return completion.Task;
        }

        private void Handle(Action update)
        {
            lock (sync)
            {
                if (completion.Task.IsCompleted) return;
                try { update(); }
                catch (Exception error) { completion.TrySetException(error); }
            }
        }

        private void Fail(Exception error)
        {
            lock (sync) completion.TrySetException(error);
        }

        private void ReceiveProgress(object data)
        {
            var progress = JsonConvert.DeserializeObject<clsProgress>(data?.ToString() ?? "");
            if (progress == null) throw new InvalidDataException("Missing geocoding progress.");
            if (started || progress.total != progress.done) return;
            started = true;
            if (expectedCount == 0) expectedCount = progress.total;
            if (expectedCount == 0) completion.TrySetResult(addresses);
            else RequestPage(0);
        }

        private void ReceiveAddresses(object data)
        {
            var settings = new JsonSerializerSettings
            {
                NullValueHandling = NullValueHandling.Ignore,
                Error = (sender, args) =>
                {
                    Debug.Print(args.ErrorContext.Error.Message);
                    args.ErrorContext.Handled = true;
                }
            };
            var chunk = JsonConvert.DeserializeObject<AddressGeocoded[]>(data?.ToString() ?? "", settings);
            if (chunk == null || chunk.Length == 0 || chunk.Length > expectedCount - addresses.Count)
                throw new InvalidDataException("Unexpected geocoded address count.");

            addresses.AddRange(chunk);
            if (addresses.Count == expectedCount) completion.TrySetResult(addresses);
            else if (addresses.Count >= nextPage) RequestPage(addresses.Count);
        }

        internal void RequestPage(int start)
        {
            lock (sync)
            {
                if (completion.Task.IsCompleted) return;
                int chunkSize = Math.Min(200, Math.Max(10, expectedCount / 100));
                int chunksLimit = Math.Max(1, 100 / chunkSize);
                nextPage = (long)addresses.Count + chunkSize * chunksLimit;
                socket.Emit("download", new List<object> { new JObject
                {
                    ["temporary_addresses_storage_id"] = storageId,
                    ["from_index"] = start,
                    ["chunks_limit"] = chunksLimit,
                    ["chunk_size"] = chunkSize
                } });
            }
        }
    }
}
