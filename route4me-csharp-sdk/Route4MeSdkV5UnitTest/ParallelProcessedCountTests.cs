using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.FastProcessing;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class ParallelProcessedCountTests
    {
        private const int Workers = 4;
        private const int Rounds = 64;

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ConcurrentRemovalChunksCountEverySuccessfulItem(bool failOddChunks)
        {
            using (var transport = new ChunkTransport(failOddChunks, true))
            {
                var processor = new FastBulkRemoveContacts("fixture", transport.Acquire)
                {
                    TotalRemovedContacts = 17
                };
                var process = ChunkProcessor<int>(processor, "RemoveContactsChunks");

                RunWorkers(worker => process(Enumerable.Repeat(worker, worker).ToList()));

                Assert.Equal(17 + Rounds * (failOddChunks ? 6 : 10), processor.TotalRemovedContacts);
                Assert.Equal(Workers * Rounds, transport.Requests.Count);
                Assert.All(transport.Requests, request => Assert.Equal(HttpMethod.Delete, request.Method));
                Assert.Empty(transport.Failures);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ConcurrentUploadChunksCountEverySuccessfulItem(bool failOddChunks)
        {
            using (var transport = new ChunkTransport(failOddChunks, true))
            {
                var processor = new FastBulkGeocoding("fixture", transport.Acquire);
                var process = ChunkProcessor<AddressBookContact>(processor, "CsvFileChunkIsReady");

                RunWorkers(worker => process(Enumerable.Range(0, worker).Select(index =>
                    new AddressBookContact { AddressId = worker, Address1 = "Fixture address" }).ToList()));

                var count = typeof(FastBulkGeocoding).GetField("_totalCsvChunks",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.Equal(Rounds * (failOddChunks ? 6 : 10), (int)count.GetValue(processor));
                Assert.Equal(Workers * Rounds, transport.Requests.Count);
                Assert.All(transport.Requests, request => Assert.Equal(HttpMethod.Post, request.Method));
                Assert.Empty(transport.Failures);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RemovalEntryPointResetsCountAndIncludesTheRemainder(bool failOddChunks)
        {
            using (var transport = new ChunkTransport(failOddChunks, false))
            {
                var processor = new FastBulkRemoveContacts("fixture", transport.Acquire)
                {
                    TotalRemovedContacts = 123, RemoveContactsChunkSize = 3
                };
                var result = processor.RemoveAddressBookContacts(Enumerable.Range(1, 8).ToArray(), out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(failOddChunks ? 3 : 8, result);
                Assert.Equal(result, processor.TotalRemovedContacts);
                Assert.Equal(new[] { 2, 3, 3 }, transport.Requests.Select(request => request.Count).OrderBy(count => count));
                Assert.Empty(transport.Failures);
                processor.TotalRemovedContacts = 42;
                Assert.Equal(42, processor.TotalRemovedContacts);
            }
        }

        [Fact]
        public void EmptyRemovalResetsCountWithoutRequests()
        {
            using (var transport = new ChunkTransport(false, false))
            {
                var processor = new FastBulkRemoveContacts("fixture", transport.Acquire)
                {
                    TotalRemovedContacts = 123
                };
                Assert.Equal(0, processor.RemoveAddressBookContacts(Array.Empty<int>(), out var error));
                Assert.Equal(string.Empty, error);
                Assert.Equal(0, processor.TotalRemovedContacts);
                Assert.Empty(transport.Requests);
            }
        }

        private static Action<List<T>> ChunkProcessor<T>(object processor, string methodName)
        {
            // Exercise the exact workers used by Parallel.ForEach with four dedicated threads,
            // including on hosted runners that expose only one processor.
            var method = processor.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            return (Action<List<T>>)method.CreateDelegate(typeof(Action<List<T>>), processor);
        }

        private static void RunWorkers(Action<int> process)
        {
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            {
                var tasks = Enumerable.Range(1, Workers).Select(worker => Task.Factory.StartNew(() =>
                {
                    for (var round = 0; round < Rounds; round++)
                    {
                        timeout.Token.ThrowIfCancellationRequested();
                        process(worker);
                    }
                }, timeout.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();

                try
                {
                    Assert.True(Task.WaitAll(tasks, TimeSpan.FromSeconds(40)), "Chunk workers did not finish in time.");
                }
                finally
                {
                    timeout.Cancel();
                }
            }
        }

        private sealed class ChunkRequest
        {
            public HttpMethod Method { get; set; }
            public int Count { get; set; }
        }

        private sealed class ChunkTransport : HttpMessageHandler
        {
            private readonly bool _failOddChunks;
            private readonly Barrier _responsesReady;
            private readonly ConcurrentBag<HttpClient> _clients = new ConcurrentBag<HttpClient>();
            private readonly ConcurrentBag<HttpResponseMessage> _responses = new ConcurrentBag<HttpResponseMessage>();
            public ConcurrentBag<ChunkRequest> Requests { get; } = new ConcurrentBag<ChunkRequest>();
            public ConcurrentBag<Exception> Failures { get; } = new ConcurrentBag<Exception>();

            public ChunkTransport(bool failOddChunks, bool synchronizeResponses)
            {
                _failOddChunks = failOddChunks;
                if (synchronizeResponses) _responsesReady = new Barrier(Workers);
            }

            public HttpClientHolder Acquire(string authority)
            {
                var client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                _clients.Add(client);
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                try
                {
                    var body = JObject.Parse(await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                    var items = (JArray)body[request.Method == HttpMethod.Delete ? "address_ids" : "data"];
                    var firstId = request.Method == HttpMethod.Delete ? (int)items[0] : (int)items[0]["address_id"];
                    Requests.Add(new ChunkRequest { Method = request.Method, Count = items.Count });
                    var fails = _failOddChunks && firstId % 2 != 0;
                    var payload = fails
                        ? "{\"status\":false,\"messages\":{\"Error\":[\"Fixture rejection\"]}}"
                        : "{\"status\":true}";
                    var response = new HttpResponseMessage(fails ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
                    {
                        Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                    };
                    _responses.Add(response);
                    if (_responsesReady != null && !_responsesReady.SignalAndWait(TimeSpan.FromSeconds(10)))
                        throw new TimeoutException("Concurrent chunk responses did not reach the barrier.");
                    return response;
                }
                catch (Exception error)
                {
                    Failures.Add(error);
                    throw;
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    foreach (var response in _responses) response.Dispose();
                    foreach (var client in _clients) client.Dispose();
                    _responsesReady?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
