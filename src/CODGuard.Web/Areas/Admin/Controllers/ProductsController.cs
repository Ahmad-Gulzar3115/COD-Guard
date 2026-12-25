using CODGuard.Core.Constants;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Web.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CODGuard.Web.Areas.Admin.Controllers;

[Area(Roles.Admin)]
[Authorize(Roles = Roles.Admin)]
public class ProductsController : Controller
{
    private readonly IProductService _products;

    public ProductsController(IProductService products)
    {
        _products = products;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var rows = await _products.GetAllAsync();
        var model = rows.Select(p => new ProductListItemViewModel
        {
            Id = p.Id,
            Name = p.Name,
            Sku = p.Sku,
            Price = p.Price,
            Stock = p.Stock,
            IsActive = p.IsActive,
            HasOrders = p.HasOrders,
        }).ToList();
        return View(model);
    }

    [HttpGet]
    public IActionResult Create() => View("Form", new ProductFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ProductFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var result = await _products.CreateAsync(ToInput(model));
        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(model.Sku), result.Error!);
            return View("Form", model);
        }

        TempData["Success"] = $"Product \"{model.Name.Trim()}\" added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await _products.GetAsync(id);
        if (p is null)
        {
            return NotFound();
        }

        return View("Form", new ProductFormViewModel
        {
            Id = p.Id,
            Name = p.Name,
            Sku = p.Sku,
            Price = p.Price,
            Stock = p.Stock,
            IsActive = p.IsActive,
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ProductFormViewModel model)
    {
        model.Id = id;
        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var result = await _products.UpdateAsync(id, ToInput(model));
        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(model.Sku), result.Error!);
            return View("Form", model);
        }

        TempData["Success"] = $"Product \"{model.Name.Trim()}\" updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var p = await _products.GetAsync(id);
        if (p is null)
        {
            return NotFound();
        }

        return View("ConfirmDelete", new ConfirmDeleteViewModel
        {
            Id = p.Id,
            Heading = "Delete product",
            ItemName = $"{p.Name} ({p.Sku})",
            BlockedReason = p.HasOrders
                ? "This product is on existing orders, so it cannot be deleted. Deactivate it instead to hide it from the catalog."
                : null,
            PostAction = nameof(Delete),
        });
    }

    [HttpPost, ActionName(nameof(Delete))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var result = await _products.DeleteAsync(id);
        if (result.Succeeded)
        {
            TempData["Success"] = "Product deleted.";
        }
        else
        {
            TempData["Error"] = result.Error;
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var result = await _products.ToggleActiveAsync(id);
        if (result.Succeeded)
        {
            TempData["Success"] = result.Value ? "Product activated." : "Product deactivated; it is hidden from the catalog.";
        }
        else
        {
            TempData["Error"] = result.Error;
        }
        return RedirectToAction(nameof(Index));
    }

    private static ProductInput ToInput(ProductFormViewModel m) =>
        new(m.Name, m.Sku, m.Price!.Value, m.Stock!.Value, m.IsActive);
}
