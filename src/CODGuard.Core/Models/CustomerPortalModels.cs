using CODGuard.Core.Enums;
using CODGuard.Core.Rules;

namespace CODGuard.Core.Models;

/// <summary>One of the customer's own orders (R11). No risk data, no staff details.</summary>
public sealed record CustomerOrderRow(
    int Id,
    string OrderNo,
    DateTime CreatedAt,
    OrderStatus Status,
    decimal Total,
    decimal AdvancePaid,
    int ItemCount,
    bool HasOpenDispute);

/// <summary>A refusal the customer can still answer.</summary>
public sealed record CustomerPendingDispute(
    int DisputeId,
    int OrderId,
    string OrderNo,
    DateTime RefusedAt,
    string? RiderReason,
    DateTime ExpiresAt);

/// <summary>The timeline of one order, or why the caller cannot see it.</summary>
public sealed record CustomerTimeline(AccessResult Access, IReadOnlyList<TimelineStep> Steps, CustomerPendingDispute? OpenDispute)
{
    public static CustomerTimeline NotFound() => new(AccessResult.NotFound, Array.Empty<TimelineStep>(), null);
    public static CustomerTimeline Forbidden() => new(AccessResult.Forbidden, Array.Empty<TimelineStep>(), null);
}
