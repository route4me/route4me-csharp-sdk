namespace Route4MeSDK.QueryTypes
{
    /// <summary>Events available through the grouped statistics API.</summary>
    public enum GroupedStatistic
    {
        /// <summary>GPS tracks received.</summary>
        GpsTracksReceived = 0,

        /// <summary>Analysis sessions created.</summary>
        AnalysisSessionsCreated,

        /// <summary>Depots detected.</summary>
        DepotsDetected,

        /// <summary>Routes created.</summary>
        RoutesCreated,

        /// <summary>Route destinations created.</summary>
        RouteDestinationsCreated,

        /// <summary>Stops detected.</summary>
        StopsDetected,

        /// <summary>Telematics connections created.</summary>
        TelematicsConnectionsCreated
    }
}
