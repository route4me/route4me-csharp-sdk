namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Body fields for temporarily assigning a vehicle to a member.</summary>
    public sealed class VehicleAssignmentRequest
    {
        /// <summary>The required vehicle ID, consisting of 32 hexadecimal characters.</summary>
        public string VehicleId { get; set; }

        /// <summary>The required nonnegative member ID. Zero is sent when explicitly supplied.</summary>
        public long? AssignedMemberId { get; set; }

        /// <summary>The required nonnegative expiration time as Unix seconds.</summary>
        public long? ExpiresAt { get; set; }

        /// <summary>An optional license plate. Null omits the field; an empty string is sent unchanged.</summary>
        public string VehicleLicensePlate { get; set; }

        /// <summary>Whether the vehicle accepts new tasks. Null leaves the field unset.</summary>
        public bool? AcceptingNewTasks { get; set; }

        /// <summary>Whether to force the assignment. Null leaves the field unset; false is sent explicitly.</summary>
        public bool? ForceAssignment { get; set; }
    }
}
