using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;
using V5Contact = Route4MeSDK.DataTypes.V5.AddressBookContact;

namespace Route4MeSdkV5UnitTest
{
    public class V5RequestSerializationTests
    {
        private const string Endpoint = "https://offline.invalid/probe";
        private const string DateText = "2020-06-30T12:00:00Z";

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ContactParserDoesNotAffectTheNextDefaultRequest(bool fails)
        {
            using (var handler = new RecordingHandler(fails))
            using (var client = new HttpClient(handler) { BaseAddress = new Uri(Endpoint) })
            {
                var manager = NewManager(client);
                var explicitlyNewtonsoft = manager.GetJsonObjectFromAPI<ParserProbe>(
                    new GenericParameters(), Endpoint, HttpMethodType.Get, false, out var probeError,
                    parseWithNewtonJson: true);
                Assert.Null(probeError);
                Assert.IsType<DateTime>(explicitlyNewtonsoft.Value);

                var added = manager.AddAddressBookContact(new V5Contact(), out var contactError);
                if (fails)
                {
                    Assert.Null(added);
                    Assert.NotNull(contactError);
                }
                else
                {
                    Assert.NotNull(added);
                    Assert.Null(contactError);
                }

                var unrelated = manager.GetJsonObjectFromAPI<ParserProbe>(
                    new GenericParameters(), Endpoint, HttpMethodType.Get, out var error);
                Assert.Null(error);
                Assert.Equal(DateText, Assert.IsType<string>(unrelated.Value));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BatchBodyOptionsDoNotAffectTheNextWrite(bool fails)
        {
            using (var handler = new RecordingHandler(fails))
            using (var client = new HttpClient(handler) { BaseAddress = new Uri(Endpoint) })
            {
                var manager = NewManager(client);
                var batch = new Route4MeManagerV5.BatchCreatingAddressBookContactsRequest
                {
                    Data = new[] { new V5Contact() }
                };
                manager.BatchCreateAdressBookContacts(batch, new[] { "data" }, out var batchError);
                Assert.Equal(fails, batchError != null);

                manager.GetJsonObjectFromAPI<ParserProbe>(
                    new BodyProbe { Required = "keep" }, Endpoint, HttpMethodType.Post, out var error);
                Assert.Null(error);
                Assert.Equal(2, handler.Bodies.Count);
                Assert.True(handler.Bodies.TryDequeue(out var batchBody));
                Assert.Single((JArray)JObject.Parse(batchBody)["data"]);
                Assert.True(handler.Bodies.TryDequeue(out var unrelated));
                var body = JObject.Parse(unrelated);
                Assert.Equal("keep", (string)body["required"]);
                Assert.Null(body["optional"]);
            }
        }

        private static Route4MeManagerV5 NewManager(HttpClient client) =>
            new Route4MeManagerV5("fixture", _ => new HttpClientHolder(client, "offline.invalid"));

        [DataContract]
        public sealed class ParserProbe
        {
            [DataMember(Name = "value")]
            public object Value { get; set; }
        }

        [DataContract]
        private sealed class BodyProbe : GenericParameters
        {
            [DataMember(Name = "required")]
            public string Required { get; set; }

            [DataMember(Name = "optional", EmitDefaultValue = false)]
            public string Optional { get; set; }
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            private readonly bool fails;
            internal readonly ConcurrentQueue<string> Bodies = new ConcurrentQueue<string>();

            internal RecordingHandler(bool fails) { this.fails = fails; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                if (request.Content != null)
                    Bodies.Enqueue(await request.Content.ReadAsStringAsync().ConfigureAwait(false));

                var probe = request.RequestUri.AbsolutePath == "/probe";
                if (!probe && fails) throw new HttpRequestException("fixture transport error");
                var body = probe ? "{\"value\":\"" + DateText + "\"}" : "{}";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
                };
            }
        }
    }
}
