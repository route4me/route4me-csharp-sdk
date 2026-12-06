namespace Route4MeSDK.QueryTypes
{
    /// <summary>Fields for the published legacy telematics connection JSON request.</summary>
    public sealed class LegacyTelematicsConnectionJsonOptions
    {
        public LegacyTelematicsConnectionJsonOptions(long vendorId)
        {
            VendorId = vendorId;
        }

        public long VendorId { get; }
        public string Name { get; set; }
        public string UserName { get; set; }
        public string Password { get; set; }

        /// <summary>The literal JSON string for validation, such as "true". Null omits the property.</summary>
        public string ValidateRemoteCredentials { get; set; }
    }
}
