using System.Security.Claims;
using CODGuard.Core.Constants;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using CODGuard.Web.ViewModels.Orders;
using CODGuard.Web.ViewModels.Verification;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CODGuard.Web.Areas.Agent.Controllers;

/// <summary>Agent phone verification. R5: every action checks that the order is assigned to the signed-in agent.</summary>
[Area(Roles.Agent)]
[Authorize(Roles = Roles.Agent)]
public class VerificationsController : Controller
{
    private readonly IVerificationService _verification;
    private readonly BusinessOptions _business;

    public VerificationsController(IVerificationService verification, IOptionsSnapshot<BusinessOptions> business)
    {
        _verification = verification;
        _business = business.Value;
    }

    private string AgentId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var rows = await _verification.GetQueueAsync(AgentId);
        var model = new AgentQueueViewModel
        {
            Items = rows.Select(r => new AgentQueueItemViewModel
            {
                Id = r.Id,
                OrderNo = r.OrderNo,
                CreatedAtLocal = PakistanTime.FromUtc(r.CreatedAt),
                CustomerName = r.CustomerName,
                CustomerPhone = r.CustomerPhone,
                Area = $"{r.AreaName}, {r.CityName}",
                Total = r.Total,
                RiskBadge = new RiskBadgeViewModel(r.RiskLevel, r.RiskScore),
                RiskReasons = OrderViewModelMapper.SplitReasons(r.RiskReasons),
                AttemptsUsed = r.AttemptsUsed,
                MaxAttempts = _business.MaxVerificationAttempts,
            }).ToList(),
        };
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var access = await _verification.GetForAgentAsync(id, AgentId);
        return access.Access switch
        {
            AccessResult.NotFound => NotFound(),
            AccessResult.Forbidden => Forbid(),
            _ => View(BuildDetails(access)),
        };
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LogAttempt(int id, [Bind(Prefix = "Form")] LogAttemptViewModel form)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Details), new { id });
        }

        byte[] rowVersion;
        try
        {
            rowVersion = Convert.FromBase64String(form.RowVersion);
        }
        catch (FormatException)
        {
            TempData["Error"] = "The page was out of date. Please try again.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await _verification.LogAttemptAsync(id, AgentId, form.Outcome!.Value, form.Notes, rowVersion);
        if (result.IsForbidden)
        {
            return Forbid();
        }
        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Details), new { id });
        }

        var r = result.Value!;
        var message = r.AutoCancelled
            ? $"Attempt {r.AttemptNo} on {r.OrderNo} saved as Unreachable. That was the last attempt, so the order was cancelled automatically."
            : $"Attempt {r.AttemptNo} on {r.OrderNo} saved as {r.Outcome}. Order is now {r.NewStatus}; risk {r.RiskLevel} ({r.RiskScore}).";

        if (r.AutoCancelled || r.NewStatus == Core.Enums.OrderStatus.Cancelled)
        {
            TempData["Warning"] = message;
        }
        else
        {
            TempData["Success"] = message;
        }

        // Still Pending (Unreachable with attempts left): stay on the order; otherwise back to the queue.
        return r.NewStatus == Core.Enums.OrderStatus.Pending
            ? RedirectToAction(nameof(Details), new { id })
            : RedirectToAction(nameof(Index));
    }

    private VerificationDetailsViewModel BuildDetails(AgentOrderAccess access)
    {
        var o = access.Order!;
        var text = ConfirmationMessage.BuildText(
            _business.ShopName,
            o.CustomerName,
            o.OrderNo,
            o.Items.Select(i => new MessageLine(i.ProductName, i.Quantity)),
            o.Total - o.AdvancePaid,
            $"{o.AddressLine}, {o.AreaName}, {o.CityName}. Landmark: {o.Landmark}");

        var details = OrderViewModelMapper.ToDetails(o);
        return new VerificationDetailsViewModel
        {
            Order = details,
            Attempts = VerificationAttemptViewModel.From(access.Attempts),
            MaxAttempts = _business.MaxVerificationAttempts,
            MessageText = text,
            WhatsAppLink = ConfirmationMessage.WhatsAppLink(o.CustomerPhone, text),
            Form = new LogAttemptViewModel { RowVersion = details.RowVersion },
        };
    }
}
