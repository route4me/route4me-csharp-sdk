using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Route4MeSDK.QueryTypes;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        private const string OaSessionLoginPath = "/api/v1/user/login";
        private const string OaSessionLogoutPath = "/api/v1/user/logout";
        private const string OaSessionApiKeysPath = "/api/v1/api_keys";

        /// <summary>Authenticates the supplied user with Operational Assessment using a JSON POST.</summary>
        /// <param name="email">The caller-supplied email string. Null is rejected; other strings are sent unchanged.</param>
        /// <param name="password">The caller-supplied password string. Null is rejected; other strings are sent unchanged.</param>
        /// <param name="errorString">An empty string on success, or a fixed description without credential details.</param>
        /// <returns>The complete response object, including the user and token, or null when unavailable.</returns>
        /// <remarks>
        /// The response is confidential and can contain authentication tokens and account information.
        /// Keep it in authorized memory. Use the returned token for subsequent requests that require it.
        /// Credentials are sent only in the JSON body.
        /// </remarks>
        public JObject LoginOa(string email, string password, out string errorString)
        {
            if (email == null || password == null)
            {
                errorString = "OA login requires non-null email and password strings.";
                return null;
            }

            return CompleteOaSessionRequest(() => SendOaSessionJsonAsync(HttpMethod.Post, OaSessionLoginPath,
                new JObject { ["email"] = email, ["password"] = password }, null, null, null, "OA login"),
                "OA login", out errorString);
        }

        /// <summary>Requests logout for a supplied Operational Assessment cookie session.</summary>
        /// <param name="sessionCookies">The caller's session cookies scoped to the OA logout URI.</param>
        /// <param name="errorString">An empty string on success, or a fixed description without credential details.</param>
        /// <returns>The complete JSON response object, or null when unavailable.</returns>
        /// <remarks>Inspect the returned status or error. The caller manages the local cookie lifecycle.</remarks>
        public JObject LogoutOa(CookieContainer sessionCookies, out string errorString)
        {
            var endpoint = new Uri(OaHost + OaSessionLogoutPath, UriKind.Absolute);
            var cookieHeader = sessionCookies?.GetCookieHeader(endpoint);
            if (string.IsNullOrWhiteSpace(cookieHeader) || cookieHeader.IndexOf('\r') >= 0 || cookieHeader.IndexOf('\n') >= 0)
            {
                errorString = "Operational Assessment session cookies are required.";
                return null;
            }

            return CompleteOaSessionRequest(() => SendOaSessionJsonAsync(HttpMethod.Get, OaSessionLogoutPath,
                null, null, null, null, "OA logout", cookieHeader), "OA logout", out errorString);
        }

        /// <summary>Lists API keys authorized for the supplied Operational Assessment authentication token.</summary>
        /// <param name="authToken">The caller-supplied token sent only in the x-auth-token request header.</param>
        /// <param name="errorString">An empty string on success, or a fixed description without credential details.</param>
        /// <param name="offset">Optional integer offset. Null omits the query parameter.</param>
        /// <param name="limit">Optional integer limit. Null omits the query parameter.</param>
        /// <returns>The complete response object, including data and metadata, or null when unavailable.</returns>
        /// <remarks>
        /// Keep the returned API keys and account information confidential.
        /// Supply the OA authentication token explicitly on each call. The server validates paging values.
        /// </remarks>
        public JObject GetOaApiKeys(string authToken, out string errorString, BigInteger? offset = null,
            BigInteger? limit = null)
        {
            if (!IsValidOaSessionToken(authToken))
            {
                errorString = "A nonempty, single-line OA authentication token is required.";
                return null;
            }

            return CompleteOaSessionRequest(() => SendOaSessionJsonAsync(HttpMethod.Get, OaSessionApiKeysPath,
                null, authToken, offset, limit, "OA API key list"), "OA API key list", out errorString);
        }

        /// <summary>Requests an Operational Assessment API key for one explicitly selected user.</summary>
        /// <param name="authToken">The administrator's OA authentication token, sent in the x-auth-token header.</param>
        /// <param name="userId">The ID of the user who will own the key. The string is sent unchanged.</param>
        /// <param name="errorString">An empty string on success, or a fixed description without credential details.</param>
        /// <returns>The complete response object, including confidential key data, or null when unavailable.</returns>
        public JObject CreateOaApiKey(string authToken, string userId, out string errorString)
        {
            if (!IsValidOaSessionToken(authToken))
            {
                errorString = "A nonempty, single-line OA authentication token is required.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(userId))
            {
                errorString = "An explicit OA user ID is required.";
                return null;
            }

            return CompleteOaSessionRequest(() => SendOaSessionJsonAsync(HttpMethod.Post, OaSessionApiKeysPath,
                new JObject { ["user_id"] = userId }, authToken, null, null, "OA API key creation"),
                "OA API key creation", out errorString);
        }

        private static bool IsValidOaSessionToken(string authToken)
        {
            return !string.IsNullOrWhiteSpace(authToken) && authToken.IndexOf('\r') < 0 && authToken.IndexOf('\n') < 0;
        }

        private static JObject CompleteOaSessionRequest(Func<Task<Tuple<JObject, string>>> send, string operation,
            out string errorString)
        {
            try
            {
                var response = Task.Run(send).GetAwaiter().GetResult();
                errorString = response.Item2;
                return response.Item1;
            }
            catch (OperationCanceledException)
            {
                errorString = operation + " request was canceled or timed out.";
                return null;
            }
            catch (Exception)
            {
                errorString = operation + " request failed.";
                return null;
            }
        }

        private async Task<Tuple<JObject, string>> SendOaSessionJsonAsync(HttpMethod method, string path,
            JObject body, string authToken, BigInteger? offset, BigInteger? limit, string operation, string cookieHeader = null)
        {
            try
            {
                var query = new GenericParameters();
                if (offset.HasValue)
                    query.ParametersCollection.Add("offset", offset.Value.ToString(CultureInfo.InvariantCulture));
                if (limit.HasValue)
                    query.ParametersCollection.Add("limit", limit.Value.ToString(CultureInfo.InvariantCulture));
                var endpoint = OaHost + path +
                    (query.ParametersCollection.Count == 0 ? string.Empty : query.Serialize());
                var client = _oaClientOverride ?? OaJsonReadClient.Value;
                using (var request = new HttpRequestMessage(method, endpoint))
                {
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    if (authToken != null) request.Headers.Add("x-auth-token", authToken);
                    if (cookieHeader != null) request.Headers.Add("Cookie", cookieHeader);
                    if (body != null)
                    {
                        request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8);
                        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    }
                    using (var deadline = method == HttpMethod.Post
                        ? new CancellationTokenSource(TimeSpan.FromMinutes(5))
                        : null)
                    using (var response = await client.SendAsync(request, deadline?.Token ?? CancellationToken.None)
                        .ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return Tuple.Create<JObject, string>(null, operation + " request failed (HTTP " +
                                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ").");
                        var text = response.Content == null ? string.Empty :
                            await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return Tuple.Create(JsonConvert.DeserializeObject<JObject>(text, new JsonSerializerSettings
                        {
                            DateParseHandling = DateParseHandling.None,
                            FloatParseHandling = FloatParseHandling.Decimal
                        }), string.Empty);
                    }
                }
            }
            catch (JsonException)
            {
                return Tuple.Create<JObject, string>(null, operation + " response was not a JSON object.");
            }
            catch (OperationCanceledException)
            {
                return Tuple.Create<JObject, string>(null, operation + " request was canceled or timed out.");
            }
            catch (Exception)
            {
                return Tuple.Create<JObject, string>(null, operation + " request failed.");
            }
        }
    }
}
