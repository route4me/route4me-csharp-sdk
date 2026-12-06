using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDKLibrary;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string LegacyMemberUpdateHost = "https://www.route4me.com";
        private const string LegacyMemberUpdatePath = "/api/member/view_users.php";
        private static readonly Lazy<HttpClient> LegacyMemberUpdateClient = new Lazy<HttpClient>(() =>
            HttpClientHolderManager.CreateHttpClient(LegacyMemberUpdateHost, allowAutoRedirect: false, useCookies: false));

        /// <summary>Edits one member through the legacy member endpoint using the supplied JSON fields.</summary>
        /// <param name="fields">
        /// A JSON object with member_id as a nonblank string or positive integer, and the fields to change.
        /// </param>
        /// <param name="errorString">An empty string for HTTP 200, or a fixed error description.</param>
        /// <returns>The unparsed HTTP 200 response bytes, or null on failure.</returns>
        /// <remarks>The server validates the supplied field values. Handle the payload and response as confidential.</remarks>
        public byte[] EditLegacyMember(JObject fields, out string errorString)
        {
            return EditLegacyMember(fields, () => LegacyMemberUpdateClient.Value, out errorString);
        }

        internal byte[] EditLegacyMember(JObject fields, Func<HttpClient> getClient, out string errorString)
        {
            if (!HasLegacyMemberTarget(fields?["member_id"]))
            {
                errorString = "A legacy member update requires member_id as a nonblank string or positive integer.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            try
            {
                var body = fields.ToString(Formatting.None);
                var reply = Task.Run(() => SubmitLegacyMemberMutationAsync(HttpMethod.Put, body, getClient,
                    "Legacy member update", HttpStatusCode.OK)).GetAwaiter().GetResult();
                errorString = reply.Item2;
                return reply.Item1;
            }
            catch (OperationCanceledException)
            {
                errorString = "Legacy member update request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = "Legacy member update request failed.";
                return null;
            }
        }

        private static bool HasLegacyMemberTarget(JToken memberId)
        {
            if (memberId?.Type == JTokenType.String)
                return !string.IsNullOrWhiteSpace((string)memberId);

            if (memberId?.Type != JTokenType.Integer)
                return false;

            var value = ((JValue)memberId).Value;
            return value is BigInteger integerId ? integerId.Sign > 0 :
                Convert.ToDecimal(value, CultureInfo.InvariantCulture) > 0;
        }

        private async Task<Tuple<byte[], string>> SubmitLegacyMemberMutationAsync(HttpMethod method, string body,
            Func<HttpClient> getClient, string operation, HttpStatusCode? expectedStatusCode)
        {
            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            var endpoint = LegacyMemberUpdateHost + LegacyMemberUpdatePath + query.Serialize();
            using (var request = new HttpRequestMessage(method, endpoint))
            {
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                request.Content = new StringContent(body, Encoding.UTF8);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                using (var response = await getClient().SendAsync(request).ConfigureAwait(false))
                {
                    var isSuccess = expectedStatusCode.HasValue
                        ? response.StatusCode == expectedStatusCode.Value
                        : response.IsSuccessStatusCode;
                    if (!isSuccess)
                    {
                        var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                        return Tuple.Create<byte[], string>(null, operation + " request failed (HTTP " + status + ").");
                    }

                    var bytes = response.Content == null ? Array.Empty<byte>() :
                        await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    return Tuple.Create(bytes, string.Empty);
                }
            }
        }
    }
}
