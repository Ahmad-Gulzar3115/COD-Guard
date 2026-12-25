using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

/// <summary>Customer dashboard data. Every query is filtered by the caller's user id (R11).</summary>
public interface ICustomerPortalService
{
    Task<IReadOnlyList<CustomerOrderRow>> GetMyOrdersAsync(string userId);

    Task<IReadOnlyList<CustomerPendingDispute>> GetMyPendingDisputesAsync(string userId);

    /// <summary>Timeline of the caller's own order; Forbidden for someone else's, NotFound if missing.</summary>
    Task<CustomerTimeline> GetMyTimelineAsync(int orderId, string userId);
}
