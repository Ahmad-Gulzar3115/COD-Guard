using CODGuard.Core.Enums;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Rules;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Services;

/// <summary>
/// Read-only customer views (R11): every query filters on Order.Customer.UserId == caller.
/// Only customer-safe fields are selected: no risk score, agent notes, staff names or phones.
/// </summary>
public class CustomerPortalService : ICustomerPortalService
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _time;

    public CustomerPortalService(AppDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<CustomerOrderRow>> GetMyOrdersAsync(string userId)
    {
        var now = Now;
        return await _db.Orders.AsNoTracking()
            .Where(o => o.Customer.UserId == userId)
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new CustomerOrderRow(
                o.Id,
                o.OrderNo,
                o.CreatedAt,
                o.Status,
                o.Total,
                o.AdvancePaid,
                o.Items.Sum(i => i.Quantity),
                o.DeliveryAttempts.Any(d => d.Dispute != null
                                            && d.Dispute.Response == DisputeResponse.Pending
                                            && d.Dispute.ExpiresAt > now)))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<CustomerPendingDispute>> GetMyPendingDisputesAsync(string userId)
    {
        var now = Now;
        return await PendingDisputes(userId, now)
            .OrderBy(x => x.ExpiresAt)
            .Select(x => new CustomerPendingDispute(
                x.Id,
                x.DeliveryAttempt.OrderId,
                x.DeliveryAttempt.Order.OrderNo,
                x.DeliveryAttempt.AttemptedAt,
                x.DeliveryAttempt.Reason,
                x.ExpiresAt))
            .ToListAsync();
    }

    public async Task<CustomerTimeline> GetMyTimelineAsync(int orderId, string userId)
    {
        var order = await _db.Orders.AsNoTracking()
            .Where(o => o.Id == orderId)
            .Select(o => new { o.Status, o.CreatedAt, OwnerId = o.Customer.UserId })
            .FirstOrDefaultAsync();
        if (order is null)
        {
            return CustomerTimeline.NotFound();
        }
        if (order.OwnerId != userId)
        {
            return CustomerTimeline.Forbidden();
        }

        var calls = await _db.VerificationAttempts.AsNoTracking()
            .Where(a => a.OrderId == orderId)
            .OrderBy(a => a.AttemptNo)
            .Select(a => new TimelineCall(a.AttemptNo, a.Outcome, a.AttemptedAt))
            .ToListAsync();

        var deliveries = await _db.DeliveryAttempts.AsNoTracking()
            .Where(d => d.OrderId == orderId)
            .OrderBy(d => d.AttemptNo)
            .Select(d => new TimelineDelivery(
                d.AttemptNo, d.Outcome, d.AttemptedAt, d.Reason,
                d.Dispute != null ? (DisputeResponse?)d.Dispute.Response : null))
            .ToListAsync();

        // A pending dispute past its expiry is shown as expired even before the background job runs.
        var now = Now;
        var expiredIds = await _db.DeliveryAttempts.AsNoTracking()
            .Where(d => d.OrderId == orderId && d.Dispute != null
                        && d.Dispute.Response == DisputeResponse.Pending && d.Dispute.ExpiresAt <= now)
            .Select(d => d.AttemptNo)
            .ToListAsync();
        deliveries = deliveries
            .Select(d => expiredIds.Contains(d.AttemptNo) ? d with { Dispute = DisputeResponse.Expired } : d)
            .ToList();

        var open = await PendingDisputes(userId, now)
            .Where(x => x.DeliveryAttempt.OrderId == orderId)
            .Select(x => new CustomerPendingDispute(
                x.Id, x.DeliveryAttempt.OrderId, x.DeliveryAttempt.Order.OrderNo,
                x.DeliveryAttempt.AttemptedAt, x.DeliveryAttempt.Reason, x.ExpiresAt))
            .FirstOrDefaultAsync();

        return new CustomerTimeline(AccessResult.Ok, OrderTimeline.Build(order.Status, order.CreatedAt, calls, deliveries), open);
    }

    private IQueryable<Core.Entities.RefusalDispute> PendingDisputes(string userId, DateTime now) =>
        _db.RefusalDisputes.AsNoTracking()
            .Where(x => x.DeliveryAttempt.Order.Customer.UserId == userId
                        && x.Response == DisputeResponse.Pending
                        && x.ExpiresAt > now);
}
