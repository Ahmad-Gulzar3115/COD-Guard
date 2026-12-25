using CODGuard.Core.Constants;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using CODGuard.Web.ViewModels.Orders;
using CODGuard.Core.Helpers;
using CODGuard.Web.ViewModels.Delivery;
using CODGuard.Web.ViewModels.Disputes;
using CODGuard.Web.ViewModels.Verification;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Options;

namespace CODGuard.Web.Areas.Admin.Controllers;

/// <summary>Order list, seller order entry (any source), order details, agent assignment and risk recalculation.</summary>
[Area(Roles.Admin)]
[Authorize(Roles = Roles.Admin)]
public class OrdersController : Controller
{
    private const int PageSize = 20;

    private readonly IOrderService _orders;
    private readonly IProductService _products;
    private readonly ILocationService _locations;
    private readonly IStaffService _staff;
    private readonly IRiskService _risk;
    private readonly IVerificationService _verification;
    private readonly IDeliveryService _delivery;
    private readonly IDisputeService _disputes;
    private readonly BusinessOptions _business;

    public OrdersController(
        IOrderService orders,
        IProductService products,
        ILocationService locations,
        IStaffService staff,
        IRiskService risk,
        IVerificationService verification,
        IDeliveryService delivery,
        IDisputeService disputes,
        IOptionsSnapshot<BusinessOptions> business)
    {
        _delivery = delivery;
        _disputes = disputes;
        _orders = orders;
        _products = products;
        _locations = locations;
        _staff = staff;
        _risk = risk;
        _verification = verification;
        _business = business.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] OrderListFilterViewModel filter)
    {
        if (!ModelState.IsValid)
        {
            filter = new OrderListFilterViewModel();
        }

        var result = await _orders.GetOrdersAsync(
            new OrderFilter(filter.Status, filter.Risk, filter.Source, filter.CityId, filter.From, filter.To, filter.OrderNo),
            filter.Page,
            PageSize);

        var cities = await _locations.GetCitiesWithAreasAsync();
        var model = new OrderListViewModel
        {
            Filter = filter,
            Rows = result.Items.Select(OrderViewModelMapper.ToListRow).ToList(),
            TotalCount = result.TotalCount,
            Page = result.Page,
            TotalPages = result.TotalPages,
            CityOptions = cities.Select(c => new SelectListItem(c.Name, c.Id.ToString())).ToList(),
        };
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var model = new AdminOrderCreateViewModel { DeliveryCharge = _business.DefaultDeliveryCharge };
        await FillListsAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AdminOrderCreateViewModel model)
    {
        if (!model.Items.Any(i => i.Quantity > 0))
        {
            ModelState.AddModelError(string.Empty, "Add at least one product with a quantity of 1 or more.");
        }

        if (!ModelState.IsValid)
        {
            await FillListsAsync(model);
            return View(model);
        }

        var result = await _orders.CreateOrderAsync(new CreateOrderCommand(
            model.Source!.Value,
            model.Phone,
            model.CustomerName,
            CustomerUserId: null,
            model.AreaId!.Value,
            model.AddressLine,
            model.Landmark,
            model.Items.Select(i => new OrderItemCommand(i.ProductId, i.Quantity)).ToList(),
            model.DeliveryCharge,
            model.AdvancePaid));

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            await FillListsAsync(model);
            return View(model);
        }

        var created = result.Value!;
        TempData["Success"] = $"Order {created.OrderNo} created as Pending. Risk: {created.RiskLevel} ({created.RiskScore}).";
        if (created.DuplicateWarning is not null)
        {
            TempData["Warning"] = created.DuplicateWarning;
        }
        return RedirectToAction(nameof(Details), new { id = created.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var order = await _orders.GetOrderAsync(id);
        if (order is null)
        {
            return NotFound();
        }

        var model = OrderViewModelMapper.ToDetails(order);
        var agents = await _staff.GetAgentOptionsAsync();
        model.AgentOptions = agents
            .Select(a => new SelectListItem(a.FullName, a.Id, a.Id == model.AssignedAgentId))
            .ToList();
        model.VerificationAttempts = VerificationAttemptViewModel.From(await _verification.GetAttemptsAsync(id));
        model.DeliveryAttempts = DeliveryAttemptViewModel.From(await _delivery.GetAttemptsAsync(id));
        var disputes = await _disputes.GetDisputesForOrderAsync(id);
        foreach (var attempt in model.DeliveryAttempts)
        {
            var d = disputes.FirstOrDefault(x => x.DeliveryAttemptNo == attempt.AttemptNo);
            if (d is not null)
            {
                attempt.Dispute = new DisputeInfoViewModel
                {
                    Id = d.Id,
                    CanSendLink = d.Response == Core.Enums.DisputeResponse.Pending && d.ExpiresAt > DateTime.UtcNow,
                    AttemptNo = d.DeliveryAttemptNo,
                    Response = d.Response,
                    ExpiresAtLocal = PakistanTime.FromUtc(d.ExpiresAt),
                    RespondedAtLocal = d.RespondedAt is null ? null : PakistanTime.FromUtc(d.RespondedAt.Value),
                    CustomerComment = d.CustomerComment,
                };
            }
        }
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, CancelOrderViewModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Details), new { id });
        }

        byte[] rowVersion;
        try
        {
            rowVersion = Convert.FromBase64String(model.RowVersion);
        }
        catch (FormatException)
        {
            TempData["Error"] = "The page was out of date. Please try again.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await _orders.CancelOrderAsync(id, model.Reason, rowVersion);
        if (result.Succeeded)
        {
            TempData["Success"] = "Order cancelled. Any reserved stock was put back.";
        }
        else
        {
            TempData["Error"] = result.Error;
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignAgent(int id, AssignAgentViewModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Choose an agent.";
            return RedirectToAction(nameof(Details), new { id });
        }

        byte[] rowVersion;
        try
        {
            rowVersion = Convert.FromBase64String(model.RowVersion);
        }
        catch (FormatException)
        {
            TempData["Error"] = "The page was out of date. Please try again.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await _orders.AssignAgentAsync(id, model.AgentId, rowVersion);
        if (result.Succeeded)
        {
            TempData["Success"] = $"Order assigned to {result.Value} for verification.";
        }
        else
        {
            TempData["Error"] = result.Error;
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecalculateRisk(int id)
    {
        var result = await _risk.RecomputeAsync(id);
        if (result.Succeeded)
        {
            TempData["Success"] = $"Risk recalculated with the current settings: {result.Value!.Level} ({result.Value.Score}).";
        }
        else
        {
            TempData["Error"] = result.Error;
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// "Look up" button on the New order form. POST (with antiforgery token) so the phone number
    /// does not appear in URLs or server logs.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LookupCustomer(string phone)
    {
        var customer = await _orders.FindCustomerByPhoneAsync(phone ?? string.Empty);
        if (customer is null)
        {
            return Json(new { found = false });
        }

        return Json(new { found = true, name = customer.FullName, phone = customer.Phone, hasLogin = customer.HasLogin });
    }

    private async Task FillListsAsync(AdminOrderCreateViewModel model)
    {
        model.AreaOptions = OrderViewModelMapper.ToAreaOptions(await _locations.GetAreaOptionsAsync());
        model.Items = OrderViewModelMapper.MergeItems(await _products.GetCatalogAsync(), model.Items);
    }
}
