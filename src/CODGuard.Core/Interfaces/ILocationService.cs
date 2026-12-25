using CODGuard.Core.Common;
using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

/// <summary>Cities and their delivery areas (Admin).</summary>
public interface ILocationService
{
    Task<IReadOnlyList<CityWithAreas>> GetCitiesWithAreasAsync();
    Task<CityWithAreas?> GetCityAsync(int id);
    Task<AreaRow?> GetAreaAsync(int id);
    Task<IReadOnlyList<AreaOption>> GetAreaOptionsAsync();

    Task<ServiceResult> CreateCityAsync(string name);
    Task<ServiceResult> RenameCityAsync(int id, string name);
    /// <summary>Blocked while the city still has areas.</summary>
    Task<ServiceResult> DeleteCityAsync(int id);

    Task<ServiceResult> CreateAreaAsync(int cityId, string name);
    Task<ServiceResult> RenameAreaAsync(int id, string name);
    /// <summary>Blocked if any order uses the area; rider coverage is removed with it.</summary>
    Task<ServiceResult> DeleteAreaAsync(int id);
}
