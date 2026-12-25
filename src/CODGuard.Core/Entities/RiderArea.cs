namespace CODGuard.Core.Entities;

/// <summary>Join entity: which areas a rider covers. Key is (RiderUserId, AreaId).</summary>
public class RiderArea
{
    public string RiderUserId { get; set; } = string.Empty;
    public int AreaId { get; set; }

    public ApplicationUser Rider { get; set; } = null!;
    public Area Area { get; set; } = null!;
}
