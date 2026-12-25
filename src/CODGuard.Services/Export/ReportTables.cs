using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;

namespace CODGuard.Services.Export;

/// <summary>A percentage 0–100, or null when there was nothing to divide by.</summary>
internal readonly record struct Pct(double? Value);

/// <summary>An amount in rupees.</summary>
internal readonly record struct Money(decimal Value);

/// <summary>A titled table; cells are int, Money, Pct, DateOnly or string.</summary>
internal sealed record ExportTable(string Title, string[] Headers, IReadOnlyList<object?[]> Rows);

/// <summary>
/// The tables of each report section, built once from ReportData and used by both the PDF and the
/// Excel writer, so the two formats (and the screen) always show the same rows and columns.
/// </summary>
internal static class ReportTables
{
    public static IReadOnlyList<ExportTable> For(ReportData d, ReportSection section) => section switch
    {
        ReportSection.Analytics => [Summary(d.Summary), Trend(d), Areas(d), Sources(d)],
        ReportSection.Riders => [Riders(d)],
        ReportSection.Agents => [Agents(d)],
        ReportSection.Areas => [Areas(d), Sources(d)],
        _ => [],
    };

    public static ExportTable Summary(ReportSummary s) => new("Summary", ["Metric", "Value"],
    [
        ["Orders", s.Orders],
        ["Verified orders", s.Verified],
        ["Confirmed orders", s.Confirmed],
        ["Confirmation rate", new Pct(s.ConfirmationRate)],
        ["Dispatched", s.Dispatched],
        ["Delivered", s.Delivered],
        ["Returned (RTO)", s.Returned],
        ["Still with riders", s.InTransit],
        ["Delivery success", new Pct(s.DeliverySuccess)],
        ["RTO", new Pct(s.Rto)],
        ["Cancelled before dispatch", s.CancelledBeforeDispatch],
        ["Round-trip courier cost", new Money(s.RoundTripCourierCost)],
        ["Estimated savings", new Money(s.EstimatedSavings)],
    ]);

    public static ExportTable Trend(ReportData d) => new("Daily trend (by order day)",
        ["Day", "Dispatched", "Delivered", "Returned", "Success %", "RTO %"],
        d.Trend.Select(t => new object?[] { t.Day, t.Dispatched, t.Delivered, t.Returned, new Pct(t.DeliverySuccess), new Pct(t.Rto) }).ToList());

    public static ExportTable Areas(ReportData d) => new("Areas",
        ["Area", "City", "Orders", "Dispatched", "Delivered", "Returned", "Success %", "RTO %"],
        d.Areas.Select(a => new object?[] { a.AreaName, a.CityName, a.Orders, a.Dispatched, a.Delivered, a.Returned, new Pct(a.DeliverySuccess), new Pct(a.Rto) }).ToList());

    public static ExportTable Sources(ReportData d) => new("Order sources",
        ["Source", "Orders", "Dispatched", "Delivered", "Returned", "Success %", "RTO %"],
        d.Sources.Select(s => new object?[] { s.Source.ToString(), s.Orders, s.Dispatched, s.Delivered, s.Returned, new Pct(s.DeliverySuccess), new Pct(s.Rto) }).ToList());

    public static ExportTable Riders(ReportData d) => new("Rider performance",
        ["Rider", "Dispatched", "Delivered", "Returned", "Success %", "RTO %", "Refusals", "Disputed", "Disputed %", "Reliability"],
        d.Riders.Select(r => new object?[]
        {
            r.RiderName, r.Dispatched, r.Delivered, r.Returned, new Pct(r.DeliverySuccess), new Pct(r.Rto),
            r.Refusals, r.Denied, new Pct(r.DisputedRefusalRate), new Pct(r.Reliability),
        }).ToList());

    public static ExportTable Agents(ReportData d) => new("Agent performance",
        ["Agent", "Orders assigned", "Verified", "Confirmed", "Confirmation rate", "Calls", "Unreachable calls"],
        d.Agents.Select(a => new object?[] { a.AgentName, a.Assigned, a.Verified, a.Confirmed, new Pct(a.ConfirmationRate), a.Calls, a.UnreachableCalls }).ToList());
}
