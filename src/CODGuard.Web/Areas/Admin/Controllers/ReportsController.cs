using System.Globalization;
using CODGuard.Core.Constants;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Web.ViewModels.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CODGuard.Web.Areas.Admin.Controllers;

/// <summary>Reports and analytics (Admin only). All tabs and exports share the same GET filters.</summary>
[Area(Roles.Admin)]
[Authorize(Roles = Roles.Admin)]
public class ReportsController : Controller
{
    private const int DefaultDays = 30;
    private const int MaxDays = 366;

    private static readonly Dictionary<string, (ReportSection Section, string Title)> Tabs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Index"] = (ReportSection.Analytics, "Analytics report"),
        ["Riders"] = (ReportSection.Riders, "Rider performance report"),
        ["Agents"] = (ReportSection.Agents, "Agent performance report"),
        ["Areas"] = (ReportSection.Areas, "Areas and sources report"),
    };

    private readonly IReportService _reports;
    private readonly IExportService _export;
    private readonly ILocationService _locations;
    private readonly IStaffService _staff;
    private readonly TimeProvider _time;
    private readonly ILogger<ReportsController> _logger;

    public ReportsController(IReportService reports, IExportService export, ILocationService locations,
        IStaffService staff, TimeProvider time, ILogger<ReportsController> logger)
    {
        _reports = reports;
        _export = export;
        _locations = locations;
        _staff = staff;
        _time = time;
        _logger = logger;
    }

    [HttpGet] public Task<IActionResult> Index([FromQuery] ReportFilterViewModel filter) => Show("Index", filter);
    [HttpGet] public Task<IActionResult> Riders([FromQuery] ReportFilterViewModel filter) => Show("Riders", filter);
    [HttpGet] public Task<IActionResult> Agents([FromQuery] ReportFilterViewModel filter) => Show("Agents", filter);
    [HttpGet] public Task<IActionResult> Areas([FromQuery] ReportFilterViewModel filter) => Show("Areas", filter);

    /// <summary>
    /// PDF or Excel of one tab with the same filters as the screen. GET because it changes nothing;
    /// the data comes from the same GetReportAsync call the page uses.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Export(string tab, string format, [FromQuery] ReportFilterViewModel filter)
    {
        if (!Tabs.TryGetValue(tab ?? "", out var t) || format is not ("pdf" or "xlsx"))
        {
            TempData["Error"] = "Unknown report or export format.";
            return RedirectToAction(nameof(Index));
        }

        var page = await BuildAsync(tab!, filter);
        var header = new ExportHeader(t.Title, page.FilterSummary, PakistanTime.FromUtc(_time.GetUtcNow().UtcDateTime));
        var name = $"CODGuard-{t.Section.ToString().ToLowerInvariant()}-" +
                   $"{page.Filter.From!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}_to_" +
                   $"{page.Filter.To!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.{format}";

        try
        {
            var bytes = format == "pdf"
                ? _export.ToPdf(page.Data, t.Section, header)
                : _export.ToExcel(page.Data, t.Section, header);

            _logger.LogInformation("Exported {Section} report as {Format} ({Bytes} bytes)", t.Section, format, bytes.Length);
            return File(bytes,
                format == "pdf" ? "application/pdf" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Export of {Section} report as {Format} failed", t.Section, format);
            TempData["Error"] = "The export could not be created. Please try again.";
            return RedirectToAction(tab, page.Filter.ToRouteValues());
        }
    }

    private async Task<IActionResult> Show(string tab, ReportFilterViewModel filter)
    {
        var page = await BuildAsync(tab, filter);
        if (page.Messages.Count > 0)
        {
            TempData["Error"] = string.Join(" ", page.Messages);
        }
        return View(tab, page);
    }

    /// <summary>Checks and completes the filters, then loads the report (shared by the screen and exports).</summary>
    private async Task<ReportPageViewModel> BuildAsync(string tab, ReportFilterViewModel filter)
    {
        var messages = new List<string>();
        if (!ModelState.IsValid)
        {
            // e.g. ?From=abc: drop the bad values and fall back to the defaults instead of failing.
            messages.Add("Some filters were not valid and have been reset.");
            filter = new ReportFilterViewModel();
            ModelState.Clear();
        }

        var today = DateOnly.FromDateTime(PakistanTime.FromUtc(_time.GetUtcNow().UtcDateTime));
        filter.To ??= today;
        filter.From ??= filter.To.Value.AddDays(-(DefaultDays - 1));

        if (filter.From > filter.To)
        {
            messages.Add("\"From\" was after \"To\", so the dates were swapped.");
            (filter.From, filter.To) = (filter.To, filter.From);
        }
        if (filter.To.Value.DayNumber - filter.From.Value.DayNumber + 1 > MaxDays)
        {
            messages.Add($"The date range can be at most {MaxDays} days; it was shortened.");
            filter.From = filter.To.Value.AddDays(-(MaxDays - 1));
        }

        var cities = await _locations.GetCitiesWithAreasAsync();
        var staff = await _staff.GetStaffAsync();
        var agents = await _staff.GetAgentOptionsAsync();

        // An area from another city cannot be combined with a city filter.
        if (filter.CityId is int c && filter.AreaId is int a && !cities.Any(x => x.Id == c && x.Areas.Any(ar => ar.Id == a)))
        {
            filter.AreaId = null;
        }

        var data = await _reports.GetReportAsync(new ReportFilter(
            PakistanTime.StartOfDayUtc(filter.From.Value),
            PakistanTime.StartOfDayUtc(filter.To.Value.AddDays(1)),
            filter.CityId, filter.AreaId, filter.RiderId, filter.AgentId, filter.Source, filter.Risk));

        var riders = staff.Where(s => s.Role == Roles.Rider).OrderBy(s => s.FullName).ToList();

        return new ReportPageViewModel
        {
            Tab = tab,
            Filter = filter,
            Data = data,
            Messages = messages,
            FilterSummary = Describe(filter, cities, riders.Select(r => (r.Id, r.FullName)), agents),
            CityOptions = cities.Select(x => new SelectListItem(x.Name, x.Id.ToString())).ToList(),
            AreaOptions = cities.SelectMany(x => x.Areas).Select(x => new AreaFilterOption { Id = x.Id, CityId = x.CityId, Name = $"{x.Name} ({x.CityName})" }).ToList(),
            RiderOptions = riders.Select(r => new SelectListItem(r.FullName, r.Id)).ToList(),
            AgentOptions = agents.Select(x => new SelectListItem(x.FullName, x.Id)).ToList(),
        };
    }

    private static string Describe(ReportFilterViewModel f, IReadOnlyList<CityWithAreas> cities,
        IEnumerable<(string Id, string Name)> riders, IReadOnlyList<StaffOption> agents)
    {
        var parts = new List<string> { $"{f.From:dd MMM yyyy} to {f.To:dd MMM yyyy}" };
        if (f.CityId is int c) parts.Add("City: " + (cities.FirstOrDefault(x => x.Id == c)?.Name ?? "?"));
        if (f.AreaId is int a) parts.Add("Area: " + (cities.SelectMany(x => x.Areas).FirstOrDefault(x => x.Id == a)?.Name ?? "?"));
        if (!string.IsNullOrEmpty(f.RiderId)) parts.Add("Rider: " + (riders.FirstOrDefault(r => r.Id == f.RiderId).Name ?? "?"));
        if (!string.IsNullOrEmpty(f.AgentId)) parts.Add("Agent: " + (agents.FirstOrDefault(x => x.Id == f.AgentId)?.FullName ?? "?"));
        if (f.Source is not null) parts.Add("Source: " + f.Source);
        if (f.Risk is not null) parts.Add("Risk: " + f.Risk);
        return string.Join(" · ", parts);
    }
}
