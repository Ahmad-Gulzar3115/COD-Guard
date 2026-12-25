using System.Security.Claims;
using CODGuard.Core.Constants;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Web.ViewModels.Customer;
using CODGuard.Web.ViewModels.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CODGuard.Web.Areas.Customer.Controllers;

/// <summary>Order tracking for the customer's own orders only (R11).</summary>
[Area(Roles.Customer)]
[Authorize(Roles = Roles.Customer)]
public class OrdersController : Controller
{
    private readonly ICustomerPortalService _portal;
    private readonly IOrderService _orders;

    public OrdersController(ICustomerPortalService portal, IOrderService orders)
    {
        _portal = portal;
        _orders = orders;
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        var timeline = await _portal.GetMyTimelineAsync(id, userId);
        switch (timeline.Access)
        {
            case AccessResult.NotFound: return NotFound();
            case AccessResult.Forbidden: return Forbid();
        }

        var order = await _orders.GetCustomerOrderAsync(id, userId);
        if (order is null)
        {
            return NotFound();
        }

        return View(new CustomerOrderDetailsViewModel
        {
            Order = OrderViewModelMapper.ToDetails(order),
            Timeline = timeline.Steps.Select(s => new TimelineStepViewModel
            {
                Title = s.Title,
                Detail = s.Detail,
                AtLocal = s.AtUtc is null ? null : PakistanTime.FromUtc(s.AtUtc.Value),
                State = s.State,
            }).ToList(),
            OpenDispute = timeline.OpenDispute is null ? null : DashboardController.ToViewModel(timeline.OpenDispute),
        });
    }
}
