namespace Route4MeSDK.QueryTypes.V5
{
    /// <summary>Optional filters for member configuration settings in the client's API-key scope.</summary>
    public sealed class MemberConfigurationSettingsOptions
    {
        /// <summary>The configuration settings key sent as mcs. Null omits the filter.</summary>
        public string Mcs { get; set; }

        /// <summary>The configuration key to filter by, up to 64 characters. Null omits the filter.</summary>
        public string ConfigKey { get; set; }
    }
}
