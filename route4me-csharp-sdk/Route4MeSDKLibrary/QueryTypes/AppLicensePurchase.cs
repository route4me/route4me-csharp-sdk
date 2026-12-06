using System;

namespace Route4MeSDK.QueryTypes
{
    /// <summary>The fields from a completed mobile app license purchase.</summary>
    public sealed class AppLicensePurchase
    {
        /// <summary>Supplies all eight values to record. Empty strings are sent as supplied.</summary>
        public AppLicensePurchase(long memberId, string sessionGuid, string deviceId, string deviceType,
            string subscriptionName, string token, string payload, string format)
        {
            MemberId = memberId;
            SessionGuid = sessionGuid ?? throw new ArgumentNullException(nameof(sessionGuid));
            DeviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
            DeviceType = deviceType ?? throw new ArgumentNullException(nameof(deviceType));
            SubscriptionName = subscriptionName ?? throw new ArgumentNullException(nameof(subscriptionName));
            Token = token ?? throw new ArgumentNullException(nameof(token));
            Payload = payload ?? throw new ArgumentNullException(nameof(payload));
            Format = format ?? throw new ArgumentNullException(nameof(format));
        }

        public long MemberId { get; }
        public string SessionGuid { get; }
        public string DeviceId { get; }
        public string DeviceType { get; }
        public string SubscriptionName { get; }
        public string Token { get; }
        /// <summary>The completed purchase receipt as an opaque string. Handle as confidential.</summary>
        public string Payload { get; }
        public string Format { get; }
    }
}
