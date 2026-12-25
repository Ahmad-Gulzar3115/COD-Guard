using CODGuard.Core.Constants;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using Microsoft.Extensions.Options;
using CODGuard.Web.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CODGuard.Web.Areas.Admin.Controllers;

/// <summary>Agents and riders, and the areas each rider covers (R4).</summary>
[Area(Roles.Admin)]
[Authorize(Roles = Roles.Admin)]
public class StaffController : Controller
{
    private readonly IStaffService _staff;
    private readonly ILocationService _locations;
    private readonly IDisputeService _disputes;
    private readonly DisputeOptions _disputeOptions;

    public StaffController(IStaffService staff, ILocationService locations, IDisputeService disputes, IOptionsSnapshot<DisputeOptions> disputeOptions)
    {
        _staff = staff;
        _locations = locations;
        _disputes = disputes;
        _disputeOptions = disputeOptions.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var rows = await _staff.GetStaffAsync();
        var reliability = (await _disputes.GetRiderReliabilityAsync()).ToDictionary(r => r.RiderId);
        ViewData["ReliabilityDays"] = _disputeOptions.ReliabilityDays;
        var model = rows.Select(s => new StaffListItemViewModel
        {
            Refusals = reliability.GetValueOrDefault(s.Id)?.Refusals ?? 0,
            DeniedDisputes = reliability.GetValueOrDefault(s.Id)?.Denied ?? 0,
            Reliability = reliability.GetValueOrDefault(s.Id)?.Reliability,
            Id = s.Id,
            FullName = s.FullName,
            Email = s.Email,
            Phone = s.Phone,
            Role = s.Role,
            IsRider = s.Role == Roles.Rider,
            IsLockedOut = s.IsLockedOut,
            Areas = s.Areas.Select(a => $"{a.Name} ({a.CityName})").ToList(),
        }).ToList();
        return View(model);
    }

    [HttpGet]
    public IActionResult Create() => View(new StaffCreateViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StaffCreateViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _staff.CreateStaffAsync(
            new StaffInput(model.FullName, model.Email, model.Phone, model.Role, model.Password));
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View(model);
        }

        TempData["Success"] = $"{model.Role} account created for {model.FullName.Trim()}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Areas(string id)
    {
        var model = await BuildRiderAreasAsync(id);
        return model is null ? NotFound() : View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddArea(RiderAreasViewModel model)
    {
        if (!ModelState.IsValid || model.AreaId is null)
        {
            TempData["Error"] = "Choose an area to add.";
            return RedirectToAction(nameof(Areas), new { id = model.RiderId });
        }

        var result = await _staff.AddRiderAreaAsync(model.RiderId, model.AreaId.Value);
        if (result.Succeeded)
        {
            TempData["Success"] = "Area added to the rider.";
        }
        else
        {
            TempData["Error"] = result.Error;
        }
        return RedirectToAction(nameof(Areas), new { id = model.RiderId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveArea(string riderId, int areaId)
    {
        var result = await _staff.RemoveRiderAreaAsync(riderId, areaId);
        if (result.Succeeded)
        {
            TempData["Success"] = "Area removed from the rider.";
        }
        else
        {
            TempData["Error"] = result.Error;
        }
        return RedirectToAction(nameof(Areas), new { id = riderId });
    }

    private async Task<RiderAreasViewModel?> BuildRiderAreasAsync(string riderId)
    {
        var rider = await _staff.GetRiderAsync(riderId);
        if (rider is null)
        {
            return null;
        }

        // All areas are listed (grouped by city) so the duplicate rule gives a clear message if tried.
        var options = await _locations.GetAreaOptionsAsync();
        var groups = options.Select(o => o.CityName).Distinct()
            .ToDictionary(c => c, c => new SelectListGroup { Name = c });

        return new RiderAreasViewModel
        {
            RiderId = rider.Id,
            RiderName = rider.FullName,
            Areas = rider.Areas.Select(a => new RiderAreaItemViewModel
            {
                AreaId = a.Id,
                AreaName = a.Name,
                CityName = a.CityName,
            }).ToList(),
            AreaOptions = options.Select(o => new SelectListItem
            {
                Value = o.Id.ToString(),
                Text = o.Name,
                Group = groups[o.CityName],
            }).ToList(),
        };
    }
}
