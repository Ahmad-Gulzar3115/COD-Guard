using CODGuard.Core.Common;
using CODGuard.Core.Enums;
using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

/// <summary>Rider deliveries: R4 (own orders only), R6 (attempt limits, Returned restores stock).</summary>
public interface IDeliveryService
{
    /// <summary>The rider's own Dispatched orders.</summary>
    Task<IReadOnlyList<DeliveryRunRow>> GetRunAsync(string riderId);

    Task<RiderStats> GetStatsAsync(string riderId);

    /// <summary>Forbidden when the order is assigned to another rider.</summary>
    Task<RiderOrderAccess> GetForRiderAsync(int orderId, string riderId);

    /// <summary>Attempt history for the admin order page.</summary>
    Task<IReadOnlyList<DeliveryAttemptRow>> GetAttemptsAsync(int orderId);

    Task<WorkResult<DeliveryLogged>> LogAttemptAsync(int orderId, string riderId, DeliveryOutcome outcome, string? reason, byte[] rowVersion);
}
