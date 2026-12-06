using System;
using Newtonsoft.Json.Linq;

namespace Route4MeSDK.Examples
{
    public sealed partial class Route4MeExamples
    {
        /// <summary>Lists Operational Assessment participants using optional numeric pagination.</summary>
        public void ListOaParticipants(string oaApiKey, ulong? offset = null, ulong? limit = null)
        {
            var response = new Route4MeManager(oaApiKey).ListOaParticipants(out var error, offset, limit);
            ReportOaParticipantTableRead(response, error);
        }

        /// <summary>Reads a table page of Operational Assessment participants.</summary>
        public void ReadOaParticipantsTable(string oaApiKey, long draw, long start, long length)
        {
            var response = new Route4MeManager(oaApiKey).GetOaParticipantsTable(draw, start, length, out var error);
            ReportOaParticipantTableRead(response, error);
        }

        /// <summary>Reads a table page of Operational Assessment telematics connections.</summary>
        public void ReadOaTelematicsConnectionsTable(string oaApiKey, long draw, long start, long length)
        {
            var response = new Route4MeManager(oaApiKey).GetOaTelematicsConnectionsTable(draw, start, length, out var error);
            ReportOaParticipantTableRead(response, error);
        }

        private static void ReportOaParticipantTableRead(JObject response, string error)
        {
            if (!string.IsNullOrEmpty(error))
                Console.Error.WriteLine(error);
            else
                Console.WriteLine(response == null ? "The response was empty." : "Received the requested data.");
        }
    }
}
