using Route4MeSDK.QueryTypes;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Print a page of legacy activity entries within a Unix epoch time range.</summary>
        public void GetAnalytics(long start, long end)
        {
            var route4Me = new Route4MeManager(ActualApiKey);
            var parameters = new ActivityParameters
            {
                Limit = 10,
                Offset = 0,
                Start = start,
                End = end
            };

            // GetAnalytics returns activity entries from the same endpoint as GetActivityFeed.
            var activities = route4Me.GetAnalytics(parameters, out var error);
            PrintExampleActivities(activities, error);
        }
    }
}
