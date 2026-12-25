namespace CODGuard.Core.Options;

/// <summary>
/// R8 risk rule points and thresholds, bound from the "Risk" configuration section.
/// Read through IOptionsSnapshot, so edits to appsettings.json apply on the next request.
/// </summary>
public class RiskOptions
{
    public const string SectionName = "Risk";

    public int VerifiedRefusalPoints { get; set; } = 25;
    public int VerifiedRefusalDays { get; set; } = 90;

    public int DuplicatePoints { get; set; } = 20;

    public int ShortAddressPoints { get; set; } = 15;
    public int MinAddressLength { get; set; } = 15;

    public int NewCustomerHighValuePoints { get; set; } = 15;
    public decimal NewCustomerTotalThreshold { get; set; } = 5000m;

    public int AreaRtoPoints { get; set; } = 15;
    public double AreaRtoThresholdPercent { get; set; } = 35;
    public int AreaRtoDays { get; set; } = 30;
    /// <summary>Area RTO is only judged when at least this many parcels were dispatched there.</summary>
    public int AreaRtoMinDispatched { get; set; } = 5;

    public int UnreachablePoints { get; set; } = 10;

    /// <summary>Score at which an order becomes Medium risk (below is Low).</summary>
    public int MediumFrom { get; set; } = 30;
    /// <summary>Score at which an order becomes High risk.</summary>
    public int HighFrom { get; set; } = 60;
}
