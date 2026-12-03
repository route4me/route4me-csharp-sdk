using Route4MeSDK.QueryTypes;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Print a page of activities from the legacy activity feed.</summary>
        public void GetActivityFeed()
        {
            var route4Me = new Route4MeManager(ActualApiKey);
            var parameters = new ActivityParameters
            {
                Limit = 10,
                Offset = 0
            };

            var activities = route4Me.GetActivityFeed(parameters, out var error);
            PrintExampleActivities(activities, error);
        }
    }
}
