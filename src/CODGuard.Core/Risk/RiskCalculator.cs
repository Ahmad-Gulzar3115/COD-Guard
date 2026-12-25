using CODGuard.Core.Enums;
using CODGuard.Core.Options;

namespace CODGuard.Core.Risk;

/// <summary>Everything the R8 rules need to know about one order, gathered by RiskService from the database.</summary>
public sealed record RiskFacts
{
    /// <summary>Refused attempts on this customer's orders confirmed by the customer or expired without an answer.</summary>
    public int VerifiedRefusals { get; init; }
    /// <summary>Order number of an earlier order with the same phone and product (R1), or null.</summary>
    public string? DuplicateOfOrderNo { get; init; }
    public string AddressLine { get; init; } = string.Empty;
    public string? Landmark { get; init; }
    /// <summary>True when the customer has no earlier Delivered order.</summary>
    public bool IsNewCustomer { get; init; }
    public decimal OrderTotal { get; init; }
    public string AreaName { get; init; } = string.Empty;
    /// <summary>Area RTO % in the window, or null when too few parcels were dispatched to judge.</summary>
    public double? AreaRtoPercent { get; init; }
    public int UnreachableAttempts { get; init; }
}

public sealed record RiskResult(int Score, RiskLevel Level, IReadOnlyList<string> Reasons)
{
    /// <summary>Reasons stored on the order, one per line.</summary>
    public string? ReasonsText => Reasons.Count == 0 ? null : string.Join("\n", Reasons);
}

/// <summary>
/// R8 as a pure function: no database, no clock. The same facts and options always give the same
/// score, which makes every rule easy to unit-test and explain.
/// </summary>
public static class RiskCalculator
{
    public const int MaxScore = 100;

    public static RiskResult Calculate(RiskFacts f, RiskOptions o)
    {
        var score = 0;
        var reasons = new List<string>();

        void Add(int points, string text)
        {
            score += points;
            reasons.Add($"{text} (+{points})");
        }

        if (f.VerifiedRefusals > 0)
        {
            Add(f.VerifiedRefusals * o.VerifiedRefusalPoints,
                $"{f.VerifiedRefusals} verified refusal(s) by this customer in the last {o.VerifiedRefusalDays} days");
        }

        if (f.DuplicateOfOrderNo is not null)
        {
            Add(o.DuplicatePoints, $"Possible duplicate of {f.DuplicateOfOrderNo} (same phone and product)");
        }

        var addressLength = f.AddressLine.Trim().Length;
        if (string.IsNullOrWhiteSpace(f.Landmark))
        {
            Add(o.ShortAddressPoints, "Landmark is missing");
        }
        else if (addressLength < o.MinAddressLength)
        {
            Add(o.ShortAddressPoints, $"Address line is very short ({addressLength} characters)");
        }

        if (f.IsNewCustomer && f.OrderTotal > o.NewCustomerTotalThreshold)
        {
            Add(o.NewCustomerHighValuePoints,
                $"New customer with order total Rs {f.OrderTotal:N0} (above Rs {o.NewCustomerTotalThreshold:N0})");
        }

        if (f.AreaRtoPercent is { } rto && rto > o.AreaRtoThresholdPercent)
        {
            Add(o.AreaRtoPoints, $"High return rate in {f.AreaName}: {rto:0}% in the last {o.AreaRtoDays} days");
        }

        if (f.UnreachableAttempts > 0)
        {
            Add(f.UnreachableAttempts * o.UnreachablePoints, $"{f.UnreachableAttempts} unreachable call attempt(s)");
        }

        score = Math.Min(MaxScore, score);
        return new RiskResult(score, LevelFor(score, o), reasons);
    }

    public static RiskLevel LevelFor(int score, RiskOptions o) =>
        score >= o.HighFrom ? RiskLevel.High
        : score >= o.MediumFrom ? RiskLevel.Medium
        : RiskLevel.Low;
}
