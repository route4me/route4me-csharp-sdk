using System;
using System.Globalization;
using System.Net.Http;
using System.Threading.Tasks;

namespace Route4MeSDK
{
    public sealed partial class Route4MeManager
    {
        /// <summary>Reads a route's tracking history using the published root legacy endpoint.</summary>
        /// <param name="routeId">The unescaped route ID.</param>
        /// <param name="timePeriod">A named period such as 30days, or custom for an explicit date range.</param>
        /// <param name="errorString">An empty string on HTTP success, or a fixed error description.</param>
        /// <param name="startDate">The start time in Unix seconds for a custom period.</param>
        /// <param name="endDate">The end time in Unix seconds for a custom period.</param>
        /// <returns>The complete response text, including an empty response, or null on failure.</returns>
        public string GetRouteTrackingHistory(string routeId, string timePeriod, out string errorString,
            long? startDate = null, long? endDate = null)
        {
            if (string.IsNullOrWhiteSpace(routeId))
            {
                errorString = "A route ID is required.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(timePeriod))
            {
                errorString = "A tracking time period is required.";
                return null;
            }

            var custom = string.Equals(timePeriod, "custom", StringComparison.Ordinal);
            if (custom && (!startDate.HasValue || !endDate.HasValue))
            {
                errorString = "A custom tracking period requires a start date and an end date.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(_mApiKey))
            {
                errorString = "A Route4Me API key is required.";
                return null;
            }

            var query = new LegacyEncodedQueryParameters { ApiKey = _mApiKey };
            query.ParametersCollection.Add("route_id", routeId);
            query.ParametersCollection.Add("time_period", timePeriod);
            if (custom)
            {
                query.ParametersCollection.Add("start_date", startDate.Value.ToString(CultureInfo.InvariantCulture));
                query.ParametersCollection.Add("end_date", endDate.Value.ToString(CultureInfo.InvariantCulture));
            }

            return CompleteAsyncRequest(() => SubmitLegacyRouteMutationAsync(
                R4MEInfrastructureSettings.MainHost + "/get_device_location.php", query, null,
                "Route tracking history",
                content => content == null ? Task.FromResult(string.Empty) : content.ReadAsStringAsync(),
                HttpMethod.Get), out errorString);
        }
    }
}
