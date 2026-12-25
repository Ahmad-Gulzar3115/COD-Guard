using CODGuard.Core.Enums;

namespace CODGuard.Core.Entities;

public class VerificationAttempt
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    /// <summary>1..3 per order (R3).</summary>
    public int AttemptNo { get; set; }
    public string AgentId { get; set; } = string.Empty;
    public VerificationOutcome Outcome { get; set; }
    public string? Notes { get; set; }
    /// <summary>Stored in UTC.</summary>
    public DateTime AttemptedAt { get; set; }

    public Order Order { get; set; } = null!;
    public ApplicationUser Agent { get; set; } = null!;
}
