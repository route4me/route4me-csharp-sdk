namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Required JSON fields for inserting breaks into existing routes.</summary>
    public sealed class RouteBreaksRequest
    {
        /// <summary>Route IDs, in the order corresponding to each break's parameters.</summary>
        public string[] RouteIds { get; set; }

        /// <summary>Break definitions to send in their supplied order.</summary>
        public RouteBreakDefinition[] Breaks { get; set; }

        /// <summary>Required choice: true replaces existing breaks; false retains them.</summary>
        public bool? ReplaceExistingBreaks { get; set; }
    }

    /// <summary>A break duration and the threshold for each route.</summary>
    public sealed class RouteBreakDefinition
    {
        /// <summary>
        /// Break type: certain_number_of_locations, certain_number_of_travel_time,
        /// certain_number_of_service_time or certain_number_of_total_elapsed_time.
        /// </summary>
        public string Type { get; set; }

        /// <summary>Required duration of the break, in seconds.</summary>
        public long? Duration { get; set; }

        /// <summary>
        /// Required thresholds in route order: location counts for the locations type,
        /// or seconds for the travel, service and total elapsed time types.
        /// Values and array lengths are passed to the API for validation.
        /// </summary>
        public long[] Parameters { get; set; }
    }
}
