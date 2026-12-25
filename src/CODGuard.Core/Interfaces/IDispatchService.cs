using CODGuard.Core.Common;
using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

/// <summary>Admin dispatch: R2 (Confirmed only), R4 (rider covers the area), R8 (high-risk advance/override).</summary>
public interface IDispatchService
{
    Task<IReadOnlyList<DispatchQueueRow>> GetQueueAsync();

    /// <summary>Returns the rider's name on success.</summary>
    Task<ServiceResult<string>> DispatchAsync(DispatchCommand command);
}
