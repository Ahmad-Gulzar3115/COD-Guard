using System.Security.Claims;
using CODGuard.Core.Constants;
using CODGuard.Core.Enums;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using CODGuard.Web.ViewModels.Delivery;
using CODGuard.Web.ViewModels.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CODGuard.Web.Areas.Rider.Controllers;

/// <summary>Rider deliveries. R4: every action checks the order is assigned to the signed-in rider. Phones are masked.</summary>
[Area(Roles.Rider)]
[Authorize(Roles = Roles.Rider)]
public class DeliveriesController : Controller
{
    private readonly IDeliveryService _delivery;
    private readonly BusinessOptions _business;

    public DeliveriesController(IDeliveryService delivery, IOptionsSnapshot<BusinessOptions> business)
    {
        _delivery = delivery;
        _business = business.Value;
    }

    private string RiderId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var rows = await _delivery.GetRunAsync(RiderId);
        return View(new RiderRunViewModel
        {
            Items = rows.Select(r => new RiderRunItemViewModel
            {
                Id = r.Id,
                OrderNo = r.OrderNo,
                CustomerName = r.CustomerName,
                PhoneMasked = r.CustomerPhoneMasked,
                Address = $"{r.AddressLine}, {r.AreaName}, {r.CityName}",
                Landmark = r.Landmark,
                CashToCollect = r.CashToCollect,
                AttemptsUsed = r.AttemptsUsed,
                MaxAttempts = _business.MaxDeliveryAttempts,
                LastOutcome = r.LastOutcome,
            }).ToList(),
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var access = await _delivery.GetForRiderAsync(id, RiderId);
        if (access.Access == AccessResult.NotFound)
        {
            return NotFound();
        }
        if (access.Access == AccessResult.Forbidden)
        {
            return Forbid();
        }

        var o = access.Order!;
        return View(new RiderDeliveryViewModel
        {
            Id = o.Id,
            OrderNo = o.OrderNo,
            Status = o.Status,
            CustomerName = o.CustomerName,
            PhoneMasked = o.CustomerPhoneMasked,
            Address = $"{o.AddressLine}, {o.AreaName}, {o.CityName}",
            Landmark = o.Landmark,
            CashToCollect = o.CashToCollect,
            Items = o.Items.Select(i => new OrderLineViewModel
            {
                ProductName = i.ProductName,
                Sku = i.Sku,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
            }).ToList(),
            Attempts = DeliveryAttemptViewModel.From(access.Attempts),
            MaxAttempts = _business.MaxDeliveryAttempts,
            Form = new LogDeliveryViewModel { RowVersion = Convert.ToBase64String(o.RowVersion) },
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LogAttempt(int id, [Bind(Prefix = "Form")] LogDeliveryViewModel form)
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

        var result = await _delivery.LogAttemptAsync(id, RiderId, form.Outcome!.Value, form.Reason, rowVersion);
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
        switch (r.NewStatus)
        {
            case OrderStatus.Delivered:
                TempData["Success"] = $"{r.OrderNo} delivered. Well done!";
                break;
            case OrderStatus.Returned:
                TempData["Warning"] = $"{r.OrderNo}: attempt {r.AttemptNo} saved as {r.Outcome}. No attempts left, so the parcel is marked Returned. Bring it back to the shop.";
                break;
            default:
                TempData["Warning"] = $"{r.OrderNo}: attempt {r.AttemptNo} saved as {r.Outcome}. One more attempt is allowed.";
                break;
        }
        return RedirectToAction(nameof(Index));
    }
}
