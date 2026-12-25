using CODGuard.Core.Common;
using CODGuard.Core.Enums;
using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

/// <summary>R7 refusal disputes, R6 reattempt window, R12 rider reliability.</summary>
public interface IDisputeService
{
    /// <summary>Public page: looks the token up by its hash. Expires the dispute on access when overdue.</summary>
    Task<DisputeLookupResult> LookupAsync(string token);

    /// <summary>Public page answer. Single use: a second answer is refused.</summary>
    Task<ServiceResult<DisputeResponse>> AnswerByTokenAsync(string token, bool customerConfirmsRefusal, string? comment);

    /// <summary>Logged-in customer answering from their dashboard (R11: only their own disputes).</summary>
    Task<WorkResult<DisputeResponse>> AnswerAsCustomerAsync(int disputeId, string userId, bool customerConfirmsRefusal, string? comment);

    /// <summary>Admin: issues a fresh token for the dispute (old links stop working) and returns it once.</summary>
    Task<ServiceResult<IssuedDisputeLink>> IssueLinkAsync(int disputeId, string linkBaseUrl);

    /// <summary>Admin dashboard: Dispatched parcels whose latest attempt was Refused.</summary>
    Task<IReadOnlyList<ReattemptAlert>> GetReattemptAlertsAsync();

    /// <summary>Admin: give the parcel's next attempt to a rider covering the area (may be the same rider).</summary>
    Task<ServiceResult<string>> ReassignForReattemptAsync(int orderId, string riderId, byte[] rowVersion);

    /// <summary>R12 over the configured period, per rider.</summary>
    Task<IReadOnlyList<RiderReliabilityRow>> GetRiderReliabilityAsync();

    Task<IReadOnlyList<DisputeInfo>> GetDisputesForOrderAsync(int orderId);

    /// <summary>Background job: expire unanswered disputes, return parcels past the reattempt window.</summary>
    Task<MaintenanceResult> RunMaintenanceAsync(CancellationToken cancellationToken = default);
}
