using CODGuard.Core.Enums;

namespace CODGuard.Core.Models;

/// <summary>A Confirmed order waiting for dispatch, with the riders allowed to take it (R4).</summary>
public sealed record DispatchQueueRow(
    int Id,
    string OrderNo,
    DateTime CreatedAt,
    string CustomerName,
    string AreaName,
    string CityName,
    decimal Total,
    decimal DeliveryCharge,
    decimal AdvancePaid,
    int RiskScore,
    RiskLevel RiskLevel,
    string? RiskReasons,
    string? OverrideNote,
    byte[] RowVersion,
    IReadOnlyList<StaffOption> EligibleRiders);

public sealed record DispatchCommand(int OrderId, string RiderId, decimal? AdvancePaid, string? OverrideNote, byte[] RowVersion);

/// <summary>One stop on a rider's run. CustomerPhoneMasked only: riders never see the full number.</summary>
public sealed record DeliveryRunRow(
    int Id,
    string OrderNo,
    string CustomerName,
    string CustomerPhoneMasked,
    string AddressLine,
    string Landmark,
    string AreaName,
    string CityName,
    decimal CashToCollect,
    int AttemptsUsed,
    DeliveryOutcome? LastOutcome);

public sealed record DeliveryAttemptRow(
    int AttemptNo,
    string RiderName,
    DeliveryOutcome Outcome,
    string? Reason,
    DateTime AttemptedAt);

/// <summary>Order as a rider sees it (masked phone, no risk details).</summary>
public sealed record RiderOrderView(
    int Id,
    string OrderNo,
    OrderStatus Status,
    string CustomerName,
    string CustomerPhoneMasked,
    string AddressLine,
    string Landmark,
    string AreaName,
    string CityName,
    decimal CashToCollect,
    byte[] RowVersion,
    IReadOnlyList<OrderItemLine> Items);

public sealed record RiderOrderAccess(AccessResult Access, RiderOrderView? Order, IReadOnlyList<DeliveryAttemptRow> Attempts)
{
    public static RiderOrderAccess NotFound() => new(AccessResult.NotFound, null, Array.Empty<DeliveryAttemptRow>());
    public static RiderOrderAccess Forbidden() => new(AccessResult.Forbidden, null, Array.Empty<DeliveryAttemptRow>());
}

public sealed record RiderStats(int ToDeliver, int DeliveredToday, int RefusedToday, decimal CashCollectedToday);

public sealed record DeliveryLogged(string OrderNo, int AttemptNo, DeliveryOutcome Outcome, OrderStatus NewStatus, bool StockRestored);
