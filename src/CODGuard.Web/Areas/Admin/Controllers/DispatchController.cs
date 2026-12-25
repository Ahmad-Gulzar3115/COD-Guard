using CODGuard.Core.Constants;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Web.ViewModels.Delivery;
using CODGuard.Web.ViewModels.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CODGuard.Web.Areas.Admin.Controllers;

/// <summary>Dispatch Confirmed orders to riders (R2, R4, R8). The service re-checks every rule.</summary>
[Area(Roles.Admin)]
[Authorize(Roles = Roles.Admin)]
public class DispatchController : Controller
{
    private readonly IDispatchService _dispatch;

    public DispatchController(IDispatchService dispatch) => _dispatch = dispatch;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var rows = await _dispatch.GetQueueAsync();
        var model = new DispatchQueueViewModel
        {
            Rows = rows.Select(r => new DispatchRowViewModel
            {
                Id = r.Id,
                OrderNo = r.OrderNo,
                CreatedAtLocal = PakistanTime.FromUtc(r.CreatedAt),
                CustomerName = r.CustomerName,
                Area = $"{r.AreaName}, {r.CityName}",
                Total = r.Total,
                DeliveryCharge = r.DeliveryCharge,
                AdvancePaid = r.AdvancePaid,
                RiskBadge = new RiskBadgeViewModel(r.RiskLevel, r.RiskScore),
                RiskReasons = OrderViewModelMapper.SplitReasons(r.RiskReasons),
                OverrideNote = r.OverrideNote,
                RowVersion = Convert.ToBase64String(r.RowVersion),
                RiderOptions = r.EligibleRiders.Select(x => new SelectListItem(x.FullName, x.Id)).ToList(),
            }).ToList(),
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(int id, DispatchFormViewModel form)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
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

        var result = await _dispatch.DispatchAsync(new DispatchCommand(id, form.RiderId, form.AdvancePaid, form.OverrideNote, rowVersion));
        if (result.Succeeded)
        {
            TempData["Success"] = $"Order dispatched with {result.Value}.";
        }
        else
        {
            TempData["Error"] = result.Error;
        }
        return RedirectToAction(nameof(Index));
    }
}
