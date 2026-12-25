using CODGuard.Core.Enums;

namespace CODGuard.Core.Models;

/// <summary>One row of an agent's queue (R5: only orders assigned to that agent).</summary>
public sealed record VerificationQueueRow(
    int Id,
    string OrderNo,
    DateTime CreatedAt,
    string CustomerName,
    string CustomerPhone,
    string AreaName,
    string CityName,
    decimal Total,
    int RiskScore,
    RiskLevel RiskLevel,
    string? RiskReasons,
    int AttemptsUsed);

public sealed record VerificationAttemptRow(
    int AttemptNo,
    string AgentName,
    VerificationOutcome Outcome,
    string? Notes,
    DateTime AttemptedAt);

public sealed record AgentStats(int PendingToCall, int ConfirmedToday, int CancelledToday);

public enum AccessResult { Ok, NotFound, Forbidden }

/// <summary>Order seen by its agent, or why it cannot be seen.</summary>
public sealed record AgentOrderAccess(AccessResult Access, OrderSummary? Order, IReadOnlyList<VerificationAttemptRow> Attempts)
{
    public static AgentOrderAccess NotFound() => new(AccessResult.NotFound, null, Array.Empty<VerificationAttemptRow>());
    public static AgentOrderAccess Forbidden() => new(AccessResult.Forbidden, null, Array.Empty<VerificationAttemptRow>());
}

/// <summary>What happened after an attempt was logged.</summary>
public sealed record AttemptLogged(
    string OrderNo,
    int AttemptNo,
    VerificationOutcome Outcome,
    OrderStatus NewStatus,
    bool AutoCancelled,
    int RiskScore,
    RiskLevel RiskLevel);
