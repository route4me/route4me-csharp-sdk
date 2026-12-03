using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class CustomRouteNoteFormatTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("json")]
        [InlineData("xml")]
        public void CustomRouteNotesForwardDefaultAndExplicitStringFormats(string format)
        {
            using (var transport = new RecordingTransport())
            {
                var manager = new Route4MeManager("fixture-key", transport.Acquire);
                var parameters = new NoteParameters
                {
                    RouteId = "fixture-route", AddressId = 73, DeviceType = "web"
                };
                if (format != null) parameters.Format = format;
                var customNotes = new Dictionary<string, string>
                {
                    ["custom_note_type[412]"] = "gate &=+ \"note\" \u00e9",
                    ["custom_note_type[417]"] = ""
                };

                var result = manager.AddCustomNoteToRoute(parameters, customNotes, out var error);

                Assert.Equal(string.Empty, error);
                Assert.Equal(77, Assert.IsType<AddressNote>(result).NoteId);
                Assert.Equal(1, transport.RequestCount);
                Assert.Equal("https://api.route4me.com", transport.Authority);
                Assert.Equal("/actions/addRouteNotes.php", transport.Uri.AbsolutePath);
                Assert.Equal(HttpMethod.Post, transport.Method);
                Assert.Equal("application/x-www-form-urlencoded", transport.ContentType);
                var query = HttpUtility.ParseQueryString(transport.Uri.Query);
                Assert.Equal("fixture-key", query["api_key"]);
                Assert.Equal("fixture-route", query["route_id"]);
                Assert.Equal("73", query["address_id"]);
                Assert.Equal("web", query["device_type"]);
                Assert.Equal(format ?? "json", query["format"]);
                Assert.Equal(format ?? "json", parameters.Format);
                Assert.Equal("0", query["dev_lat"]);
                Assert.Equal("0", query["dev_lng"]);
                var form = HttpUtility.ParseQueryString(transport.Body);
                Assert.Equal(2, form.Count);
                foreach (var entry in customNotes)
                    Assert.Equal(entry.Value, form[entry.Key]);
            }
        }

        private sealed class RecordingTransport : HttpMessageHandler
        {
            private HttpClient client;
            private HttpResponseMessage response;

            public int RequestCount { get; private set; }
            public string Authority { get; private set; }
            public Uri Uri { get; private set; }
            public HttpMethod Method { get; private set; }
            public string ContentType { get; private set; }
            public string Body { get; private set; }

            public HttpClientHolder Acquire(string authority)
            {
                Authority = authority;
                client = new HttpClient(this, false) { BaseAddress = new Uri(authority) };
                return new HttpClientHolder(client, "offline.invalid");
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestCount++;
                Uri = request.RequestUri;
                Method = request.Method;
                ContentType = request.Content.Headers.ContentType.MediaType;
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                // This fixture verifies request format forwarding, not XML response parsing.
                const string payload = "{\"status\":true,\"note\":{\"note_id\":77,\"contents\":\"Fixture note\"}}";
                response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload)))
                };
                return response;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    response?.Dispose();
                    client?.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
