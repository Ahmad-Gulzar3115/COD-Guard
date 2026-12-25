namespace CODGuard.Core.Options;

/// <summary>R6/R7/R12 settings, bound from the "Dispute" configuration section.</summary>
public class DisputeOptions
{
    public const string SectionName = "Dispute";

    /// <summary>R7: how long a customer may answer a refusal dispute (decimal allowed, e.g. 0.02 â‰ˆ 72 s for a demo).</summary>
    public double TokenValidHours { get; set; } = 48;

    /// <summary>R6: a Refused parcel not reattempted within this window is marked Returned.</summary>
    public double ReattemptWindowHours { get; set; } = 24;

    /// <summary>Requests per minute per IP address on the public /dispute page.</summary>
    public int RateLimitPerMinute { get; set; } = 10;

    /// <summary>How often the background job expires disputes and returns overdue parcels.</summary>
    public int MaintenanceIntervalMinutes { get; set; } = 5;

    /// <summary>R12: period for rider reliability on the Staff page.</summary>
    public int ReliabilityDays { get; set; } = 30;

    /// <summary>
    /// Public address of the site used in dispute links, e.g. https://codguard.azurewebsites.net.
    /// Empty = use the address of the current request.
    /// </summary>
    public string PublicBaseUrl { get; set; } = string.Empty;
}
