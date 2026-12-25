using CODGuard.Core.Common;
using CODGuard.Core.Entities;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CODGuard.Services;

public class LocationService : ILocationService
{
    private readonly AppDbContext _db;
    private readonly ILogger<LocationService> _logger;

    public LocationService(AppDbContext db, ILogger<LocationService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<IReadOnlyList<CityWithAreas>> GetCitiesWithAreasAsync()
    {
        var cities = await _db.Cities.AsNoTracking().OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync();
        var areas = await ToAreaRows(_db.Areas).ToListAsync();

        return cities
            .Select(c => new CityWithAreas(c.Id, c.Name, areas.Where(a => a.CityId == c.Id).ToList()))
            .ToList();
    }

    public async Task<CityWithAreas?> GetCityAsync(int id)
    {
        var city = await _db.Cities.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new { c.Id, c.Name })
            .FirstOrDefaultAsync();
        if (city is null)
        {
            return null;
        }

        var areas = await ToAreaRows(_db.Areas.Where(a => a.CityId == id)).ToListAsync();
        return new CityWithAreas(city.Id, city.Name, areas);
    }

    public Task<AreaRow?> GetAreaAsync(int id) =>
        ToAreaRows(_db.Areas.Where(a => a.Id == id)).FirstOrDefaultAsync();

    public async Task<IReadOnlyList<AreaOption>> GetAreaOptionsAsync() =>
        await _db.Areas.AsNoTracking()
            .OrderBy(a => a.City.Name).ThenBy(a => a.Name)
            .Select(a => new AreaOption(a.Id, a.Name, a.City.Name))
            .ToListAsync();

    public async Task<ServiceResult> CreateCityAsync(string name)
    {
        name = Clean(name);
        if (await _db.Cities.AnyAsync(c => c.Name == name))
        {
            return ServiceResult.Fail($"A city named \"{name}\" already exists.");
        }

        _db.Cities.Add(new City { Name = name });
        return await SaveAsync($"A city named \"{name}\" already exists.");
    }

    public async Task<ServiceResult> RenameCityAsync(int id, string name)
    {
        name = Clean(name);
        var city = await _db.Cities.FindAsync(id);
        if (city is null)
        {
            return ServiceResult.Fail("City not found.");
        }
        if (await _db.Cities.AnyAsync(c => c.Name == name && c.Id != id))
        {
            return ServiceResult.Fail($"A city named \"{name}\" already exists.");
        }

        city.Name = name;
        return await SaveAsync($"A city named \"{name}\" already exists.");
    }

    public async Task<ServiceResult> DeleteCityAsync(int id)
    {
        var city = await _db.Cities.FindAsync(id);
        if (city is null)
        {
            return ServiceResult.Fail("City not found.");
        }

        var areaCount = await _db.Areas.CountAsync(a => a.CityId == id);
        if (areaCount > 0)
        {
            return ServiceResult.Fail($"\"{city.Name}\" still has {areaCount} area(s). Delete or move its areas first.");
        }

        _db.Cities.Remove(city);
        return await SaveAsync("This city is still in use and cannot be deleted.");
    }

    public async Task<ServiceResult> CreateAreaAsync(int cityId, string name)
    {
        name = Clean(name);
        if (!await _db.Cities.AnyAsync(c => c.Id == cityId))
        {
            return ServiceResult.Fail("City not found.");
        }
        if (await _db.Areas.AnyAsync(a => a.CityId == cityId && a.Name == name))
        {
            return ServiceResult.Fail($"This city already has an area named \"{name}\".");
        }

        _db.Areas.Add(new Area { CityId = cityId, Name = name });
        return await SaveAsync($"This city already has an area named \"{name}\".");
    }

    public async Task<ServiceResult> RenameAreaAsync(int id, string name)
    {
        name = Clean(name);
        var area = await _db.Areas.FindAsync(id);
        if (area is null)
        {
            return ServiceResult.Fail("Area not found.");
        }
        if (await _db.Areas.AnyAsync(a => a.CityId == area.CityId && a.Name == name && a.Id != id))
        {
            return ServiceResult.Fail($"This city already has an area named \"{name}\".");
        }

        area.Name = name;
        return await SaveAsync($"This city already has an area named \"{name}\".");
    }

    public async Task<ServiceResult> DeleteAreaAsync(int id)
    {
        var area = await _db.Areas.FindAsync(id);
        if (area is null)
        {
            return ServiceResult.Fail("Area not found.");
        }

        var orderCount = await _db.Orders.CountAsync(o => o.AreaId == id);
        if (orderCount > 0)
        {
            return ServiceResult.Fail($"\"{area.Name}\" cannot be deleted because {orderCount} order(s) use it. Order history must be kept.");
        }

        // Rider coverage is configuration, not history: remove it together with the area.
        var coverage = await _db.RiderAreas.Where(ra => ra.AreaId == id).ToListAsync();
        _db.RiderAreas.RemoveRange(coverage);
        _db.Areas.Remove(area);
        return await SaveAsync($"\"{area.Name}\" is still in use and cannot be deleted.");
    }

    /// <summary>
    /// Projects areas to AreaRow. Filter the source BEFORE calling this: EF Core cannot translate
    /// a Where/OrderBy on properties of a record created with a constructor.
    /// </summary>
    private static IQueryable<AreaRow> ToAreaRows(IQueryable<Area> source) =>
        source.AsNoTracking()
            .OrderBy(a => a.Name)
            .Select(a => new AreaRow(
                a.Id,
                a.CityId,
                a.City.Name,
                a.Name,
                a.Orders.Count,
                a.RiderAreas.OrderBy(ra => ra.Rider.FullName).Select(ra => ra.Rider.FullName).ToList()));

    private static string Clean(string name) => name.Trim();

    /// <summary>Saves and turns a unique-index or FK violation into a friendly message.</summary>
    private async Task<ServiceResult> SaveAsync(string conflictMessage)
    {
        try
        {
            await _db.SaveChangesAsync();
            return ServiceResult.Ok();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Location save failed");
            return ServiceResult.Fail(conflictMessage);
        }
    }
}
