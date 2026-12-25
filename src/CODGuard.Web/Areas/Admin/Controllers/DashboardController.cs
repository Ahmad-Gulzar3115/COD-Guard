using CODGuard.Core.Constants;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using CODGuard.Core.Rules;
using CODGuard.Web.ViewModels.Disputes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Options;

namespace CODGuard.Web.Areas.Admin.Controllers;

/// <summary>Admin dashboard: R6 reattempt alerts with countdown, R7 dispute links (simulated WhatsApp).</summary>
[Area(Roles.Admin)]
[Authorize(Roles = Roles.Admin)]
public class DashboardController : Controller
{
    private const int SummaryDays = 30;

    private readonly IDisputeService _disputes;
    private readonly IReportService _reports;
    private readonly DisputeOptions _options;
    private readonly TimeProvider _time;

    public DashboardController(IDisputeService disputes, IReportService reports,
        IOptionsSnapshot<DisputeOptions> options, TimeProvider time)
    {
        _disputes = disputes;
        _reports = reports;
        _options = options.Value;
        _time = time;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var alerts = await _disputes.GetReattemptAlertsAsync();

        // Same range as the default Reports page (today and the 29 days before), so the numbers agree.
        var today = DateOnly.FromDateTime(PakistanTime.FromUtc(now));
        var report = await _reports.GetReportAsync(new ReportFilter(
            PakistanTime.StartOfDayUtc(today.AddDays(-(SummaryDays - 1))),
            PakistanTime.StartOfDayUtc(today.AddDays(1))));

        return View(new AdminDashboardViewModel
        {
            Summary = report.Summary,
            SummaryDays = SummaryDays,
            ReattemptWindowHours = _options.ReattemptWindowHours,
            ReattemptAlerts = alerts.Select(a => new ReattemptAlertViewModel
            {
                OrderId = a.OrderId,
                OrderNo = a.OrderNo,
                CustomerName = a.CustomerName,
                Area = $"{a.AreaName}, {a.CityName}",
                RiderName = a.RiderName,
                RefusalReason = a.RefusalReason,
                RefusedAtLocal = PakistanTime.FromUtc(a.RefusedAt),
                DeadlineLocal = PakistanTime.FromUtc(a.Deadline),
                TimeLeft = ReattemptRules.TimeLeft(a.RefusedAt, _options.ReattemptWindowHours, now),
                DisputeId = a.DisputeId,
                DisputeResponse = a.DisputeResponse,
                CustomerComment = a.CustomerComment,
                RowVersion = Convert.ToBase64String(a.RowVersion),
                RiderOptions = a.EligibleRiders.Select(r => new SelectListItem(r.FullName, r.Id)).ToList(),
            }).ToList(),
        });
    }

    /// <summary>
    /// Issues a fresh dispute link and shows it ONCE (rendered directly, not redirected, so the token is not
    /// put in TempData or a URL of ours). Issuing again replaces it, and the older link stops working.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendDisputeLink(int disputeId)
    {
        var baseUrl = string.IsNullOrWhiteSpace(_options.PublicBaseUrl)
            ? $"{Request.Scheme}://{Request.Host}"
            : _options.PublicBaseUrl;

        var result = await _disputes.IssueLinkAsync(disputeId, baseUrl);
        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }

        var issued = result.Value!;
        Response.Headers.CacheControl = "no-cache, no-store";
        Response.Headers.Pragma = "no-cache";
        return View("LinkIssued", new IssuedLinkViewModel
        {
            OrderNo = issued.OrderNo,
            Link = $"{baseUrl.TrimEnd('/')}/dispute/{issued.Token}",
            Message = issued.MessageForCustomer,
            WhatsAppLink = ConfirmationMessage.WhatsAppLink(issued.CustomerPhone, issued.MessageForCustomer),
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reattempt(int id, ReattemptFormViewModel form)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Choose a rider for the reattempt.";
            return RedirectToAction(nameof(Index));
        }

        byte[] rowVersion;
        try
        {
            rowVersion = Convert.FromBase64String(form.RowVersion);
        }
        catch (FormatException)
        {
            TempData["Error"] = "The page was out of date. Please try again.";
            return RedirectToAction(nameof(Index));
        }

        var result = await _disputes.ReassignForReattemptAsync(id, form.RiderId, rowVersion);
        if (result.Succeeded)
        {
            TempData["Success"] = $"Reattempt given to {result.Value}. The parcel is in their deliveries list.";
        }
        else
        {
            TempData["Error"] = result.Error;
        }
        return RedirectToAction(nameof(Index));
    }
}
