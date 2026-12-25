using CODGuard.Core.Common;
using CODGuard.Core.Enums;
using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

/// <summary>Agent phone verification (R3, R5, R9; risk recomputed after each attempt per R8).</summary>
public interface IVerificationService
{
    /// <summary>The agent's own Pending orders, highest risk first.</summary>
    Task<IReadOnlyList<VerificationQueueRow>> GetQueueAsync(string agentId);

    Task<AgentStats> GetStatsAsync(string agentId);

    /// <summary>R5: Forbidden when the order is assigned to someone else.</summary>
    Task<AgentOrderAccess> GetForAgentAsync(int orderId, string agentId);

    /// <summary>Attempt history for the admin order page.</summary>
    Task<IReadOnlyList<VerificationAttemptRow>> GetAttemptsAsync(int orderId);

    /// <summary>
    /// Logs an attempt by the assigned agent. Confirmed reserves stock (fails if short); Cancelled cancels;
    /// the last allowed Unreachable auto-cancels. rowVersion is the order version the agent saw.
    /// IsForbidden is set when the order belongs to another agent (the controller returns 403).
    /// </summary>
    Task<VerificationResult> LogAttemptAsync(int orderId, string agentId, VerificationOutcome outcome, string? notes, byte[] rowVersion);
}

public sealed record VerificationResult(bool Succeeded, bool IsForbidden, string? Error, AttemptLogged? Value)
{
    public static VerificationResult Ok(AttemptLogged value) => new(true, false, null, value);
    public static VerificationResult Fail(string error) => new(false, false, error, null);
    public static VerificationResult Forbidden() => new(false, true, "This order is not assigned to you.", null);
}
