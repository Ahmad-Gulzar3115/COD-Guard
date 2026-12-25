using CODGuard.Core.Constants;
using CODGuard.Core.Enums;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using CODGuard.Web.ViewModels.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Security.Claims;

namespace CODGuard.Web.Areas.Customer.Controllers;

/// <summary>Mini catalog and checkout for logged-in customers. Orders are always placed for the caller's own record.</summary>
[Area(Roles.Customer)]
[Authorize(Roles = Roles.Customer)]
public class ShopController : Controller
{
    private readonly IOrderService _orders;
    private readonly IProductService _products;
    private readonly ILocationService _locations;
    private readonly BusinessOptions _business;

    public ShopController(IOrderService orders, IProductService products, ILocationService locations, IOptions<BusinessOptions> business)
    {
        _orders = orders;
        _products = products;
        _locations = locations;
        _business = business.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Catalog()
    {
        var catalog = await _products.GetCatalogAsync();
        return View(new CatalogViewModel { Items = OrderViewModelMapper.MergeItems(catalog, null) });
    }

    /// <summary>Step 2: review the chosen items and enter the delivery address.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Checkout(CatalogViewModel cart)
    {
        var catalog = await _products.GetCatalogAsync();
        var items = OrderViewModelMapper.MergeItems(catalog, cart.Items);

        var error = ValidateCart(items);
        if (error is not null)
        {
            TempData["Error"] = error;
            return View(nameof(Catalog), new CatalogViewModel { Items = items });
        }

        var model = new CheckoutViewModel { Items = items.Where(i => i.Quantity > 0).ToList() };
        await FillCheckoutAsync(model);

        // Address fields have not been filled yet: don't show "required" errors on first display.
        ModelState.Clear();
        return View(model);
    }

    /// <summary>Step 3: place the order.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PlaceOrder(CheckoutViewModel model)
    {
        var catalog = await _products.GetCatalogAsync();
        var items = OrderViewModelMapper.MergeItems(catalog, model.Items);

        var error = ValidateCart(items);
        if (error is not null)
        {
            TempData["Error"] = error;
            return View(nameof(Catalog), new CatalogViewModel { Items = items });
        }

        model.Items = items.Where(i => i.Quantity > 0).ToList();
        if (!ModelState.IsValid)
        {
            await FillCheckoutAsync(model);
            return View(nameof(Checkout), model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var result = await _orders.CreateOrderAsync(new CreateOrderCommand(
            OrderSource.Website,
            Phone: null,
            CustomerName: null,
            CustomerUserId: userId,
            model.AreaId!.Value,
            model.AddressLine,
            model.Landmark,
            model.Items.Select(i => new OrderItemCommand(i.ProductId, i.Quantity)).ToList(),
            DeliveryCharge: null,
            AdvancePaid: 0m));

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            await FillCheckoutAsync(model);
            return View(nameof(Checkout), model);
        }

        TempData["Success"] = $"Thank you! Your order {result.Value!.OrderNo} has been placed.";
        return RedirectToAction(nameof(Placed), new { id = result.Value.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Placed(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var order = await _orders.GetCustomerOrderAsync(id, userId);
        if (order is null)
        {
            // R11: someone else's order → 403; no such order → 404.
            return await _orders.OrderExistsAsync(id) ? Forbid() : NotFound();
        }

        return View(OrderViewModelMapper.ToDetails(order));
    }

    private static string? ValidateCart(List<OrderItemInputViewModel> items)
    {
        if (!items.Any(i => i.Quantity > 0))
        {
            return "Choose at least one product.";
        }

        var tooMany = items.FirstOrDefault(i => i.Quantity > i.Stock);
        return tooMany is null ? null : $"Only {tooMany.Stock} of \"{tooMany.Name}\" left in stock. Please lower the quantity.";
    }

    private async Task FillCheckoutAsync(CheckoutViewModel model)
    {
        model.DeliveryCharge = _business.DefaultDeliveryCharge;
        model.AreaOptions = OrderViewModelMapper.ToAreaOptions(await _locations.GetAreaOptionsAsync());
    }
}
