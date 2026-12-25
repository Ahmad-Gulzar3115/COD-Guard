using CODGuard.Core.Enums;

namespace CODGuard.Core.Entities;

public class Order
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public int AreaId { get; set; }
    public string AddressLine { get; set; } = string.Empty;
    public string Landmark { get; set; } = string.Empty;
    public OrderSource Source { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;

    public decimal Total { get; set; }
    public decimal DeliveryCharge { get; set; }
    public decimal AdvancePaid { get; set; }

    public int RiskScore { get; set; }
    public RiskLevel RiskLevel { get; set; } = RiskLevel.Low;
    /// <summary>Human-readable reasons, one per line (R8).</summary>
    public string? RiskReasons { get; set; }

    public string? AssignedAgentId { get; set; }
    public string? AssignedRiderId { get; set; }
    /// <summary>Admin note that allows dispatching a High-risk order without advance (R8).</summary>
    public string? OverrideNote { get; set; }

    /// <summary>Stored in UTC.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Optimistic concurrency token (SQL Server rowversion).</summary>
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public Customer Customer { get; set; } = null!;
    public Area Area { get; set; } = null!;
    public ApplicationUser? AssignedAgent { get; set; }
    public ApplicationUser? AssignedRider { get; set; }
    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
    public ICollection<VerificationAttempt> VerificationAttempts { get; set; } = new List<VerificationAttempt>();
    public ICollection<DeliveryAttempt> DeliveryAttempts { get; set; } = new List<DeliveryAttempt>();
}
