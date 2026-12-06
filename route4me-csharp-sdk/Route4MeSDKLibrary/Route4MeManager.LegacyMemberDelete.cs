using System;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Submits a deletion request for one explicitly selected legacy member.</summary>
        /// <param name="memberId">The positive member ID to send as a JSON integer.</param>
        /// <param name="errorString">An empty string on HTTP success, or a fixed error description.</param>
        /// <returns>The unparsed success response bytes, or null on failure.</returns>
        /// <remarks>Interpret the response before treating the member as deleted.</remarks>
        public byte[] DeleteLegacyMember(long memberId, out string errorString)
        {
            return DeleteLegacyMember(memberId, () => LegacyMemberUpdateClient.Value, out errorString);
        }

        internal byte[] DeleteLegacyMember(long memberId, Func<HttpClient> getClient, out string errorString)
        {
            if (memberId <= 0)
            {
                errorString = "A positive legacy member ID is required.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            try
            {
                var body = new JObject { ["member_id"] = memberId }.ToString(Formatting.None);
                var reply = Task.Run(() => SubmitLegacyMemberMutationAsync(HttpMethod.Delete, body, getClient,
                    "Legacy member deletion", expectedStatusCode: null)).GetAwaiter().GetResult();
                errorString = reply.Item2;
                return reply.Item1;
            }
            catch (OperationCanceledException)
            {
                errorString = "Legacy member deletion request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = "Legacy member deletion request failed.";
                return null;
            }
        }
    }
}
