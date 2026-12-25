namespace CODGuard.Core.Helpers;

/// <summary>
/// Times are stored in UTC. Pakistan Standard Time is UTC+5 with no daylight saving,
/// so a fixed offset is exact and works the same on Windows, Linux and Azure.
/// </summary>
public static class PakistanTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(5);

    public static DateTime FromUtc(DateTime utc) => DateTime.SpecifyKind(utc + Offset, DateTimeKind.Unspecified);

    /// <summary>Start of a Pakistan calendar day, as UTC.</summary>
    public static DateTime StartOfDayUtc(DateOnly day) =>
        DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - Offset, DateTimeKind.Utc);
}
