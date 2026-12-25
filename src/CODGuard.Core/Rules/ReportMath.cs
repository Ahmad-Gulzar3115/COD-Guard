namespace CODGuard.Core.Rules;

/// <summary>Metric formulas from CLAUDE.md, kept pure so they are unit-tested.</summary>
public static class ReportMath
{
    /// <summary>part ÷ whole as a fraction 0–1, or null when there is nothing to divide by (shown as "–").</summary>
    public static double? Rate(int part, int whole) => whole <= 0 ? null : (double)part / whole;

    /// <summary>Rate as a percentage rounded to one decimal, or null.</summary>
    public static double? Percent(int part, int whole) => Rate(part, whole) is double r ? Math.Round(r * 100, 1) : null;

    /// <summary>Estimated savings = orders cancelled before dispatch × round-trip courier cost.</summary>
    public static decimal Savings(int cancelledBeforeDispatch, decimal roundTripCourierCost) =>
        Math.Max(0, cancelledBeforeDispatch) * Math.Max(0m, roundTripCourierCost);
}
