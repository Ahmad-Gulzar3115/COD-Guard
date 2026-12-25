using CODGuard.Core.Common;
using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

/// <summary>Agents and riders, and the areas each rider covers (R4).</summary>
public interface IStaffService
{
    Task<IReadOnlyList<StaffRow>> GetStaffAsync();
    Task<StaffRow?> GetRiderAsync(string riderId);
    Task<IReadOnlyList<StaffOption>> GetAgentOptionsAsync();
    Task<ServiceResult> CreateStaffAsync(StaffInput input);
    Task<ServiceResult> AddRiderAreaAsync(string riderId, int areaId);
    Task<ServiceResult> RemoveRiderAreaAsync(string riderId, int areaId);
}
