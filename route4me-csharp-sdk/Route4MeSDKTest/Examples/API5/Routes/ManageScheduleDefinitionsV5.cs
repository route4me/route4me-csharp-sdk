using System;
using Newtonsoft.Json.Linq;
using Route4MeSDK.DataTypes.V5;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Reads the available recurring schedule definitions.</summary>
        public void ListScheduleDefinitionsV5()
        {
            var result = new Route4MeManagerV5(ActualApiKey).GetSchedules(out var error);
            WriteScheduleDefinitionResult(result, error);
        }

        /// <summary>Creates a schedule from the supplied name and JSON-encoded recurrence.</summary>
        public void CreateScheduleDefinitionV5(string name, string scheduleJson)
        {
            var definition = new JObject { ["name"] = name, ["schedule"] = scheduleJson };
            var result = new Route4MeManagerV5(ActualApiKey).CreateSchedule(definition, out var error);
            WriteScheduleDefinitionResult(result, error);
        }

        /// <summary>Deletes the specified schedule definition and keeps its associated routes.</summary>
        public void DeleteScheduleDefinitionV5(string scheduleUid)
        {
            var result = new Route4MeManagerV5(ActualApiKey).DeleteSchedule(scheduleUid, out var error);
            WriteScheduleDefinitionResult(result, error);
        }

        private static void WriteScheduleDefinitionResult(JObject result, ResultResponse error)
        {
            if (error != null)
                Console.Error.WriteLine("The recurring schedule request failed.");
            else if (result != null)
                Console.WriteLine("Received the recurring schedule response.");
            else
                Console.WriteLine("The recurring schedule response was empty.");
        }
    }
}
