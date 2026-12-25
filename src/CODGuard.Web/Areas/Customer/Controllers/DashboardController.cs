using System.Security.Claims;
using CODGuard.Core.Constants;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Web.ViewModels.Customer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CODGuard.Web.Areas.Customer.Controllers;

/// <summary>Customer dashboard: own orders, open refusal questions (R7, R11).</summary>
[Area(Roles.Customer)]
[Authorize(Roles = Roles.Customer)]
public class DashboardController : Controller
{
    private readonly ICustomerPortalService _portal;
    private readonly IDisputeService _disputes;

    public DashboardController(ICustomerPortalService portal, IDisputeService disputes)
    {
        _portal = portal;
        _disputes = disputes;
    }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var orders = await _portal.GetMyOrdersAsync(UserId);
        var disputes = await _portal.GetMyPendingDisputesAsync(UserId);

        return View(new CustomerDashboardViewModel
        {
            PendingDisputes = disputes.Select(ToViewModel).ToList(),
            Orders = orders.Select(o => new CustomerOrderRowViewModel
            {
                Id = o.Id,
                OrderNo = o.OrderNo,
                CreatedAtLocal = PakistanTime.FromUtc(o.CreatedAt),
                Status = o.Status,
                CashToPay = o.Total - o.AdvancePaid,
                ItemCount = o.ItemCount,
                HasOpenDispute = o.HasOpenDispute,
            }).ToList(),
        });
    }

    /// <summary>Logged-in answer to a refusal. The service checks the dispute belongs to the caller (R11).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnswerDispute(AnswerDisputeViewModel form)
    {
        if (!ModelState.IsValid || form.Answer is not ("refused" or "notcame"))
        {
            TempData["Error"] = ModelState.IsValid ? "Please press one of the two buttons." : "The comment can be at most 500 characters.";
            return BackTo(form.ReturnOrderId);
        }

        var result = await _disputes.AnswerAsCustomerAsync(form.DisputeId, UserId, form.Answer == "refused", form.Comment);
        if (result.IsForbidden)
        {
            return Forbid();
        }

        if (result.Succeeded)
        {
            TempData["Success"] = form.Answer == "notcame"
                ? "Thank you. We have recorded that the rider never came; the shop will check with the rider."
                : "Thank you for confirming. Your answer is recorded.";
        }
        else
        {
            TempData["Error"] = result.Error;
        }
        return BackTo(form.ReturnOrderId);
    }

    private IActionResult BackTo(int? orderId) => orderId is int id
        ? RedirectToAction("Details", "Orders", new { id })
        : RedirectToAction(nameof(Index));

    internal static PendingDisputeViewModel ToViewModel(CustomerPendingDispute d) => new()
    {
        DisputeId = d.DisputeId,
        OrderId = d.OrderId,
        OrderNo = d.OrderNo,
        RefusedAtLocal = PakistanTime.FromUtc(d.RefusedAt),
        RiderReason = d.RiderReason,
        ExpiresAtLocal = PakistanTime.FromUtc(d.ExpiresAt),
    };
}
