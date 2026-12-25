using CODGuard.Core.Constants;
using CODGuard.Core.Interfaces;
using CODGuard.Web.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CODGuard.Web.Areas.Admin.Controllers;

/// <summary>Cities and their delivery areas.</summary>
[Area(Roles.Admin)]
[Authorize(Roles = Roles.Admin)]
public class CitiesController : Controller
{
    private readonly ILocationService _locations;

    public CitiesController(ILocationService locations)
    {
        _locations = locations;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var cities = await _locations.GetCitiesWithAreasAsync();
        var model = cities.Select(c => new CityCardViewModel
        {
            Id = c.Id,
            Name = c.Name,
            Areas = c.Areas.Select(a => new AreaItemViewModel
            {
                Id = a.Id,
                Name = a.Name,
                OrderCount = a.OrderCount,
                Riders = string.Join(", ", a.RiderNames),
            }).ToList(),
        }).ToList();
        return View(model);
    }

    // ---------- Cities ----------

    [HttpGet]
    public IActionResult Create() => View("CityForm", new CityFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CityFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View("CityForm", model);
        }

        var result = await _locations.CreateCityAsync(model.Name);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(model.Name), result.Error!);
            return View("CityForm", model);
        }

        TempData["Success"] = $"City \"{model.Name.Trim()}\" added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var city = await _locations.GetCityAsync(id);
        if (city is null)
        {
            return NotFound();
        }

        return View("CityForm", new CityFormViewModel { Id = city.Id, Name = city.Name });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, CityFormViewModel model)
    {
        model.Id = id;
        if (!ModelState.IsValid)
        {
            return View("CityForm", model);
        }

        var result = await _locations.RenameCityAsync(id, model.Name);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(model.Name), result.Error!);
            return View("CityForm", model);
        }

        TempData["Success"] = "City renamed.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var city = await _locations.GetCityAsync(id);
        if (city is null)
        {
            return NotFound();
        }

        return View("ConfirmDelete", new ConfirmDeleteViewModel
        {
            Id = city.Id,
            Heading = "Delete city",
            ItemName = city.Name,
            BlockedReason = city.Areas.Count > 0
                ? $"This city still has {city.Areas.Count} area(s). Delete its areas first."
                : null,
            PostAction = nameof(Delete),
        });
    }

    [HttpPost, ActionName(nameof(Delete))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var result = await _locations.DeleteCityAsync(id);
        SetResultMessage(result.Succeeded, "City deleted.", result.Error);
        return RedirectToAction(nameof(Index));
    }

    // ---------- Areas ----------

    [HttpGet]
    public async Task<IActionResult> CreateArea(int cityId)
    {
        var city = await _locations.GetCityAsync(cityId);
        if (city is null)
        {
            return NotFound();
        }

        return View("AreaForm", new AreaFormViewModel { CityId = city.Id, CityName = city.Name });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateArea(AreaFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View("AreaForm", await WithCityNameAsync(model));
        }

        var result = await _locations.CreateAreaAsync(model.CityId, model.Name);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(model.Name), result.Error!);
            return View("AreaForm", await WithCityNameAsync(model));
        }

        TempData["Success"] = $"Area \"{model.Name.Trim()}\" added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> EditArea(int id)
    {
        var area = await _locations.GetAreaAsync(id);
        if (area is null)
        {
            return NotFound();
        }

        return View("AreaForm", new AreaFormViewModel { Id = area.Id, CityId = area.CityId, CityName = area.CityName, Name = area.Name });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditArea(int id, AreaFormViewModel model)
    {
        model.Id = id;
        if (!ModelState.IsValid)
        {
            return View("AreaForm", await WithCityNameAsync(model));
        }

        var result = await _locations.RenameAreaAsync(id, model.Name);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(model.Name), result.Error!);
            return View("AreaForm", await WithCityNameAsync(model));
        }

        TempData["Success"] = "Area renamed.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> DeleteArea(int id)
    {
        var area = await _locations.GetAreaAsync(id);
        if (area is null)
        {
            return NotFound();
        }

        return View("ConfirmDelete", new ConfirmDeleteViewModel
        {
            Id = area.Id,
            Heading = "Delete area",
            ItemName = $"{area.Name}, {area.CityName}",
            BlockedReason = area.OrderCount > 0
                ? $"{area.OrderCount} order(s) use this area, so it cannot be deleted. Order history must be kept."
                : null,
            Note = area.RiderNames.Count > 0
                ? $"Riders covering this area will lose it: {string.Join(", ", area.RiderNames)}."
                : null,
            PostAction = nameof(DeleteArea),
        });
    }

    [HttpPost, ActionName(nameof(DeleteArea))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAreaConfirmed(int id)
    {
        var result = await _locations.DeleteAreaAsync(id);
        SetResultMessage(result.Succeeded, "Area deleted.", result.Error);
        return RedirectToAction(nameof(Index));
    }

    private async Task<AreaFormViewModel> WithCityNameAsync(AreaFormViewModel model)
    {
        model.CityName = (await _locations.GetCityAsync(model.CityId))?.Name ?? string.Empty;
        return model;
    }

    private void SetResultMessage(bool succeeded, string success, string? error)
    {
        if (succeeded)
        {
            TempData["Success"] = success;
        }
        else
        {
            TempData["Error"] = error;
        }
    }
}
