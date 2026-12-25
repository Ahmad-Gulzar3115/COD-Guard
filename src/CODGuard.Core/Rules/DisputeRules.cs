namespace CODGuard.Core.Rules;

/// <summary>R12: rider reliability = 1 âˆ’ (denied disputes Ã· refusals marked) over a period.</summary>
public static class RiderReliability
{
    /// <returns>A value from 0 to 1, or null when the rider marked no refusals (nothing to judge).</returns>
    public static double? Calculate(int refusalsMarked, int deniedDisputes)
    {
        if (refusalsMarked <= 0)
        {
            return null;
        }

        var denied = Math.Clamp(deniedDisputes, 0, refusalsMarked);
        return 1.0 - (double)denied / refusalsMarked;
    }
}

/// <summary>R6: after a Refused attempt the parcel must be reattempted within a window, or it is Returned.</summary>
public static class ReattemptRules
{
    public static DateTime Deadline(DateTime refusedAtUtc, double windowHours) => refusedAtUtc.AddHours(windowHours);

    /// <summary>Time left (never negative).</summary>
    public static TimeSpan TimeLeft(DateTime refusedAtUtc, double windowHours, DateTime nowUtc)
    {
        var left = Deadline(refusedAtUtc, windowHours) - nowUtc;
        return left < TimeSpan.Zero ? TimeSpan.Zero : left;
    }

    public static bool IsOverdue(DateTime refusedAtUtc, double windowHours, DateTime nowUtc) =>
        nowUtc >= Deadline(refusedAtUtc, windowHours);
}
