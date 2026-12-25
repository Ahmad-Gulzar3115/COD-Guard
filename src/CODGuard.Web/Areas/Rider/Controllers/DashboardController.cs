using System.Security.Claims;
using CODGuard.Core.Constants;
using CODGuard.Core.Interfaces;
using CODGuard.Web.ViewModels.Delivery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CODGuard.Web.Areas.Rider.Controllers;

[Area(Roles.Rider)]
[Authorize(Roles = Roles.Rider)]
public class DashboardController : Controller
{
    private readonly IDeliveryService _delivery;

    public DashboardController(IDeliveryService delivery) => _delivery = delivery;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var stats = await _delivery.GetStatsAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return View(new RiderDashboardViewModel
        {
            RiderName = User.Identity?.Name ?? string.Empty,
            ToDeliver = stats.ToDeliver,
            DeliveredToday = stats.DeliveredToday,
            RefusedToday = stats.RefusedToday,
            CashCollectedToday = stats.CashCollectedToday,
        });
    }
}
