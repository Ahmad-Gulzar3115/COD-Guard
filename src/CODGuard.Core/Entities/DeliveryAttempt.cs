using CODGuard.Core.Enums;

namespace CODGuard.Core.Entities;

public class DeliveryAttempt
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    /// <summary>1..2 per order (R6).</summary>
    public int AttemptNo { get; set; }
    public string RiderId { get; set; } = string.Empty;
    public DeliveryOutcome Outcome { get; set; }
    public string? Reason { get; set; }
    /// <summary>Stored in UTC.</summary>
    public DateTime AttemptedAt { get; set; }

    public Order Order { get; set; } = null!;
    public ApplicationUser Rider { get; set; } = null!;
    /// <summary>Created only for Refused attempts (R7).</summary>
    public RefusalDispute? Dispute { get; set; }
}
