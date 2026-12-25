using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using CODGuard.Core.Enums;
using CODGuard.Core.Models;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CODGuard.Web.ViewModels.Reports;

/// <summary>Report filters, bound from the query string (GET), so a filtered page can be bookmarked or exported.</summary>
public class ReportFilterViewModel
{
    [Display(Name = "City")] public int? CityId { get; set; }
    [Display(Name = "Area")] public int? AreaId { get; set; }
    [Display(Name = "Rider")] public string? RiderId { get; set; }
    [Display(Name = "Agent")] public string? AgentId { get; set; }
    [Display(Name = "Source")] public OrderSource? Source { get; set; }
    [Display(Name = "Risk level")] public RiskLevel? Risk { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "From")]
    public DateOnly? From { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "To")]
    public DateOnly? To { get; set; }

    /// <summary>Route values to carry the same filters to another report tab or an export.</summary>
    public Dictionary<string, string> ToRouteValues()
    {
        var d = new Dictionary<string, string>();
        if (CityId is not null) d[nameof(CityId)] = CityId.Value.ToString(CultureInfo.InvariantCulture);
        if (AreaId is not null) d[nameof(AreaId)] = AreaId.Value.ToString(CultureInfo.InvariantCulture);
        if (!string.IsNullOrEmpty(RiderId)) d[nameof(RiderId)] = RiderId;
        if (!string.IsNullOrEmpty(AgentId)) d[nameof(AgentId)] = AgentId;
        if (Source is not null) d[nameof(Source)] = Source.Value.ToString();
        if (Risk is not null) d[nameof(Risk)] = Risk.Value.ToString();
        if (From is not null) d[nameof(From)] = From.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (To is not null) d[nameof(To)] = To.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return d;
    }
}

public class AreaFilterOption
{
    public int Id { get; set; }
    public int CityId { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class ReportPageViewModel
{
    public string Tab { get; set; } = "Index";
    public ReportFilterViewModel Filter { get; set; } = new();
    public ReportData Data { get; set; } = null!;

    /// <summary>Human-readable list of the filters in use (also used as the export subtitle in Step 12).</summary>
    public string FilterSummary { get; set; } = string.Empty;

    /// <summary>Notes about filters that were corrected (shown as an alert on screen).</summary>
    public List<string> Messages { get; set; } = new();

    /// <summary>Route values for an export of this tab with the current filters.</summary>
    public Dictionary<string, string> ExportRoute(string format)
    {
        var d = Filter.ToRouteValues();
        d["tab"] = Tab;
        d["format"] = format;
        return d;
    }

    public List<SelectListItem> CityOptions { get; set; } = new();
    public List<AreaFilterOption> AreaOptions { get; set; } = new();
    public List<SelectListItem> RiderOptions { get; set; } = new();
    public List<SelectListItem> AgentOptions { get; set; } = new();

    public static string Pct(double? value) => value is null ? "–" : value.Value.ToString("0.#", CultureInfo.InvariantCulture) + "%";

    /// <summary>"good", "watch" or "bad" for a percentage; the one place these limits live.</summary>
    public static string PctTone(double? value, bool higherIsBetter) => value switch
    {
        null => "",
        _ when higherIsBetter => value >= 80 ? "good" : value >= 60 ? "watch" : "bad",
        _ => value <= 15 ? "good" : value <= 35 ? "watch" : "bad",
    };

    public static string PctCss(double? value, bool higherIsBetter) => PctTone(value, higherIsBetter) switch
    {
        "good" => "text-success",
        "watch" => "text-warning-emphasis",
        "bad" => "text-danger",
        _ => "",
    };

    /// <summary>Chart.js data for the analytics page, serialized once (no user HTML in it).</summary>
    public string ChartJson()
    {
        var d = Data;
        var areas = d.Areas.Where(a => a.Dispatched > 0).ToList();
        var riders = d.Riders.Where(r => r.Refusals > 0 || r.Dispatched > 0).ToList();
        return JsonSerializer.Serialize(new
        {
            trend = new
            {
                labels = d.Trend.Select(t => t.Day.ToString("dd MMM", CultureInfo.InvariantCulture)),
                success = d.Trend.Select(t => t.DeliverySuccess),
                rto = d.Trend.Select(t => t.Rto),
            },
            areas = new
            {
                labels = areas.Select(a => $"{a.AreaName} ({a.CityName})"),
                rto = areas.Select(a => a.Rto ?? 0),
            },
            riders = new
            {
                labels = riders.Select(r => r.RiderName),
                disputed = riders.Select(r => r.DisputedRefusalRate ?? 0),
            },
            sources = new
            {
                labels = d.Sources.Select(s => s.Source.ToString()),
                orders = d.Sources.Select(s => s.Orders),
            },
        });
    }
}
