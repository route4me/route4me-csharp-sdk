using System;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Requests a visibility change for one OA activity feed event.</summary>
        public void SetOaActivityVisibility(string eventId, bool hidden)
        {
            var manager = new Route4MeManager(ActualApiKey);
            var response = manager.SetOaActivityFeedEventHidden(eventId, hidden, out var error);
            if (response == null)
            {
                Console.Error.WriteLine(error);
                return;
            }

            Console.WriteLine("The OA activity visibility request was accepted.");
        }
    }
}
