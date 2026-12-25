using CODGuard.Core.Enums;

namespace CODGuard.Core.Entities;

/// <summary>
/// Customer's chance to confirm or deny a "Refused" delivery (R7).
/// Only the SHA-256 hash of the single-use token is stored, never the token itself.
/// </summary>
public class RefusalDispute
{
    public int Id { get; set; }
    public int DeliveryAttemptId { get; set; }
    /// <summary>SHA-256 of the token, 64 hex characters.</summary>
    public string TokenHash { get; set; } = string.Empty;
    public DisputeResponse Response { get; set; } = DisputeResponse.Pending;
    /// <summary>Stored in UTC; 48 hours after creation.</summary>
    public DateTime ExpiresAt { get; set; }
    public DateTime? RespondedAt { get; set; }
    public string? CustomerComment { get; set; }

    public DeliveryAttempt DeliveryAttempt { get; set; } = null!;
}
