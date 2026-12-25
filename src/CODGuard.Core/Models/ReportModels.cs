using CODGuard.Core.Enums;
using CODGuard.Core.Rules;

namespace CODGuard.Core.Models;

/// <summary>
/// Report filters. Every filter narrows the set of orders; the date range is on order creation,
/// as UTC bounds of Pakistan calendar days (To is exclusive).
/// </summary>
public sealed record ReportFilter(
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    int? CityId = null,
    int? AreaId = null,
    string? RiderId = null,
    string? AgentId = null,
    OrderSource? Source = null,
    RiskLevel? RiskLevel = null);

public sealed record ReportSummary(
    int Orders,
    int Verified,
    int Confirmed,
    int Dispatched,
    int Delivered,
    int Returned,
    int CancelledBeforeDispatch,
    decimal RoundTripCourierCost)
{
    /// <summary>Dispatched parcels with no final outcome yet (still with the rider).</summary>
    public int InTransit => Dispatched - Delivered - Returned;
    public double? ConfirmationRate => ReportMath.Percent(Confirmed, Verified);
    public double? DeliverySuccess => ReportMath.Percent(Delivered, Dispatched);
    public double? Rto => ReportMath.Percent(Returned, Dispatched);
    public decimal EstimatedSavings => ReportMath.Savings(CancelledBeforeDispatch, RoundTripCourierCost);
}

/// <summary>Orders created on one Pakistan day that were dispatched, and how they ended.</summary>
public sealed record TrendPoint(DateOnly Day, int Dispatched, int Delivered, int Returned)
{
    public double? DeliverySuccess => ReportMath.Percent(Delivered, Dispatched);
    public double? Rto => ReportMath.Percent(Returned, Dispatched);
}

public sealed record AreaReportRow(int AreaId, string AreaName, string CityName, int Orders, int Dispatched, int Delivered, int Returned)
{
    public double? DeliverySuccess => ReportMath.Percent(Delivered, Dispatched);
    public double? Rto => ReportMath.Percent(Returned, Dispatched);
}

public sealed record RiderReportRow(string RiderId, string RiderName, int Dispatched, int Delivered, int Returned, int Refusals, int Denied)
{
    public double? DeliverySuccess => ReportMath.Percent(Delivered, Dispatched);
    public double? Rto => ReportMath.Percent(Returned, Dispatched);
    /// <summary>Disputed refusal rate = denied disputes ÷ refused attempts.</summary>
    public double? DisputedRefusalRate => ReportMath.Percent(Denied, Refusals);
    /// <summary>R12: 1 − denied ÷ refusals.</summary>
    public double? Reliability => RiderReliability.Calculate(Refusals, Denied) is double r ? Math.Round(r * 100, 1) : null;
}

public sealed record AgentReportRow(string AgentId, string AgentName, int Assigned, int Verified, int Confirmed, int Calls, int UnreachableCalls)
{
    public double? ConfirmationRate => ReportMath.Percent(Confirmed, Verified);
}

public sealed record SourceReportRow(OrderSource Source, int Orders, int Dispatched, int Delivered, int Returned)
{
    public double? DeliverySuccess => ReportMath.Percent(Delivered, Dispatched);
    public double? Rto => ReportMath.Percent(Returned, Dispatched);
}

/// <summary>Everything the report pages (and the Step 12 exports) show for one filter.</summary>
public sealed record ReportData(
    ReportFilter Filter,
    ReportSummary Summary,
    IReadOnlyList<TrendPoint> Trend,
    IReadOnlyList<AreaReportRow> Areas,
    IReadOnlyList<RiderReportRow> Riders,
    IReadOnlyList<AgentReportRow> Agents,
    IReadOnlyList<SourceReportRow> Sources);
