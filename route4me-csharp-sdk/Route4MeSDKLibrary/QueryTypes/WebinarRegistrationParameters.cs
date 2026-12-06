namespace Route4MeSDK.QueryTypes
{
    /// <summary>The form fields for an existing member's webinar registration.</summary>
    public sealed class WebinarRegistrationParameters
    {
        /// <summary>The registrant's email address.</summary>
        public string EmailAddress { get; set; }

        /// <summary>The registrant's first name.</summary>
        public string FirstName { get; set; }

        /// <summary>The registrant's last name.</summary>
        public string LastName { get; set; }

        /// <summary>The registrant's phone number.</summary>
        public string PhoneNumber { get; set; }

        /// <summary>The registrant's company name.</summary>
        public string CompanyName { get; set; }

        /// <summary>The ID of the existing Route4Me member.</summary>
        public long? MemberId { get; set; }

        /// <summary>The published webinar date and time, sent without reformatting.</summary>
        public string WebinarDate { get; set; }
    }
}
