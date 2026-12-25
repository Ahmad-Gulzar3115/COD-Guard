using System.Security.Claims;
using CODGuard.Core.Constants;
using CODGuard.Core.Interfaces;
using CODGuard.Web.ViewModels.Verification;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CODGuard.Web.Areas.Agent.Controllers;

[Area(Roles.Agent)]
[Authorize(Roles = Roles.Agent)]
public class DashboardController : Controller
{
    private readonly IVerificationService _verification;

    public DashboardController(IVerificationService verification) => _verification = verification;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var stats = await _verification.GetStatsAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return View(new AgentDashboardViewModel
        {
            AgentName = User.Identity?.Name ?? string.Empty,
            PendingToCall = stats.PendingToCall,
            ConfirmedToday = stats.ConfirmedToday,
            CancelledToday = stats.CancelledToday,
        });
    }
}
